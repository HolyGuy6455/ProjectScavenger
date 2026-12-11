using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public sealed class KeywordTooltipView : MonoBehaviour
    {
        private const float MaxTooltipWidth = 440f;
        private const float VerticalGapPx = 14f;
        private const float CanvasMarginPx = 24f;

        private static readonly Color CardBgColor = new Color(1.0f, 0.992f, 0.973f, 0.98f);
        private static readonly Color BorderColor = new Color(0.835f, 0.796f, 0.749f, 1.0f);
        private static readonly Color BodyColor = new Color(0.376f, 0.337f, 0.314f, 1.0f);

        private static readonly Dictionary<Canvas, KeywordTooltipView> InstancesByCanvas = new Dictionary<Canvas, KeywordTooltipView>();
        private static KeywordTooltipView _activeView;

        private Canvas _ownerCanvas;
        private RectTransform _rootRect;
        private TextMeshProUGUI _headerText;
        private TextMeshProUGUI _bodyText;
        private LayoutElement _cardLayoutElement;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            InstancesByCanvas.Clear();
            _activeView = null;
        }

        public static void Show(Canvas rootCanvas, Vector2 screenTopCenter, Vector2 screenBottomCenter, KeywordEntry entry)
        {
            if (rootCanvas == null || entry == null) return;

            KeywordTooltipView view = GetOrCreate(rootCanvas);
            if (_activeView != null && _activeView != view)
            {
                _activeView.gameObject.SetActive(false);
            }

            _activeView = view;
            view.ShowInternal(rootCanvas, screenTopCenter, screenBottomCenter, entry);
        }

        public static void Hide()
        {
            if (_activeView != null)
            {
                _activeView.gameObject.SetActive(false);
                _activeView = null;
            }
        }

        private static KeywordTooltipView GetOrCreate(Canvas rootCanvas)
        {
            if (InstancesByCanvas.TryGetValue(rootCanvas, out KeywordTooltipView existing) && existing != null)
            {
                return existing;
            }

            List<Canvas> staleKeys = null;
            foreach (var kvp in InstancesByCanvas)
            {
                if (kvp.Key == null || kvp.Value == null)
                {
                    if (staleKeys == null) staleKeys = new List<Canvas>();
                    staleKeys.Add(kvp.Key);
                }
            }
            if (staleKeys != null)
            {
                for (int i = 0; i < staleKeys.Count; i++)
                {
                    InstancesByCanvas.Remove(staleKeys[i]);
                }
            }

            var go = new GameObject("KeywordTooltipPopup", typeof(RectTransform));
            go.transform.SetParent(rootCanvas.transform, false);

            var view = go.AddComponent<KeywordTooltipView>();
            view._ownerCanvas = rootCanvas;
            view.BuildUi();
            go.SetActive(false);
            InstancesByCanvas[rootCanvas] = view;
            return view;
        }

        private void BuildUi()
        {
            _rootRect = (RectTransform)transform;
            _rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            _rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            _rootRect.pivot = new Vector2(0.5f, 0.5f);

            Image bg = gameObject.AddComponent<Image>();
            bg.color = CardBgColor;
            bg.raycastTarget = false;

            Outline outline = gameObject.AddComponent<Outline>();
            outline.effectColor = BorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.16f);
            shadow.effectDistance = new Vector2(0f, -4f);

            VerticalLayoutGroup vlg = gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(20, 20, 14, 14);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _cardLayoutElement = gameObject.AddComponent<LayoutElement>();
            _cardLayoutElement.preferredWidth = MaxTooltipWidth;

            _headerText = CreateTextChild("HeaderText", 26f, Color.white);
            _bodyText = CreateTextChild("BodyText", 22f, BodyColor);
        }

        private TextMeshProUGUI CreateTextChild(string childName, float fontSize, Color color)
        {
            var go = new GameObject(childName, typeof(RectTransform));
            go.transform.SetParent(transform, false);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            LocalizedText.ApplyFont(tmp);
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.richText = true;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.alignment = TextAlignmentOptions.Left;
            tmp.raycastTarget = false;

            TMP_SpriteAsset spriteAsset = KeywordCatalog.GetSpriteAsset();
            if (spriteAsset != null)
            {
                tmp.spriteAsset = spriteAsset;
            }

            return tmp;
        }

        private void ShowInternal(Canvas rootCanvas, Vector2 screenTopCenter, Vector2 screenBottomCenter, KeywordEntry entry)
        {
            TMP_SpriteAsset spriteAsset = KeywordCatalog.GetSpriteAsset();
            if (spriteAsset != null && _headerText != null)
            {
                _headerText.spriteAsset = spriteAsset;
            }

            if (_headerText != null)
            {
                LocalizedText.ApplyFont(_headerText);
                string title = entry.GetTitle();
                _headerText.text = $"<color={entry.ColorHex}><sprite name=\"{entry.SpriteName}\" tint=1> <b>{title}</b></color>";
            }

            if (_bodyText != null)
            {
                LocalizedText.ApplyFont(_bodyText);
                _bodyText.text = entry.GetDescription();
            }

            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            // First pass at natural width, clamp width if narrower than MaxTooltipWidth
            _cardLayoutElement.enabled = false;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_rootRect);
            if (_rootRect.rect.width > MaxTooltipWidth)
            {
                _cardLayoutElement.enabled = true;
                _cardLayoutElement.preferredWidth = MaxTooltipWidth;
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rootRect);
            }

            PositionTooltip(rootCanvas, screenTopCenter, screenBottomCenter);
        }

        private void PositionTooltip(Canvas rootCanvas, Vector2 screenTopCenter, Vector2 screenBottomCenter)
        {
            RectTransform canvasRect = rootCanvas.transform as RectTransform;
            if (canvasRect == null) return;

            Camera uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenTopCenter, uiCamera, out Vector2 topLocal);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenBottomCenter, uiCamera, out Vector2 bottomLocal);

            Vector2 size = _rootRect.rect.size;
            Rect bounds = canvasRect.rect;

            float halfW = size.x * 0.5f;
            float halfH = size.y * 0.5f;

            float centerY = topLocal.y + VerticalGapPx + halfH;
            if (centerY + halfH > bounds.yMax - CanvasMarginPx)
            {
                centerY = bottomLocal.y - VerticalGapPx - halfH;
            }

            float minY = bounds.yMin + CanvasMarginPx + halfH;
            float maxY = bounds.yMax - CanvasMarginPx - halfH;
            if (minY <= maxY)
            {
                centerY = Mathf.Clamp(centerY, minY, maxY);
            }

            float minX = bounds.xMin + CanvasMarginPx + halfW;
            float maxX = bounds.xMax - CanvasMarginPx - halfW;
            float centerX = minX <= maxX ? Mathf.Clamp(topLocal.x, minX, maxX) : 0f;

            _rootRect.anchoredPosition = new Vector2(centerX, centerY);
        }

        private void OnDisable()
        {
            if (_activeView == this)
            {
                _activeView = null;
            }
        }

        private void OnDestroy()
        {
            if (_activeView == this)
            {
                _activeView = null;
            }

            if (!ReferenceEquals(_ownerCanvas, null)
                && InstancesByCanvas.TryGetValue(_ownerCanvas, out KeywordTooltipView current)
                && current == this)
            {
                InstancesByCanvas.Remove(_ownerCanvas);
            }
            _ownerCanvas = null;
        }
    }
}
