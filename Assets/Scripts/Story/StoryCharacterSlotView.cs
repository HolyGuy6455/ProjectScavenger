using System;
using System.Threading;
using Scavenger.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.Story
{
    public class StoryCharacterSlotView : MonoBehaviour
    {
        private static readonly Color FocusedTint = Color.white;
        private static readonly Color DimmedTint = new Color(0.55f, 0.55f, 0.58f, 1f);
        private const float FocusedScaleMultiplier = 1.03f;
        private const float DimmedScaleMultiplier = 0.96f;
        private const float SlideDistance = 240f;

        [SerializeField] private RectTransform rootRect;
        [SerializeField] private RectTransform animPivot;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image portraitImage;
        [SerializeField] private Image faceOverlayImage;
        [SerializeField] private GameObject emoteBadgeRoot;
        [SerializeField] private TMP_Text emoteText;
        [SerializeField] private CharacterPortraitView portraitView;

        private CancellationTokenSource _motionCts;
        private CancellationTokenSource _focusCts;
        private CancellationTokenSource _animCts;
        private uint _motionVersion;
        private float _baseScale = 1f;
        private Color _currentTint = Color.white;
        private Vector2 _targetAnchoredPosition;
        private bool _hasTargetAnchoredPosition;

        public string ActorId { get; private set; } = string.Empty;
        public bool IsVisible { get; private set; }
        public float RootAnchoredX => rootRect != null ? rootRect.anchoredPosition.x : 0f;
        public float TargetAnchoredX => _hasTargetAnchoredPosition ? _targetAnchoredPosition.x : RootAnchoredX;

        public bool MatchesActor(string actorId)
        {
            string normalized = CharacterExpressionDatabase.NormalizeProfileId(actorId);
            return !string.IsNullOrEmpty(ActorId)
                && !string.IsNullOrEmpty(normalized)
                && string.Equals(ActorId, normalized, StringComparison.OrdinalIgnoreCase);
        }

        private void OnDisable()
        {
            CancelAllMotions();
            if (portraitView != null) portraitView.StopBlink();
        }

        private void OnDestroy()
        {
            CancelAllMotions();
        }

        public void BindReferences(
            RectTransform root,
            RectTransform pivot,
            CanvasGroup group,
            Image portrait,
            GameObject emoteRoot,
            TMP_Text emoteLabel,
            Image faceOverlay = null,
            CharacterPortraitView sharedPortraitView = null)
        {
            rootRect = root;
            animPivot = pivot;
            canvasGroup = group;
            portraitImage = portrait;
            if (faceOverlay != null) faceOverlayImage = faceOverlay;
            emoteBadgeRoot = emoteRoot;
            emoteText = emoteLabel;
            if (sharedPortraitView != null) portraitView = sharedPortraitView;

            EnsurePortraitView();
        }

        public void ConfigureImmediate(
            int charId,
            Sprite sprite,
            Vector2 targetPos,
            float scale,
            bool flipX,
            bool focused,
            StoryEmoteType emote,
            string expressionId = null)
        {
            ConfigureImmediate(
                CharacterExpressionDatabase.ToPlayableProfileId(charId),
                sprite,
                targetPos,
                scale,
                flipX,
                focused,
                emote,
                expressionId);
        }

        public void ConfigureImmediate(
            string actorId,
            Sprite sprite,
            Vector2 targetPos,
            float scale,
            bool flipX,
            bool focused,
            StoryEmoteType emote,
            string expressionId = null)
        {
            CancelAllMotions();

            ActorId = CharacterExpressionDatabase.NormalizeProfileId(actorId);
            _baseScale = scale > 0.01f ? scale : 1f;
            _targetAnchoredPosition = targetPos;
            _hasTargetAnchoredPosition = true;
            IsVisible = true;

            gameObject.SetActive(true);

            if (rootRect != null)
            {
                rootRect.anchoredPosition = targetPos;
                float mult = focused ? FocusedScaleMultiplier : DimmedScaleMultiplier;
                rootRect.localScale = Vector3.one * (_baseScale * mult);
            }

            if (animPivot != null)
            {
                animPivot.anchoredPosition = Vector2.zero;
                animPivot.localRotation = Quaternion.identity;
            }

            Color targetTint = focused ? FocusedTint : DimmedTint;
            _currentTint = targetTint;

            var pv = EnsurePortraitView();
            if (pv != null)
            {
                pv.SetTint(targetTint);
                pv.SetPortrait(ActorId, sprite, expressionId, flipX);
            }
            else if (portraitImage != null)
            {
                portraitImage.sprite = sprite;
                portraitImage.enabled = sprite != null;
                portraitImage.preserveAspect = true;
                portraitImage.color = targetTint;
                portraitImage.rectTransform.localScale = new Vector3(flipX ? -1f : 1f, 1f, 1f);
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }

            SetEmote(emote);
        }

        public void HideImmediate()
        {
            CancelAllMotions();
            if (portraitView != null) portraitView.StopBlink();
            ActorId = string.Empty;
            IsVisible = false;
            _hasTargetAnchoredPosition = false;
            SetEmote(StoryEmoteType.None);
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        public void SetExpression(string expressionId)
        {
            if (!IsVisible) return;
            EnsurePortraitView()?.SetExpression(expressionId);
        }

        public void SetFocused(bool focused, bool immediate, float duration = 0.18f)
        {
            if (!IsVisible) return;

            Color targetColor = focused ? FocusedTint : DimmedTint;
            Vector3 targetScale = Vector3.one * (_baseScale * (focused ? FocusedScaleMultiplier : DimmedScaleMultiplier));

            if (immediate || !Application.isPlaying || duration <= 0.001f)
            {
                CancelAndDisposeCts(ref _focusCts);
                ApplyTint(targetColor);
                if (rootRect != null) rootRect.localScale = targetScale;
                return;
            }

            CancelAndDisposeCts(ref _focusCts);
            _focusCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunSetFocusedAsync(targetColor, targetScale, duration, _focusCts.Token);
        }

        private async void RunSetFocusedAsync(Color targetColor, Vector3 targetScale, float duration, CancellationToken ct)
        {
            try
            {
                Color fromColor = _currentTint;
                Vector3 fromScale = rootRect != null ? rootRect.localScale : targetScale;

                float elapsed = 0f;
                while (elapsed < duration)
                {
                    ct.ThrowIfCancellationRequested();
                    elapsed += Time.deltaTime;
                    float eased = StoryMotionUtility.EaseOutCubic(elapsed / duration);
                    ApplyTint(Color.Lerp(fromColor, targetColor, eased));
                    if (rootRect != null) rootRect.localScale = Vector3.LerpUnclamped(fromScale, targetScale, eased);
                    await Awaitable.NextFrameAsync(ct);
                }

                ApplyTint(targetColor);
                if (rootRect != null) rootRect.localScale = targetScale;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        public async Awaitable PlayEnterTransitionAsync(
            StoryCharTransition transition,
            Vector2 targetPos,
            float duration,
            CancellationToken externalCt)
        {
            if (!IsVisible) return;

            _targetAnchoredPosition = targetPos;
            _hasTargetAnchoredPosition = true;

            if (transition == StoryCharTransition.None || duration <= 0.001f)
            {
                if (rootRect != null) rootRect.anchoredPosition = targetPos;
                if (canvasGroup != null) canvasGroup.alpha = 1f;
                return;
            }

            uint version = BeginMotionCts(externalCt, out CancellationToken ct);
            try
            {
                if (transition == StoryCharTransition.Fade)
                {
                    if (rootRect != null) rootRect.anchoredPosition = targetPos;
                    if (canvasGroup != null) canvasGroup.alpha = 0f;
                    await StoryMotionUtility.LerpCanvasGroupAlphaAsync(canvasGroup, 1f, duration, ct);
                }
                else
                {
                    float dir = transition == StoryCharTransition.SlideLeft ? -1f : 1f;
                    Vector2 startPos = targetPos + new Vector2(dir * SlideDistance, 0f);
                    if (rootRect != null) rootRect.anchoredPosition = startPos;
                    if (canvasGroup != null) canvasGroup.alpha = 0f;

                    float fadeDur = Mathf.Max(0.01f, duration * 0.75f);
                    float elapsed = 0f;
                    while (elapsed < duration)
                    {
                        ct.ThrowIfCancellationRequested();
                        elapsed += Time.deltaTime;
                        float moveT = StoryMotionUtility.EaseOutCubic(elapsed / duration);
                        float fadeT = StoryMotionUtility.EaseInOutCubic(elapsed / fadeDur);
                        if (rootRect != null) rootRect.anchoredPosition = Vector2.LerpUnclamped(startPos, targetPos, moveT);
                        if (canvasGroup != null) canvasGroup.alpha = fadeT;
                        await Awaitable.NextFrameAsync(ct);
                    }
                }
            }
            finally
            {
                if (this != null && IsVisible && version == _motionVersion)
                {
                    if (rootRect != null) rootRect.anchoredPosition = targetPos;
                    if (canvasGroup != null) canvasGroup.alpha = 1f;
                }
            }
        }

        public async Awaitable PlayMoveToAsync(Vector2 targetPos, float duration, CancellationToken externalCt)
        {
            if (!IsVisible) return;

            _targetAnchoredPosition = targetPos;
            _hasTargetAnchoredPosition = true;

            uint version = BeginMotionCts(externalCt, out CancellationToken ct);
            try
            {
                await StoryMotionUtility.LerpAnchoredPositionAsync(rootRect, targetPos, duration, ct);
            }
            finally
            {
                if (this != null && IsVisible && version == _motionVersion && rootRect != null)
                {
                    rootRect.anchoredPosition = targetPos;
                }
            }
        }

        public async Awaitable PlayExitTransitionAsync(
            StoryCharTransition transition,
            float duration,
            CancellationToken externalCt)
        {
            if (!IsVisible) return;

            if (transition == StoryCharTransition.None || duration <= 0.001f)
            {
                HideImmediate();
                return;
            }

            uint version = BeginMotionCts(externalCt, out CancellationToken ct);
            try
            {
                if (transition == StoryCharTransition.Fade)
                {
                    await StoryMotionUtility.LerpCanvasGroupAlphaAsync(canvasGroup, 0f, duration, ct);
                }
                else
                {
                    float dir = transition == StoryCharTransition.SlideLeft ? -1f : 1f;
                    Vector2 startPos = rootRect != null ? rootRect.anchoredPosition : Vector2.zero;
                    Vector2 targetPos = startPos + new Vector2(dir * SlideDistance, 0f);
                    float startAlpha = canvasGroup != null ? canvasGroup.alpha : 1f;
                    float fadeDur = Mathf.Max(0.01f, duration * 0.85f);

                    float elapsed = 0f;
                    while (elapsed < duration)
                    {
                        ct.ThrowIfCancellationRequested();
                        elapsed += Time.deltaTime;
                        float moveT = StoryMotionUtility.EaseOutCubic(elapsed / duration);
                        float fadeT = StoryMotionUtility.EaseInOutCubic(elapsed / fadeDur);
                        if (rootRect != null) rootRect.anchoredPosition = Vector2.LerpUnclamped(startPos, targetPos, moveT);
                        if (canvasGroup != null) canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, fadeT);
                        await Awaitable.NextFrameAsync(ct);
                    }
                }
            }
            finally
            {
                if (this != null && version == _motionVersion)
                {
                    HideImmediate();
                }
            }
        }

        public async Awaitable PlayAnimAndEmoteAsync(
            StoryCharAnimPreset preset,
            StoryEmoteType emote,
            float duration,
            CancellationToken externalCt,
            string expressionId = null)
        {
            if (!IsVisible) return;

            if (!string.IsNullOrWhiteSpace(expressionId))
            {
                SetExpression(expressionId);
            }

            if (emote != StoryEmoteType.None)
            {
                SetEmote(emote);
            }

            CancelAndDisposeCts(ref _animCts);
            _animCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt, destroyCancellationToken);

            var pv = EnsurePortraitView();
            if (pv != null)
            {
                await pv.PlayMotionAsync((CharacterMotionPreset)(int)preset, duration, _animCts.Token);
            }
            else
            {
                await StoryMotionUtility.PlayCharAnimPresetAsync(animPivot, preset, duration, _animCts.Token);
            }
        }

        public void SetEmote(StoryEmoteType emote)
        {
            var pv = EnsurePortraitView();
            if (pv != null)
            {
                pv.SetEmote((CharacterEmoteType)(int)emote);
                return;
            }

            if (emoteBadgeRoot == null || emoteText == null) return;

            string symbol = emote switch
            {
                StoryEmoteType.Exclamation => "!",
                StoryEmoteType.Question => "?",
                StoryEmoteType.Sweat => ";;",
                StoryEmoteType.Anger => "#",
                StoryEmoteType.Heart => "♥",
                _ => string.Empty
            };

            bool active = !string.IsNullOrEmpty(symbol);
            emoteBadgeRoot.SetActive(active);
            if (active) emoteText.text = symbol;
        }

        public void CancelAllMotions()
        {
            _motionVersion++;
            CancelAndDisposeCts(ref _motionCts);
            CancelAndDisposeCts(ref _focusCts);
            CancelAndDisposeCts(ref _animCts);

            if (portraitView != null)
            {
                portraitView.CancelMotions();
            }
            else if (animPivot != null)
            {
                animPivot.anchoredPosition = Vector2.zero;
                animPivot.localRotation = Quaternion.identity;
            }
        }

        private CharacterPortraitView EnsurePortraitView()
        {
            if (portraitView == null)
            {
                portraitView = GetComponent<CharacterPortraitView>();
                if (portraitView == null)
                {
                    portraitView = gameObject.AddComponent<CharacterPortraitView>();
                }
            }

            if (faceOverlayImage == null && portraitImage != null)
            {
                Transform existing = portraitImage.transform.Find("FaceOverlay");
                if (existing != null) faceOverlayImage = existing.GetComponent<Image>();
            }

            portraitView.BindReferences(animPivot, portraitImage, faceOverlayImage, emoteBadgeRoot, emoteText);
            return portraitView;
        }

        private void ApplyTint(Color tint)
        {
            _currentTint = tint;
            if (portraitView != null)
            {
                portraitView.SetTint(tint);
            }
            else
            {
                if (portraitImage != null) portraitImage.color = tint;
                if (faceOverlayImage != null) faceOverlayImage.color = tint;
            }
        }

        private uint BeginMotionCts(CancellationToken externalCt, out CancellationToken token)
        {
            _motionVersion++;
            CancelAndDisposeCts(ref _motionCts);
            _motionCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt, destroyCancellationToken);
            token = _motionCts.Token;
            return _motionVersion;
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
