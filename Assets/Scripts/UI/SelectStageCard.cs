using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    [ExecuteAlways]
    public class SelectStageCard : MonoBehaviour
    {
        public const float DEFAULT_CARD_ASPECT_RATIO = 0.48f;
        public const float DEFAULT_CARD_WIDTH = 309.1f;

        private static readonly Color UnlockedCardFillColor = new Color(1.000f, 0.992f, 0.973f, 1f);
        private static readonly Color UnlockedCardStrokeColor = new Color(0.345f, 0.471f, 0.380f, 1f);
        private static readonly Color LockedCardFillColor = new Color(0.937f, 0.922f, 0.886f, 1f);
        private static readonly Color LockedCardStrokeColor = new Color(0.745f, 0.710f, 0.655f, 1f);

        [Header("UI References")]
        [SerializeField] private Button cardButton;
        [SerializeField] private Image previewImage;
        [SerializeField] private TextMeshProUGUI recordNumberText;
        [SerializeField] private GameObject recommendBadgeObject;
        [SerializeField] private TextMeshProUGUI stageNameText;
        [SerializeField] private TextMeshProUGUI stageDescText;
        [SerializeField] private LayoutElement layoutElement;
        [SerializeField] private float cardAspectRatio = DEFAULT_CARD_ASPECT_RATIO;
        [SerializeField] private bool lockCardWidth = true;
        [SerializeField] private float fixedCardWidth = DEFAULT_CARD_WIDTH;

        [Header("Lock State UI")]
        [SerializeField] private FigmaImage cardFrameImage;
        [SerializeField] private GameObject lockOverlayObject;
        [SerializeField] private CanvasGroup infoCanvasGroup;
        [SerializeField] private GameObject enterArrowObject;

        private StageData _stageData;
        private bool _isLocked;
        private Action<StageData> _onClickCallback;
        private Action<StageData> _onLockedClickCallback;

        public bool IsLocked => _isLocked;

        private void Awake()
        {
            if (layoutElement == null)
            {
                layoutElement = GetComponent<LayoutElement>();
            }

            BindButtonIfNeeded();
        }

        private void BindButtonIfNeeded()
        {
            if (!Application.isPlaying) return;

            if (cardButton == null)
            {
                cardButton = GetComponentInChildren<Button>(true);
            }

            if (cardButton != null)
            {
                cardButton.onClick.RemoveListener(HandleClick);
                cardButton.onClick.AddListener(HandleClick);
            }
        }

        private void OnEnable()
        {
            UpdatePreferredWidthFromHeight();
        }

        private void OnRectTransformDimensionsChange()
        {
            UpdatePreferredWidthFromHeight();
        }

        public void UpdatePreferredWidthFromHeight()
        {
            if (layoutElement == null)
            {
                layoutElement = GetComponent<LayoutElement>();
                if (layoutElement == null) return;
            }

            if (lockCardWidth)
            {
                float lockedWidth = fixedCardWidth > 1f ? fixedCardWidth : DEFAULT_CARD_WIDTH;
                if (Mathf.Abs(layoutElement.preferredWidth - lockedWidth) > 0.5f ||
                    Mathf.Abs(layoutElement.minWidth - lockedWidth) > 0.5f)
                {
                    layoutElement.preferredWidth = lockedWidth;
                    layoutElement.minWidth = lockedWidth;
                }
                return;
            }

            RectTransform rt = transform as RectTransform;
            if (rt == null) return;

            float height = rt.rect.height;
            if (height <= 1f && rt.parent is RectTransform parentRt)
            {
                height = parentRt.rect.height;
            }

            if (height > 1f)
            {
                float ratio = cardAspectRatio > 0.05f ? cardAspectRatio : DEFAULT_CARD_ASPECT_RATIO;
                float targetWidth = Mathf.Round(height * ratio * 10f) / 10f;
                if (Mathf.Abs(layoutElement.preferredWidth - targetWidth) > 0.5f)
                {
                    layoutElement.preferredWidth = targetWidth;
                    layoutElement.minWidth = targetWidth;
                }
            }
        }

        public void Setup(StageData stageData, int displayIndex, Action<StageData> onClickCallback)
        {
            Setup(stageData, displayIndex, false, onClickCallback, null);
        }

        public void Setup(
            StageData stageData,
            int displayIndex,
            bool isLocked,
            Action<StageData> onClickCallback,
            Action<StageData> onLockedClickCallback = null)
        {
            _stageData = stageData;
            _onClickCallback = onClickCallback;
            _onLockedClickCallback = onLockedClickCallback;

            if (stageData == null)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            BindButtonIfNeeded();

            if (recordNumberText != null)
            {
                LocalizedText.ApplyFont(recordNumberText);
                recordNumberText.text = $"FIELD / {displayIndex:D2}";
            }

            // if (recommendBadgeObject != null)
            // {
            //     recommendBadgeObject.SetActive(displayIndex == 1);
            // }

            if (stageNameText != null)
            {
                LocalizedText.ApplyFont(stageNameText);
                string localizedName = stageData.GetLocalizedName();
                stageNameText.text = string.IsNullOrEmpty(localizedName) ? stageData.name : localizedName;
            }

            if (stageDescText != null)
            {
                LocalizedText.ApplyFont(stageDescText);
                string localizedDesc = stageData.GetLocalizedDesc();
                stageDescText.text = string.IsNullOrEmpty(localizedDesc) ? stageData.desc : localizedDesc;
            }

            if (previewImage != null && !string.IsNullOrEmpty(stageData.previewImage))
            {
                Sprite sp = SpriteManager.Instance.LoadSprite(stageData.previewImage);
                if (sp != null)
                {
                    previewImage.sprite = sp;
                    var fitter = previewImage.GetComponent<AspectRatioFitter>();
                    if (fitter != null && sp.rect.height > 0f)
                    {
                        fitter.aspectRatio = sp.rect.width / sp.rect.height;
                    }
                }
            }

            SetLocked(isLocked);
            UpdatePreferredWidthFromHeight();
        }

        public void SetLocked(bool isLocked)
        {
            _isLocked = isLocked;

            if (lockOverlayObject != null)
            {
                lockOverlayObject.SetActive(isLocked);
            }

            if (cardFrameImage == null)
            {
                cardFrameImage = GetComponent<FigmaImage>();
            }

            if (cardFrameImage != null)
            {
                cardFrameImage.FillColor = isLocked ? LockedCardFillColor : UnlockedCardFillColor;
                cardFrameImage.StrokeColor = isLocked ? LockedCardStrokeColor : UnlockedCardStrokeColor;
                cardFrameImage.SetAllDirty();
            }

            if (infoCanvasGroup != null)
            {
                infoCanvasGroup.alpha = isLocked ? 0.55f : 1f;
            }

            if (enterArrowObject != null)
            {
                enterArrowObject.SetActive(!isLocked);
            }

            if (isLocked && recommendBadgeObject != null)
            {
                recommendBadgeObject.SetActive(false);
            }
        }

        private void HandleClick()
        {
            if (_stageData == null) return;

            if (_isLocked)
            {
                _onLockedClickCallback?.Invoke(_stageData);
                return;
            }

            _onClickCallback?.Invoke(_stageData);
        }
    }
}
