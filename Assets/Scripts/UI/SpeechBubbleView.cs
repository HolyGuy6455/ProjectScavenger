using System;
using System.Threading;
using TMPro;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Reusable stationery-style speech bubble with auto-sizing text, optional speaker tab,
    /// upward tail tracking, next indicator, and pop-in animation.
    /// </summary>
    public class SpeechBubbleView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RectTransform bubbleRect;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform tailRect;
        [SerializeField] private GameObject speakerTagRoot;
        [SerializeField] private RectTransform speakerTagRect;
        [SerializeField] private TMP_Text speakerNameText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private GameObject nextIndicator;

        [Header("Layout")]
        [SerializeField] private float minWidth = 480f;
        [SerializeField] private float maxWidth = 1040f;
        [SerializeField] private float minHeight = 160f;
        [SerializeField] private float maxHeight = 355f;
        [SerializeField] private float horizontalPadding = 104f;
        [SerializeField] private float verticalPadding = 88f;
        [SerializeField] private float screenMargin = 64f;
        [SerializeField] private float speakerTagHorizontalPadding = 62f;
        [SerializeField] private float speakerTagMinWidth = 165f;
        [SerializeField] private float speakerTagMaxWidth = 440f;
        [SerializeField] private float speakerTagMinBubbleGap = 130f;
        [SerializeField] private float tailSideInset = 56f;
        [SerializeField] private float speakerTagTailClearance = 68f;

        private CancellationTokenSource _popInCts;
        private TMP_FontAsset _speakerOrigFont;
        private TMP_FontAsset _bodyOrigFont;
        private bool _hasSpeaker;
        private float _speakerTagWidth;
        private float _currentWidth;

        public TMP_Text BodyText => bodyText;
        public RectTransform BubbleRect => bubbleRect != null ? bubbleRect : transform as RectTransform;
        public bool IsVisible => gameObject.activeSelf;

        private void Awake()
        {
            CacheOriginalFonts();
        }

        private void OnDisable()
        {
            CancelPopIn();
        }

        private void OnDestroy()
        {
            CancelPopIn();
        }

        public void BindReferences(
            RectTransform rect,
            CanvasGroup group,
            RectTransform tail,
            GameObject speakerRoot,
            RectTransform speakerRect,
            TMP_Text speakerText,
            TMP_Text body,
            GameObject nextArrow)
        {
            bubbleRect = rect;
            canvasGroup = group;
            tailRect = tail;
            speakerTagRoot = speakerRoot;
            speakerTagRect = speakerRect != null
                ? speakerRect
                : (speakerRoot != null ? speakerRoot.GetComponent<RectTransform>() : null);
            speakerNameText = speakerText;
            bodyText = body;
            nextIndicator = nextArrow;
        }

        public void ConfigureLayoutBounds(float minW, float maxW, float minH, float maxH, float margin = 64f)
        {
            minWidth = minW;
            maxWidth = maxW;
            minHeight = minH;
            maxHeight = maxH;
            screenMargin = margin;
        }

        /// <summary>
        /// Updates speaker tab, resizes the bubble to fit content, resets visible characters for
        /// typewriter playback, and returns BodyText without modifying anchoredPosition.
        /// </summary>
        public TMP_Text PrepareMessage(string content, string speakerName = null, bool showNextIndicator = false)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                Hide();
                return null;
            }

            CacheOriginalFonts();
            gameObject.SetActive(true);
            if (canvasGroup != null) canvasGroup.alpha = 1f;
            SetNextIndicatorVisible(showNextIndicator);

            _hasSpeaker = !string.IsNullOrWhiteSpace(speakerName);
            _speakerTagWidth = 0f;
            if (speakerTagRoot != null) speakerTagRoot.SetActive(_hasSpeaker);

            if (speakerNameText != null && _hasSpeaker)
            {
                ApplyLocalizedFont(speakerNameText, _speakerOrigFont);
                speakerNameText.text = speakerName;
                Vector2 prefSpeaker = speakerNameText.GetPreferredValues(speakerName);
                _speakerTagWidth = Mathf.Clamp(
                    Mathf.Ceil(prefSpeaker.x + speakerTagHorizontalPadding),
                    speakerTagMinWidth,
                    speakerTagMaxWidth);
                if (speakerTagRect != null)
                {
                    speakerTagRect.sizeDelta = new Vector2(_speakerTagWidth, speakerTagRect.sizeDelta.y);
                }
            }

            if (bodyText != null)
            {
                ApplyLocalizedFont(bodyText, _bodyOrigFont);
                bodyText.text = content;
                ResizeToFitContent(content);
                bodyText.maxVisibleCharacters = 0;
            }

            return bodyText;
        }

        public void ShowImmediate(
            string content,
            string speakerName = null,
            bool showNextIndicator = false,
            bool playPopIn = false)
        {
            TMP_Text body = PrepareMessage(content, speakerName, showNextIndicator);
            if (body == null) return;

            body.maxVisibleCharacters = int.MaxValue;
            body.ForceMeshUpdate();
            if (playPopIn) PlayPopIn();
        }

        /// <summary>
        /// Clamps the bubble horizontally within stage bounds around targetX and aligns the upward tail.
        /// </summary>
        public void SetHorizontalTarget(float targetX, float anchoredY, bool showTail = true, float? stageWidthOverride = null)
        {
            RectTransform rt = BubbleRect;
            if (rt == null) return;

            float stageWidth = stageWidthOverride.HasValue && stageWidthOverride.Value > 1f
                ? stageWidthOverride.Value
                : 1920f;
            if (!stageWidthOverride.HasValue && rt.parent is RectTransform parentRt && parentRt.rect.width > 100f)
            {
                stageWidth = parentRt.rect.width;
            }

            float bubbleW = _currentWidth > 0f ? _currentWidth : rt.sizeDelta.x;
            float halfStage = stageWidth * 0.5f;
            float minBubbleX = -halfStage + screenMargin + bubbleW * 0.5f;
            float maxBubbleX = halfStage - screenMargin - bubbleW * 0.5f;
            float bubbleX = minBubbleX <= maxBubbleX
                ? Mathf.Clamp(targetX, minBubbleX, maxBubbleX)
                : 0f;

            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(bubbleX, anchoredY);

            SetTailVisible(showTail);
            if (showTail)
            {
                SetTailOffsetX(targetX - bubbleX);
            }
        }

        public void SetTailVisible(bool visible)
        {
            if (tailRect != null) tailRect.gameObject.SetActive(visible);
        }

        public void SetTailOffsetX(float localX)
        {
            if (tailRect == null) return;
            RectTransform rt = BubbleRect;
            float bubbleW = _currentWidth > 0f ? _currentWidth : (rt != null ? rt.sizeDelta.x : minWidth);

            float rightSafeLimit = bubbleW * 0.5f - tailSideInset;
            float leftTagEdge = _hasSpeaker
                ? (-bubbleW * 0.5f + speakerTagTailClearance + _speakerTagWidth)
                : (-bubbleW * 0.5f + tailSideInset);
            float leftSafeLimit = Mathf.Min(rightSafeLimit, leftTagEdge);
            float clampedX = Mathf.Clamp(localX, leftSafeLimit, rightSafeLimit);
            tailRect.anchoredPosition = new Vector2(clampedX, tailRect.anchoredPosition.y);
        }

        public void SetNextIndicatorVisible(bool visible)
        {
            if (nextIndicator != null) nextIndicator.SetActive(visible);
        }

        public void PlayPopIn()
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            RectTransform rt = BubbleRect;
            if (rt == null) return;

            CancelPopIn();
            _popInCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunPopInAsync(rt, _popInCts.Token);
        }

        public void CancelPopIn()
        {
            var old = _popInCts;
            _popInCts = null;
            if (old != null)
            {
                old.Cancel();
                old.Dispose();
            }

            RectTransform rt = BubbleRect;
            if (rt != null) rt.localScale = Vector3.one;
        }

        public void Hide()
        {
            CancelPopIn();
            SetNextIndicatorVisible(false);
            gameObject.SetActive(false);
        }

        private void ResizeToFitContent(string content)
        {
            RectTransform rt = BubbleRect;
            if (rt == null || bodyText == null) return;

            float maxTextW = Mathf.Max(180f, maxWidth - horizontalPadding);
            float minTextW = Mathf.Max(120f, minWidth - horizontalPadding);

            Vector2 natural = bodyText.GetPreferredValues(content);
            float innerW = Mathf.Clamp(natural.x, minTextW, maxTextW);
            Vector2 wrapped = bodyText.GetPreferredValues(content, innerW, 0f);

            float minForTag = _hasSpeaker ? Mathf.Max(minWidth, _speakerTagWidth + speakerTagMinBubbleGap) : minWidth;
            float bubbleW = Mathf.Clamp(Mathf.Ceil(innerW + horizontalPadding + 6f), minForTag, maxWidth);
            float bubbleH = Mathf.Clamp(Mathf.Ceil(wrapped.y + verticalPadding), minHeight, maxHeight);

            _currentWidth = bubbleW;
            rt.sizeDelta = new Vector2(bubbleW, bubbleH);
        }

        private async void RunPopInAsync(RectTransform rt, CancellationToken ct)
        {
            const float dur = 0.12f;
            try
            {
                float elapsed = 0f;
                rt.localScale = new Vector3(0.93f, 0.93f, 1f);
                while (elapsed < dur)
                {
                    ct.ThrowIfCancellationRequested();
                    if (rt == null) return;
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / dur);
                    float eased = 1f - Mathf.Pow(1f - t, 3f);
                    float s = Mathf.Lerp(0.93f, 1f, eased);
                    rt.localScale = new Vector3(s, s, 1f);
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (rt != null) rt.localScale = Vector3.one;
            }
        }

        private void CacheOriginalFonts()
        {
            if (_speakerOrigFont == null && speakerNameText != null) _speakerOrigFont = speakerNameText.font;
            if (_bodyOrigFont == null && bodyText != null) _bodyOrigFont = bodyText.font;
        }

        private static void ApplyLocalizedFont(TMP_Text text, TMP_FontAsset originalFont)
        {
            if (text == null || originalFont == null) return;
            TMP_FontAsset resolved = LocalizationManager.ResolveFont(originalFont);
            if (resolved != null && text.font != resolved)
            {
                text.font = resolved;
            }
        }
    }
}
