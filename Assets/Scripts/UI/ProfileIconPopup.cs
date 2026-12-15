using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class ProfileIconPopup : MonoBehaviour
    {
        public struct ProfileIconOption
        {
            public int iconId;
            public Sprite sprite;
            public string displayName;
            public string categoryLabel;
            public string categoryKey;
        }

        [Header("미리보기")]
        [SerializeField] private Image previewIconImage;
        [SerializeField] private TextMeshProUGUI previewNameText;
        [SerializeField] private TextMeshProUGUI previewStatusText;

        [Header("목록")]
        [SerializeField] private Transform gridContentParent;
        [SerializeField] private ProfileIconNode nodePrefab;

        [Header("버튼")]
        [SerializeField] private Button confirmButton;
        [SerializeField] private CanvasGroup confirmButtonCanvasGroup;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;

        private readonly List<ProfileIconOption> _options = new List<ProfileIconOption>();
        private readonly List<ProfileIconNode> _spawnedNodes = new List<ProfileIconNode>();

        private int _currentEquippedIconId;
        private int _selectedIconId;
        private bool _isSubmitting;
        private Action<int> _onConfirm;

        private void Awake()
        {
            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveListener(OnClickConfirm);
                confirmButton.onClick.AddListener(OnClickConfirm);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(Close);
                cancelButton.onClick.AddListener(Close);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
                closeButton.onClick.AddListener(Close);
            }
        }

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += RefreshPreview;
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshPreview;
            _isSubmitting = false;
        }

        public void Open(int currentIconId, Action<int> onConfirm)
        {
            _currentEquippedIconId = currentIconId;
            _selectedIconId = currentIconId;
            _onConfirm = onConfirm;
            SetSubmitting(false);

            BuildOptions();
            PopulateGrid();
            RefreshPreview();
            UpdateConfirmState();
        }

        public void SetSubmitting(bool submitting)
        {
            _isSubmitting = submitting;
            if (cancelButton != null) cancelButton.interactable = !submitting;
            if (closeButton != null) closeButton.interactable = !submitting;
            UpdateConfirmState();
        }

        public void Close()
        {
            if (_isSubmitting) return;

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ClosePopup(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private void BuildOptions()
        {
            _options.Clear();
            if (DataManager.Instance == null) return;

            List<UserCurrencyData> allItems = DataManager.Instance.GetAllData<UserCurrencyData>("UserCurrency");
            if (allItems != null)
            {
                var udm = UserDataManager.Instance;
                bool hasItemData = udm != null && (
                    udm.HasLoadedItemData ||
                    (udm.OwnedUserCurrencys != null && udm.OwnedUserCurrencys.Count > 0));

                allItems.Sort((a, b) =>
                {
                    int idA = a != null ? a.id : 0;
                    int idB = b != null ? b.id : 0;
                    return idA.CompareTo(idB);
                });

                for (int i = 0; i < allItems.Count; i++)
                {
                    UserCurrencyData item = allItems[i];
                    if (item == null || item.id <= 0 || item.itemType != UserItemType.ProfilePic) continue;
                    if (hasItemData && !ProfileIconHelper.IsProfileIconOwned(item)) continue;

                    Sprite sprite = !string.IsNullOrEmpty(item.ui_resources) && SpriteManager.Instance != null
                        ? SpriteManager.Instance.LoadSprite(item.ui_resources)
                        : null;

                    string categoryKey = item.linkedCharId > 0 ? "UI_PROFILE_ICON_CAT_CHAR" : "UI_PROFILE_ICON_CAT_SPECIAL";
                    _options.Add(new ProfileIconOption
                    {
                        iconId = item.id,
                        sprite = sprite,
                        displayName = item.GetLocalizedName(),
                        categoryLabel = LocalizationManager.Get(categoryKey),
                        categoryKey = categoryKey
                    });
                }
            }

            bool foundSelected = false;
            for (int i = 0; i < _options.Count; i++)
            {
                if (_options[i].iconId == _selectedIconId)
                {
                    foundSelected = true;
                    break;
                }
            }

            if (!foundSelected && _options.Count > 0)
            {
                _selectedIconId = _options[0].iconId;
            }
        }

        private void PopulateGrid()
        {
            if (gridContentParent == null) return;

            for (int i = gridContentParent.childCount - 1; i >= 0; i--)
            {
                Destroy(gridContentParent.GetChild(i).gameObject);
            }
            _spawnedNodes.Clear();

            if (nodePrefab == null) return;

            for (int i = 0; i < _options.Count; i++)
            {
                ProfileIconOption opt = _options[i];
                ProfileIconNode node = Instantiate(nodePrefab, gridContentParent);
                node.gameObject.SetActive(true);
                node.Initialize(opt.iconId, opt.sprite, opt.iconId == _currentEquippedIconId, opt.iconId == _selectedIconId, OnSelectIcon);
                _spawnedNodes.Add(node);
            }
        }

        private void OnSelectIcon(int iconId)
        {
            if (_isSubmitting || _selectedIconId == iconId) return;

            _selectedIconId = iconId;
            for (int i = 0; i < _spawnedNodes.Count; i++)
            {
                if (_spawnedNodes[i] != null)
                {
                    _spawnedNodes[i].SetSelected(_spawnedNodes[i].IconId == _selectedIconId);
                }
            }

            RefreshPreview();
            UpdateConfirmState();
        }

        private void RefreshPreview()
        {
            ProfileIconOption selected = default;
            bool found = false;
            for (int i = 0; i < _options.Count; i++)
            {
                if (_options[i].iconId == _selectedIconId)
                {
                    selected = _options[i];
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                if (previewIconImage != null)
                {
                    previewIconImage.sprite = null;
                    previewIconImage.enabled = false;
                }
                if (previewNameText != null) previewNameText.text = string.Empty;
                if (previewStatusText != null) previewStatusText.text = string.Empty;
                return;
            }

            string displayName = selected.displayName;
            if (DataManager.Instance != null)
            {
                UserCurrencyData iconData = DataManager.Instance.GetData<UserCurrencyData>("UserCurrency", selected.iconId);
                if (iconData != null)
                {
                    displayName = iconData.GetLocalizedName();
                }
            }

            if (previewIconImage != null)
            {
                previewIconImage.sprite = selected.sprite;
                previewIconImage.enabled = selected.sprite != null;
            }

            if (previewNameText != null)
            {
                LocalizedText.ApplyFont(previewNameText);
                previewNameText.text = displayName;
            }

            if (previewStatusText != null)
            {
                LocalizedText.ApplyFont(previewStatusText);
                previewStatusText.text = (_selectedIconId == _currentEquippedIconId)
                    ? LocalizationManager.Get("UI_PROFILE_ICON_IN_USE")
                    : (!string.IsNullOrEmpty(selected.categoryKey) ? LocalizationManager.Get(selected.categoryKey) : selected.categoryLabel);
            }
        }

        private void UpdateConfirmState()
        {
            bool canConfirm = !_isSubmitting && _selectedIconId > 0 && _selectedIconId != _currentEquippedIconId;
            if (confirmButton != null) confirmButton.interactable = canConfirm;
            if (confirmButtonCanvasGroup != null) confirmButtonCanvasGroup.alpha = canConfirm ? 1f : 0.45f;
        }

        private void OnClickConfirm()
        {
            if (_isSubmitting || _selectedIconId <= 0 || _selectedIconId == _currentEquippedIconId) return;
            _onConfirm?.Invoke(_selectedIconId);
        }
    }
}
