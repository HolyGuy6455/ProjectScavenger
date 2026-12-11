using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Scavenger.UI
{
    [RequireComponent(typeof(TMP_Text))]
    public sealed class KeywordTooltipTrigger : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const float DragCancelThresholdPx = 18f;

        [SerializeField] private float holdDelaySeconds = 0.15f;

        private TMP_Text _tmpText;
        private Action _onNonKeywordClick;
        private bool _isHolding;
        private bool _tooltipShown;
        private float _pressStartTime;
        private Vector2 _pressScreenPos;
        private int _pendingLinkIndex = -1;
        private KeywordEntry _pendingEntry;
        private PointerEventData _activePointerData;

        private void Awake()
        {
            _tmpText = GetComponent<TMP_Text>();
        }

        public void SetNonKeywordClickFallback(Action onNonKeywordClick)
        {
            _onNonKeywordClick = onNonKeywordClick;
        }

        private void Update()
        {
            if (!_isHolding || _tooltipShown || _pendingEntry == null) return;

            if (_activePointerData != null && Vector2.Distance(_activePointerData.position, _pressScreenPos) > DragCancelThresholdPx)
            {
                _isHolding = false;
                _pendingLinkIndex = -1;
                _pendingEntry = null;
                _activePointerData = null;
                return;
            }

            if (Time.unscaledTime - _pressStartTime >= holdDelaySeconds)
            {
                ShowTooltipForPendingLink();
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            CancelHoldAndHideTooltip();

            if (_tmpText == null) _tmpText = GetComponent<TMP_Text>();
            if (_tmpText == null) return;

            int linkIndex = TMP_TextUtilities.FindIntersectingLink(_tmpText, eventData.position, eventData.pressEventCamera);
            if (linkIndex < 0) return;

            TMP_LinkInfo linkInfo = _tmpText.textInfo.linkInfo[linkIndex];
            string linkId = linkInfo.GetLinkID();
            if (!KeywordCatalog.TryGetById(linkId, out KeywordEntry entry)) return;

            _isHolding = true;
            _tooltipShown = false;
            _pressStartTime = Time.unscaledTime;
            _pressScreenPos = eventData.position;
            _pendingLinkIndex = linkIndex;
            _pendingEntry = entry;
            _activePointerData = eventData;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isHolding = false;
            _pendingLinkIndex = -1;
            _pendingEntry = null;
            _activePointerData = null;
            KeywordTooltipView.Hide();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHolding = false;
            _pendingLinkIndex = -1;
            _pendingEntry = null;
            _activePointerData = null;
            KeywordTooltipView.Hide();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            bool shownDuringPress = _tooltipShown;
            _tooltipShown = false;

            if (!shownDuringPress)
            {
                _onNonKeywordClick?.Invoke();
            }
        }

        private void OnDisable()
        {
            CancelHoldAndHideTooltip();
        }

        private void CancelHoldAndHideTooltip()
        {
            _isHolding = false;
            _tooltipShown = false;
            _pendingLinkIndex = -1;
            _pendingEntry = null;
            _activePointerData = null;
            KeywordTooltipView.Hide();
        }

        private void ShowTooltipForPendingLink()
        {
            Canvas canvas = _tmpText != null ? _tmpText.canvas : null;
            Canvas rootCanvas = canvas != null ? canvas.rootCanvas : GetComponentInParent<Canvas>()?.rootCanvas;
            if (rootCanvas == null || _tmpText == null)
            {
                _isHolding = false;
                return;
            }

            Vector2 topScreen;
            Vector2 bottomScreen;
            if (!TryGetLinkScreenBounds(_pendingLinkIndex, rootCanvas, out topScreen, out bottomScreen))
            {
                topScreen = _pressScreenPos;
                bottomScreen = _pressScreenPos;
            }

            _tooltipShown = true;
            KeywordTooltipView.Show(rootCanvas, topScreen, bottomScreen, _pendingEntry);
        }

        private bool TryGetLinkScreenBounds(int linkIndex, Canvas rootCanvas, out Vector2 topCenter, out Vector2 bottomCenter)
        {
            topCenter = default;
            bottomCenter = default;

            TMP_TextInfo textInfo = _tmpText.textInfo;
            if (textInfo == null || linkIndex < 0 || linkIndex >= textInfo.linkCount) return false;

            TMP_LinkInfo linkInfo = textInfo.linkInfo[linkIndex];
            int firstChar = linkInfo.linkTextfirstCharacterIndex;
            int lastChar = firstChar + linkInfo.linkTextLength - 1;

            bool hasBounds = false;
            Vector2 minLocal = default;
            Vector2 maxLocal = default;

            for (int i = firstChar; i <= lastChar && i < textInfo.characterCount; i++)
            {
                TMP_CharacterInfo charInfo = textInfo.characterInfo[i];
                if (!charInfo.isVisible) continue;

                if (!hasBounds)
                {
                    minLocal = charInfo.bottomLeft;
                    maxLocal = charInfo.topRight;
                    hasBounds = true;
                }
                else
                {
                    minLocal.x = Mathf.Min(minLocal.x, charInfo.bottomLeft.x);
                    minLocal.y = Mathf.Min(minLocal.y, charInfo.bottomLeft.y);
                    maxLocal.x = Mathf.Max(maxLocal.x, charInfo.topRight.x);
                    maxLocal.y = Mathf.Max(maxLocal.y, charInfo.topRight.y);
                }
            }

            if (!hasBounds) return false;

            Camera uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
            float midX = (minLocal.x + maxLocal.x) * 0.5f;
            Vector3 worldTop = _tmpText.rectTransform.TransformPoint(new Vector3(midX, maxLocal.y, 0f));
            Vector3 worldBottom = _tmpText.rectTransform.TransformPoint(new Vector3(midX, minLocal.y, 0f));

            topCenter = RectTransformUtility.WorldToScreenPoint(uiCamera, worldTop);
            bottomCenter = RectTransformUtility.WorldToScreenPoint(uiCamera, worldBottom);
            return true;
        }
    }
}
