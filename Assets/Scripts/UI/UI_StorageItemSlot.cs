using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    public class UI_StorageItemSlot : MonoBehaviour
    {
        [SerializeField] private Image iconImage;
        [SerializeField] private TextMeshProUGUI amountText;
        [SerializeField] private TextMeshProUGUI nameText; // 슬롯에 이름이 표시되는 경우 사용
        [SerializeField] private Button button; // 슬롯 클릭 버튼
        [SerializeField] private GameObject selectedBackground; // 선택 시 표시될 배경
        [SerializeField] private GameObject rootObject; // 비어있을 때 꺼질 전체 부모 오브젝트
        [SerializeField] private FigmaImage rarityFrame;

        private const float StorageAccentedStrokeWidth = 2.5f;
        private const float StorageFillTintStrength = 0.18f;

        private const float SelectedScaleFactor = 1.04f;
        private const float PulsePeriodSeconds = 1.5f;
        private const float OuterStrokeMinWidth = 3.5f;
        private const float OuterStrokeMaxWidth = 4.6f;
        private const float InnerStrokeWidth = 2.2f;
        private const float InnerInsetPx = 3.5f;
        private static readonly Color OuterDarkColor = new Color(0.180f, 0.149f, 0.125f, 1f);
        private static readonly Color OuterAccentColor = new Color(0.184f, 0.478f, 0.282f, 1f);
        private static readonly Color InnerBrightColor = new Color(1.0f, 0.992f, 0.973f, 0.96f);

        private FigmaFrameVisualBackup _rarityFrameBackup;
        private FigmaImage _outerSelectFrame;
        private FigmaImage _innerSelectFrame;
        private Vector3 _baseRootScale = Vector3.one;
        private bool _hasCapturedRootScale;
        private bool _isSelected;
        private float _pulseElapsed;
        private int _currentItemId;
        public int CurrentItemId => _currentItemId;

        private Action<int> _onClickCallback;

        private void Awake()
        {
            EnsureRarityFrame();
            EnsureSelectionVisuals();
            if (button == null) button = GetComponent<Button>();
            if (button != null)
            {
                button.onClick.AddListener(OnSlotClicked);
            }
        }

        private void OnDisable()
        {
            if (_hasCapturedRootScale)
            {
                Transform scaleTarget = rootObject != null ? rootObject.transform : transform;
                if (scaleTarget != null)
                {
                    scaleTarget.localScale = _baseRootScale;
                }
            }
        }

        private void Update()
        {
            if (!_isSelected || selectedBackground == null || !selectedBackground.activeInHierarchy) return;

            _pulseElapsed += Time.unscaledDeltaTime;
            float t = 0.5f - 0.5f * Mathf.Cos(_pulseElapsed * (Mathf.PI * 2f / PulsePeriodSeconds));
            ApplySelectionPulse(t);
        }

        private void EnsureRarityFrame()
        {
            if (rarityFrame == null)
            {
                Transform target = (rootObject != null ? rootObject.transform : transform).Find("UnSelected");
                if (target == null)
                {
                    target = transform.Find("Root/UnSelected");
                }
                if (target != null)
                {
                    rarityFrame = target.GetComponent<FigmaImage>();
                }
            }
            _rarityFrameBackup.CaptureIfNeeded(rarityFrame);
        }

        private void ApplyRarityVisual(ItemRarity? rarity)
        {
            EnsureRarityFrame();
            ItemRarityPalette.ApplyToFigmaFrame(
                rarityFrame,
                ref _rarityFrameBackup,
                rarity,
                StorageAccentedStrokeWidth,
                StorageFillTintStrength);
        }

        public void Setup(int itemId, int amount, Action<int> onClick)
        {
            _currentItemId = itemId;
            _onClickCallback = onClick;

            if (itemId == 0 || amount <= 0 || DataManager.Instance == null)
            {
                SetEmpty();
                return;
            }

            if (rootObject != null) rootObject.SetActive(true);

            ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
            if (data != null)
            {
                ApplyRarityVisual(data.Rarity);
                if (iconImage != null && !string.IsNullOrEmpty(data.uiResource))
                {
                    Sprite sprite = SpriteManager.Instance.LoadSprite(data.uiResource);
                    
                    if (sprite != null)
                    {
                        iconImage.sprite = sprite;
                        iconImage.enabled = true;
                    }
                    else
                    {
                        iconImage.enabled = false;
                    }
                }

                if (nameText != null)
                {
                    LocalizedText.ApplyFont(nameText);
                    nameText.text = data.GetLocalizedName();
                }
            }
            else
            {
                SetEmpty();
                return;
            }

            if (amountText != null)
            {
                amountText.gameObject.SetActive(true);
                amountText.text = amount.ToString();
            }

            if (button != null) button.interactable = true;
        }

        public void SetSelected(bool isSelected)
        {
            EnsureSelectionVisuals();
            _isSelected = isSelected;

            if (selectedBackground != null)
            {
                selectedBackground.SetActive(isSelected);
            }

            Transform scaleTarget = rootObject != null ? rootObject.transform : transform;
            if (scaleTarget != null)
            {
                scaleTarget.localScale = isSelected ? _baseRootScale * SelectedScaleFactor : _baseRootScale;
            }

            _pulseElapsed = 0f;
            if (isSelected)
            {
                ApplySelectionPulse(0f);
            }
        }

        private void EnsureSelectionVisuals()
        {
            if (!_hasCapturedRootScale)
            {
                Transform scaleTarget = rootObject != null ? rootObject.transform : transform;
                if (scaleTarget != null)
                {
                    _baseRootScale = scaleTarget.localScale;
                    _hasCapturedRootScale = true;
                }
            }

            if (selectedBackground == null) return;

            if (_outerSelectFrame == null)
            {
                _outerSelectFrame = selectedBackground.GetComponent<FigmaImage>();
            }
            if (_outerSelectFrame != null)
            {
                _outerSelectFrame.FillColor = Color.clear;
                _outerSelectFrame.raycastTarget = false;
            }

            if (_innerSelectFrame == null)
            {
                Transform innerTransform = selectedBackground.transform.Find("InnerFrame");
                if (innerTransform == null)
                {
                    var innerGo = new GameObject("InnerFrame", typeof(RectTransform), typeof(FigmaImage));
                    innerTransform = innerGo.transform;
                    innerTransform.SetParent(selectedBackground.transform, false);
                }

                if (innerTransform is RectTransform innerRect)
                {
                    innerRect.anchorMin = Vector2.zero;
                    innerRect.anchorMax = Vector2.one;
                    innerRect.offsetMin = new Vector2(InnerInsetPx, InnerInsetPx);
                    innerRect.offsetMax = new Vector2(-InnerInsetPx, -InnerInsetPx);
                    innerRect.localScale = Vector3.one;
                }

                _innerSelectFrame = innerTransform.GetComponent<FigmaImage>();
                if (_innerSelectFrame != null)
                {
                    if (_outerSelectFrame != null)
                    {
                        _innerSelectFrame.Shape = _outerSelectFrame.Shape;
                        _innerSelectFrame.StrokePosition = _outerSelectFrame.StrokePosition;
                        Vector4 cr = _outerSelectFrame.CornerRadius;
                        _innerSelectFrame.CornerRadius = new Vector4(
                            Mathf.Max(0f, cr.x - InnerInsetPx),
                            Mathf.Max(0f, cr.y - InnerInsetPx),
                            Mathf.Max(0f, cr.z - InnerInsetPx),
                            Mathf.Max(0f, cr.w - InnerInsetPx));
                    }
                    _innerSelectFrame.FillColor = Color.clear;
                    _innerSelectFrame.StrokeColor = InnerBrightColor;
                    _innerSelectFrame.StrokeWidth = InnerStrokeWidth;
                    _innerSelectFrame.raycastTarget = false;
                }
            }

            if (button != null && button.transform.parent == selectedBackground.transform.parent)
            {
                int buttonIdx = button.transform.GetSiblingIndex();
                int selectIdx = selectedBackground.transform.GetSiblingIndex();
                int targetIdx = selectIdx < buttonIdx ? buttonIdx - 1 : buttonIdx;
                if (selectIdx != targetIdx)
                {
                    selectedBackground.transform.SetSiblingIndex(targetIdx);
                }
            }
        }

        private void ApplySelectionPulse(float t)
        {
            if (_outerSelectFrame != null)
            {
                _outerSelectFrame.StrokeColor = Color.Lerp(OuterDarkColor, OuterAccentColor, t);
                _outerSelectFrame.StrokeWidth = Mathf.Lerp(OuterStrokeMinWidth, OuterStrokeMaxWidth, t);
            }

            if (_innerSelectFrame != null)
            {
                _innerSelectFrame.StrokeColor = new Color(
                    InnerBrightColor.r,
                    InnerBrightColor.g,
                    InnerBrightColor.b,
                    Mathf.Lerp(0.96f, 0.78f, t));
            }
        }

        private void SetEmpty()
        {
            ApplyRarityVisual(null);
            if (rootObject != null) rootObject.SetActive(false);
            SetSelected(false);
        }

        private void OnSlotClicked()
        {
            _onClickCallback?.Invoke(_currentItemId);
        }
    }
}
