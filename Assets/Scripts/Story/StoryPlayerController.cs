using System;
using System.Threading;
using Scavenger.Audio;
using Scavenger.UI;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Scavenger.Story
{
    public class StoryPlayerController : MonoBehaviour
    {
        [SerializeField] private StoryPlayerView view;
        [SerializeField] private float charsPerSecond = 45f;

        [Header("Auto-Advance")]
        [SerializeField] private float autoAdvanceBaseDelay = 1.2f;
        [SerializeField] private float autoAdvanceCharDelay = 0.045f;
        [SerializeField] private float autoAdvanceMaxDelay = 4.0f;
        [SerializeField] private float autoSilentCutDelay = 1.2f;

        private CancellationTokenSource _playbackCts;
        private CancellationTokenSource _stepCts;
        private Action<bool> _onCompleted;
        private int _pendingConcurrentActions;
        private bool _waitingForAdvance;
        private bool _advanceRequested;
        private bool _isTyping;
        private bool _skipTypingRequested;

        public bool IsPlaying { get; private set; }
        public bool IsAutoPlay { get; private set; }
        public int CurrentStepIndex { get; private set; } = -1;
        public StoryPlayerView View => view;

        public event Action<int> OnStepChanged;

        private void OnEnable()
        {
            if (view != null)
            {
                view.OnAdvanceClicked += RequestAdvance;
                view.OnSkipClicked += RequestSkip;
                view.OnLogClicked += HandleLogClicked;
                view.OnAutoToggleClicked += ToggleAutoPlay;
            }
        }

        private void OnDisable()
        {
            if (view != null)
            {
                view.OnAdvanceClicked -= RequestAdvance;
                view.OnSkipClicked -= RequestSkip;
                view.OnLogClicked -= HandleLogClicked;
                view.OnAutoToggleClicked -= ToggleAutoPlay;
            }
            StopPlayback();
        }

        private void OnDestroy()
        {
            StopPlayback();
        }

        private void Update()
        {
            if (!IsPlaying) return;

#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (view != null && view.IsLogOpen)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    view.LogView.Close();
                }
                return;
            }

            if (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame)
            {
                RequestAdvance();
            }
#endif
        }

        public void BindView(StoryPlayerView targetView)
        {
            view = targetView;
        }

        public void ToggleAutoPlay()
        {
            SetAutoPlay(!IsAutoPlay);
        }

        public void SetAutoPlay(bool enabled)
        {
            IsAutoPlay = enabled;
            if (view != null)
            {
                view.SetAutoVisualState(IsAutoPlay);
            }
        }

        private void HandleLogClicked()
        {
            if (!IsPlaying || view == null || view.LogView == null) return;
            view.LogView.Toggle();
        }

        public void PlayScript(StoryScriptData script, int startStepIndex = 0, Action<bool> onCompleted = null)
        {
            StopPlayback();
            if (view == null || script == null || script.steps == null || script.steps.Count == 0)
            {
                onCompleted?.Invoke(false);
                return;
            }

            _onCompleted = onCompleted;
            IsPlaying = true;
            gameObject.SetActive(true);

            _playbackCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            int clampedStart = Mathf.Clamp(startStepIndex, 0, script.steps.Count - 1);
            RunPlaybackEntryAsync(script, clampedStart, _playbackCts.Token);
        }

        public void StopPlayback()
        {
            CancelAndDisposeCts(ref _stepCts);
            CancelAndDisposeCts(ref _playbackCts);

            if (view != null)
            {
                view.CancelAllSlotMotions();
                if (view.LogView != null) view.LogView.Close();
            }

            SetAutoPlay(false);
            IsPlaying = false;
            _pendingConcurrentActions = 0;
            _waitingForAdvance = false;
            _advanceRequested = false;
            _isTyping = false;
            _skipTypingRequested = false;
        }

        public void RequestAdvance()
        {
            if (!IsPlaying) return;
            if (view != null && view.IsLogOpen) return;

            if (_isTyping)
            {
                _skipTypingRequested = true;
                return;
            }
            if (_waitingForAdvance)
            {
                _advanceRequested = true;
            }
        }

        public void RequestSkip()
        {
            if (!IsPlaying) return;
            FinishPlayback(wasSkipped: true);
        }

        private async void RunPlaybackEntryAsync(StoryScriptData script, int startStepIndex, CancellationToken playbackCt)
        {
            try
            {
                await PlayScriptAsync(script, startStepIndex, playbackCt);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                FinishPlayback(wasSkipped: false);
            }
        }

        private async Awaitable PlayScriptAsync(StoryScriptData script, int startStepIndex, CancellationToken playbackCt)
        {
            if (startStepIndex > 0)
            {
                var preSnapshot = StoryStateSimulator.BuildSnapshot(script, startStepIndex - 1, includeLastStepEmotes: false);
                view.ApplySnapshotImmediate(preSnapshot);
                SeedPriorLogEntries(script, startStepIndex);
                if (preSnapshot.activeBgm != SoundKey.None)
                {
                    LaunchFireAndForgetAudio(TryPlayMusicAsync(preSnapshot.activeBgm, playbackCt));
                }
            }
            else
            {
                view.ResetVisualState();
            }

            for (int i = startStepIndex; i < script.steps.Count; i++)
            {
                playbackCt.ThrowIfCancellationRequested();
                CurrentStepIndex = i;
                OnStepChanged?.Invoke(i);

                StoryStep step = script.steps[i];
                if (step == null) continue;

                CancelAndDisposeCts(ref _stepCts);
                _stepCts = CancellationTokenSource.CreateLinkedTokenSource(playbackCt);
                _pendingConcurrentActions = 0;
                CancellationToken stepCt = _stepCts.Token;

                if (step.stepType == StoryStepType.DirectorCut)
                {
                    view.HideTextBoxes();
                    ClearNonStepEmotes(step);
                    view.UpdateSpeakerFocus(step, immediate: false);
                }

                await ExecuteStepActionsAsync(step, stepCt);

                if (step.stepType == StoryStepType.DirectorCut)
                {
                    while (_pendingConcurrentActions > 0)
                    {
                        await Awaitable.NextFrameAsync(stepCt);
                    }
                    if (step.waitForAdvance)
                    {
                        await WaitForAdvanceInputAsync(autoSilentCutDelay, playbackCt);
                    }
                    CancelAndDisposeCts(ref _stepCts);
                    continue;
                }

                // Clear lingering emotes from characters unless explicitly triggered in this step.
                ClearNonStepEmotes(step);
                view.UpdateSpeakerFocus(step, immediate: false);

                TMP_Text bodyText = view.PrepareStepTextBox(step);
                float autoDelay = autoSilentCutDelay;
                if (bodyText != null)
                {
                    string content = step.GetLocalizedText();
                    RecordStepToLog(step, content);
                    autoDelay = ComputeAutoAdvanceDelay(content);
                    if (step.stepType == StoryStepType.Dialogue)
                    {
                        view.PlayDialogueBubblePopIn();
                    }
                    await RunTypewriterAsync(bodyText, playbackCt);
                    view.SetNextIndicatorVisible(true);
                }

                await WaitForAdvanceInputAsync(autoDelay, playbackCt);
                view.SetNextIndicatorVisible(false);

                // Cancelling _stepCts lets any unfinished concurrent animations snap cleanly in their finally blocks.
                CancelAndDisposeCts(ref _stepCts);
            }

            FinishPlayback(wasSkipped: false);
        }

        private void SeedPriorLogEntries(StoryScriptData script, int exclusiveEndIndex)
        {
            if (view == null || view.LogView == null || script == null || script.steps == null) return;
            for (int i = 0; i < exclusiveEndIndex && i < script.steps.Count; i++)
            {
                StoryStep step = script.steps[i];
                if (step == null || step.stepType == StoryStepType.DirectorCut) continue;
                RecordStepToLog(step, step.GetLocalizedText());
            }
        }

        private void RecordStepToLog(StoryStep step, string content)
        {
            if (view == null || view.LogView == null || step == null || string.IsNullOrWhiteSpace(content)) return;
            string speaker = step.stepType == StoryStepType.Dialogue
                ? view.ResolveSpeakerName(step)
                : string.Empty;
            view.LogView.AddEntry(speaker, content, step.stepType == StoryStepType.Narration);
        }

        private float ComputeAutoAdvanceDelay(string content)
        {
            int length = string.IsNullOrEmpty(content) ? 0 : content.Length;
            float maxDelay = Mathf.Max(autoAdvanceBaseDelay, autoAdvanceMaxDelay);
            return Mathf.Clamp(autoAdvanceBaseDelay + length * autoAdvanceCharDelay, autoAdvanceBaseDelay, maxDelay);
        }

        private async Awaitable WaitForAdvanceInputAsync(float autoDelaySeconds, CancellationToken playbackCt)
        {
            _waitingForAdvance = true;
            _advanceRequested = false;
            float autoElapsed = 0f;
            float targetDelay = Mathf.Max(0.2f, autoDelaySeconds);

            try
            {
                while (!_advanceRequested)
                {
                    await Awaitable.NextFrameAsync(playbackCt);

                    if (view != null && view.IsLogOpen)
                    {
                        continue;
                    }

                    if (IsAutoPlay)
                    {
                        autoElapsed += Time.deltaTime;
                        if (autoElapsed >= targetDelay)
                        {
                            break;
                        }
                    }
                    else
                    {
                        autoElapsed = 0f;
                    }
                }
            }
            finally
            {
                _waitingForAdvance = false;
            }
        }

        private async Awaitable ExecuteStepActionsAsync(StoryStep step, CancellationToken stepCt)
        {
            if (step.actions == null) return;

            foreach (var action in step.actions)
            {
                stepCt.ThrowIfCancellationRequested();
                if (action == null) continue;

                if (action.waitForCompletion)
                {
                    await RunSingleActionAsync(action, stepCt);
                }
                else
                {
                    LaunchConcurrentAction(action, stepCt);
                }
            }
        }

        private async void LaunchConcurrentAction(StoryAction action, CancellationToken stepCt)
        {
            _pendingConcurrentActions++;
            try
            {
                await RunSingleActionAsync(action, stepCt);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            finally
            {
                _pendingConcurrentActions = Mathf.Max(0, _pendingConcurrentActions - 1);
            }
        }

        private async Awaitable RunSingleActionAsync(StoryAction action, CancellationToken ct)
        {
            switch (action.actionType)
            {
                case StoryActionType.BgChange:
                    await view.SetBackgroundAsync(action.bgPath, action.bgTransition, action.duration, ct);
                    break;

                case StoryActionType.ScreenFade:
                    if (view.FadeOverlay != null)
                    {
                        Color target = action.fadeColor;
                        target.a = Mathf.Clamp01(action.targetAlpha);
                        if (view.FadeOverlay.color.a <= 0.001f)
                        {
                            view.FadeOverlay.color = new Color(target.r, target.g, target.b, 0f);
                        }
                        await StoryMotionUtility.LerpImageColorAsync(view.FadeOverlay, target, action.duration, ct);
                    }
                    break;

                case StoryActionType.ScreenEffect:
                    await RunScreenEffectAsync(action, ct);
                    break;

                case StoryActionType.CharShow:
                    await RunCharShowAsync(action, ct);
                    break;

                case StoryActionType.CharMove:
                {
                    var slot = view.FindSlotByActorId(action.ResolveActorId());
                    if (slot != null)
                    {
                        Vector2 targetPos = StoryPlayerView.GetSlotBasePosition(action.slot) + new Vector2(action.offsetX, action.offsetY);
                        await slot.PlayMoveToAsync(targetPos, action.duration, ct);
                    }
                    break;
                }

                case StoryActionType.CharHide:
                    await RunCharHideAsync(action, ct);
                    break;

                case StoryActionType.CharAnim:
                {
                    var slot = view.FindSlotByActorId(action.ResolveActorId());
                    if (slot != null)
                    {
                        await slot.PlayAnimAndEmoteAsync(action.animPreset, action.emoteType, action.duration, ct, action.expression);
                    }
                    break;
                }

                case StoryActionType.CharExpression:
                {
                    var slot = view.FindSlotByActorId(action.ResolveActorId());
                    if (slot != null)
                    {
                        slot.SetExpression(action.expression);
                        if (action.emoteType != StoryEmoteType.None)
                        {
                            slot.SetEmote(action.emoteType);
                        }
                    }
                    break;
                }

                case StoryActionType.PlayBgm:
                    await TryPlayMusicAsync(action.soundKey, ct);
                    break;

                case StoryActionType.StopBgm:
                    if (SoundManager.IsAudioEnabled && SoundManager.IsInitialized)
                    {
                        SoundManager.StopMusic(action.duration <= 0.01f);
                    }
                    break;

                case StoryActionType.PlaySfx:
                    await TryPlaySfxAsync(action.soundKey, ct);
                    break;

                case StoryActionType.Wait:
                    if (action.duration > 0f)
                    {
                        await Awaitable.WaitForSecondsAsync(action.duration, ct);
                    }
                    break;
            }
        }

        private async Awaitable RunCharShowAsync(StoryAction action, CancellationToken ct)
        {
            string actorId = action.ResolveActorId();
            if (string.IsNullOrEmpty(actorId)) return;
            var slot = view.GetOrAllocateSlot(actorId);
            if (slot == null) return;

            Sprite sprite = StoryPlayerView.LoadSpriteSafe(action.spritePath);
            if (sprite == null && CharacterExpressionDatabase.Instance != null)
            {
                sprite = CharacterExpressionDatabase.Instance.ResolveDefaultStandSprite(actorId);
            }
            Vector2 targetPos = StoryPlayerView.GetSlotBasePosition(action.slot) + new Vector2(action.offsetX, action.offsetY);

            slot.ConfigureImmediate(
                actorId,
                sprite,
                targetPos,
                action.scale,
                action.flipX,
                focused: true,
                action.emoteType,
                action.expression);

            await slot.PlayEnterTransitionAsync(action.charTransition, targetPos, action.duration, ct);
        }

        private async Awaitable RunCharHideAsync(StoryAction action, CancellationToken ct)
        {
            string actorId = action.ResolveActorId();
            if (string.IsNullOrEmpty(actorId))
            {
                if (view.CharacterSlots == null) return;
                int pending = 0;
                foreach (var s in view.CharacterSlots)
                {
                    if (s != null && s.IsVisible)
                    {
                        pending++;
                        LaunchExitSlot(s, action.charTransition, action.duration, ct, () => pending--);
                    }
                }
                while (pending > 0)
                {
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            else
            {
                var slot = view.FindSlotByActorId(actorId);
                if (slot != null)
                {
                    await slot.PlayExitTransitionAsync(action.charTransition, action.duration, ct);
                }
            }
        }

        private async void LaunchExitSlot(
            StoryCharacterSlotView slot,
            StoryCharTransition transition,
            float duration,
            CancellationToken ct,
            Action onDone)
        {
            try
            {
                await slot.PlayExitTransitionAsync(transition, duration, ct);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                onDone?.Invoke();
            }
        }

        private async Awaitable RunScreenEffectAsync(StoryAction action, CancellationToken ct)
        {
            if (action.screenEffect == StoryScreenEffectType.Shake && view.StageContainer != null)
            {
                await StoryMotionUtility.ShakeRectTransformAsync(
                    view.StageContainer,
                    Vector2.zero,
                    action.duration,
                    18f * Mathf.Max(0.2f, action.intensity),
                    ct);
            }
            else if (action.screenEffect == StoryScreenEffectType.Flash && view.FlashOverlay != null)
            {
                float peak = Mathf.Clamp01(0.85f * Mathf.Max(0.2f, action.intensity));
                float dur = Mathf.Max(0.08f, action.duration);
                view.FlashOverlay.color = new Color(1f, 1f, 1f, peak);
                await StoryMotionUtility.LerpImageColorAsync(view.FlashOverlay, new Color(1f, 1f, 1f, 0f), dur, ct);
            }
        }

        private async Awaitable RunTypewriterAsync(TMP_Text bodyText, CancellationToken ct)
        {
            if (bodyText == null) return;

            bodyText.ForceMeshUpdate();
            int totalChars = bodyText.textInfo.characterCount;
            if (totalChars <= 0)
            {
                bodyText.maxVisibleCharacters = int.MaxValue;
                return;
            }

            _isTyping = true;
            _skipTypingRequested = false;
            bodyText.maxVisibleCharacters = 0;

            try
            {
                float visible = 0f;
                float speed = Mathf.Max(10f, charsPerSecond);
                while (visible < totalChars && !_skipTypingRequested)
                {
                    ct.ThrowIfCancellationRequested();
                    if (view == null || !view.IsLogOpen)
                    {
                        visible += Time.deltaTime * speed;
                        bodyText.maxVisibleCharacters = Mathf.Clamp(Mathf.FloorToInt(visible), 0, totalChars);
                    }
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            finally
            {
                if (bodyText != null) bodyText.maxVisibleCharacters = int.MaxValue;
                _isTyping = false;
                _skipTypingRequested = false;
            }
        }

        private void ClearNonStepEmotes(StoryStep step)
        {
            if (view.CharacterSlots == null) return;
            foreach (var slot in view.CharacterSlots)
            {
                if (slot == null || !slot.IsVisible) continue;
                bool hasEmoteInStep = step.actions != null && step.actions.Exists(
                    a => a != null && slot.MatchesActor(a.ResolveActorId()) && a.emoteType != StoryEmoteType.None);
                if (!hasEmoteInStep)
                {
                    slot.SetEmote(StoryEmoteType.None);
                }
            }
        }

        private void FinishPlayback(bool wasSkipped)
        {
            StopPlayback();
            var callback = _onCompleted;
            _onCompleted = null;
            callback?.Invoke(wasSkipped);
        }

        private static async void LaunchFireAndForgetAudio(Awaitable audioTask)
        {
            try
            {
                await audioTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private static async Awaitable TryPlayMusicAsync(SoundKey key, CancellationToken ct)
        {
            if (key == SoundKey.None || !SoundManager.IsAudioEnabled) return;
            if (!SoundManager.IsInitialized)
            {
                await SoundManager.InitializeAsync();
                ct.ThrowIfCancellationRequested();
            }
            if (SoundManager.IsInitialized) SoundManager.PlayMusic(key);
        }

        private static async Awaitable TryPlaySfxAsync(SoundKey key, CancellationToken ct)
        {
            if (key == SoundKey.None || !SoundManager.IsAudioEnabled) return;
            if (!SoundManager.IsInitialized)
            {
                await SoundManager.InitializeAsync();
                ct.ThrowIfCancellationRequested();
            }
            if (SoundManager.IsInitialized) SoundManager.Play(key);
        }

        private static void CancelAndDisposeCts(ref CancellationTokenSource cts)
        {
            var old = cts;
            cts = null;
            if (old == null) return;
            old.Cancel();
            old.Dispose();
        }
    }
}
