using System;
using System.Threading;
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
        [SerializeField] private GameObject emoteBadgeRoot;
        [SerializeField] private TMP_Text emoteText;

        private CancellationTokenSource _motionCts;
        private CancellationTokenSource _focusCts;
        private CancellationTokenSource _animCts;
        private uint _motionVersion;
        private float _baseScale = 1f;

        public int CharId { get; private set; }
        public bool IsVisible { get; private set; }

        private void OnDisable()
        {
            CancelAllMotions();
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
            TMP_Text emoteLabel)
        {
            rootRect = root;
            animPivot = pivot;
            canvasGroup = group;
            portraitImage = portrait;
            emoteBadgeRoot = emoteRoot;
            emoteText = emoteLabel;
        }

        public void ConfigureImmediate(
            int charId,
            Sprite sprite,
            Vector2 targetPos,
            float scale,
            bool flipX,
            bool focused,
            StoryEmoteType emote)
        {
            CancelAllMotions();

            CharId = charId;
            _baseScale = scale > 0.01f ? scale : 1f;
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

            if (portraitImage != null)
            {
                portraitImage.sprite = sprite;
                portraitImage.enabled = sprite != null;
                portraitImage.preserveAspect = true;
                portraitImage.color = focused ? FocusedTint : DimmedTint;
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
            CharId = 0;
            IsVisible = false;
            SetEmote(StoryEmoteType.None);
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        public void SetFocused(bool focused, bool immediate, float duration = 0.18f)
        {
            if (!IsVisible) return;

            Color targetColor = focused ? FocusedTint : DimmedTint;
            Vector3 targetScale = Vector3.one * (_baseScale * (focused ? FocusedScaleMultiplier : DimmedScaleMultiplier));

            if (immediate || !Application.isPlaying || duration <= 0.001f)
            {
                CancelAndDisposeCts(ref _focusCts);
                if (portraitImage != null) portraitImage.color = targetColor;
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
                Color fromColor = portraitImage != null ? portraitImage.color : targetColor;
                Vector3 fromScale = rootRect != null ? rootRect.localScale : targetScale;

                float elapsed = 0f;
                while (elapsed < duration)
                {
                    ct.ThrowIfCancellationRequested();
                    elapsed += Time.deltaTime;
                    float eased = StoryMotionUtility.EaseOutCubic(elapsed / duration);
                    if (portraitImage != null) portraitImage.color = Color.Lerp(fromColor, targetColor, eased);
                    if (rootRect != null) rootRect.localScale = Vector3.LerpUnclamped(fromScale, targetScale, eased);
                    await Awaitable.NextFrameAsync(ct);
                }

                if (portraitImage != null) portraitImage.color = targetColor;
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
            CancellationToken externalCt)
        {
            if (!IsVisible) return;
            if (emote != StoryEmoteType.None)
            {
                SetEmote(emote);
            }

            CancelAndDisposeCts(ref _animCts);
            _animCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt, destroyCancellationToken);
            await StoryMotionUtility.PlayCharAnimPresetAsync(animPivot, preset, duration, _animCts.Token);
        }

        public void SetEmote(StoryEmoteType emote)
        {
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

            if (animPivot != null)
            {
                animPivot.anchoredPosition = Vector2.zero;
                animPivot.localRotation = Quaternion.identity;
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
