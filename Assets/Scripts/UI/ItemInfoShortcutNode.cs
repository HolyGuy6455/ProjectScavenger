using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class ItemInfoShortcutNode : MonoBehaviour
    {
        [Header("획득 경로")]
        [SerializeField] private Image routeIconImage;
        [SerializeField] private TextMeshProUGUI routeNameText;
        [SerializeField] private TextMeshProUGUI routeDescriptionText;
        [SerializeField] private Button shortcutButton;
        [SerializeField] private RectTransform routeInfoRect;
        [SerializeField] private Sprite stageIconSprite;
        [SerializeField] private Sprite shopIconSprite;

        private const float RouteInfoLeftWithIcon = 56f;
        private const float RouteInfoLeftWithoutIcon = 18f;
        private static readonly Color ShopIconTint = new Color(1f, 1f, 1f, 0.78f);

        private string _shortcut;
        private string _shortcutValue;
        private int _appearanceStageId;

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += RefreshTexts;
            RefreshTexts();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshTexts;
        }

        public void Setup(string shortcut, string shortcutValue)
        {
            _appearanceStageId = 0;
            _shortcut = shortcut?.Trim() ?? string.Empty;
            _shortcutValue = shortcutValue?.Trim() ?? string.Empty;

            RefreshTexts();
            ApplyRouteIcon();
            if (shortcutButton != null) shortcutButton.interactable = !string.IsNullOrEmpty(_shortcut);
        }

        public void SetupStageAppearance(int stageId)
        {
            _appearanceStageId = stageId;
            _shortcut = stageId > 0 ? "STAGE_SELECT" : string.Empty;
            _shortcutValue = stageId > 0 ? stageId.ToString() : string.Empty;

            RefreshTexts();
            ApplyRouteIcon();
            if (shortcutButton != null) shortcutButton.interactable = stageId > 0;
        }

        private void ApplyRouteIcon()
        {
            string effectiveShortcut = _appearanceStageId > 0 ? "STAGE_SELECT" : _shortcut;
            Sprite sprite = null;
            Color tint = Color.white;

            switch (effectiveShortcut)
            {
                case "STAGE_SELECT":
                    sprite = stageIconSprite;
                    break;

                case "SHOP":
                    sprite = shopIconSprite;
                    tint = ShopIconTint;
                    break;
            }

            bool hasIcon = sprite != null;

            if (routeIconImage != null)
            {
                routeIconImage.enabled = hasIcon;
                if (hasIcon)
                {
                    routeIconImage.sprite = sprite;
                    routeIconImage.color = tint;
                }
            }

            if (routeInfoRect != null)
            {
                Vector2 offsetMin = routeInfoRect.offsetMin;
                offsetMin.x = hasIcon ? RouteInfoLeftWithIcon : RouteInfoLeftWithoutIcon;
                routeInfoRect.offsetMin = offsetMin;
            }
        }

        public void RefreshTexts()
        {
            if (string.IsNullOrEmpty(_shortcut)) return;

            if (_appearanceStageId > 0)
            {
                StageData stageData = DataManager.Instance != null
                    ? DataManager.Instance.GetData<StageData>("Stage", _appearanceStageId)
                    : null;
                string stageName = stageData != null ? stageData.GetLocalizedName() : string.Empty;
                bool isUnlocked = stageData == null || UnlockConditionEvaluator.IsSatisfied(stageData.UnlockCondition);

                if (routeNameText != null)
                {
                    LocalizedText.ApplyFont(routeNameText);
                    routeNameText.text = string.IsNullOrEmpty(stageName)
                        ? LocalizationManager.Get("UI_ITEMINFO_ROUTE_STAGE_FORMAT", _appearanceStageId)
                        : LocalizationManager.Get("UI_ENEMYINFO_ROUTE_STAGE_FORMAT", _appearanceStageId, stageName);
                }

                if (routeDescriptionText != null)
                {
                    LocalizedText.ApplyFont(routeDescriptionText);
                    routeDescriptionText.text = isUnlocked
                        ? LocalizationManager.Get("UI_ENEMYINFO_ROUTE_DESC_STAGE")
                        : LocalizationManager.Get("UI_ENEMYINFO_ROUTE_LOCKED");
                }
                return;
            }

            string routeName;
            string routeDesc;
            switch (_shortcut)
            {
                case "STAGE_SELECT":
                    routeName = string.IsNullOrEmpty(_shortcutValue)
                        ? LocalizationManager.Get("UI_ITEMINFO_ROUTE_STAGE_GENERAL")
                        : LocalizationManager.Get("UI_ITEMINFO_ROUTE_STAGE_FORMAT", _shortcutValue);
                    routeDesc = LocalizationManager.Get("UI_ITEMINFO_ROUTE_DESC_STAGE");
                    break;

                case "SHOP":
                    routeName = LocalizationManager.Get("UI_ITEMINFO_ROUTE_SHOP");
                    routeDesc = LocalizationManager.Get("UI_ITEMINFO_ROUTE_DESC_SHOP");
                    break;

                default:
                    routeName = LocalizationManager.Get("UI_ITEMINFO_ROUTE_DEFAULT");
                    routeDesc = string.Empty;
                    break;
            }

            if (routeNameText != null)
            {
                LocalizedText.ApplyFont(routeNameText);
                routeNameText.text = routeName;
            }
            if (routeDescriptionText != null)
            {
                LocalizedText.ApplyFont(routeDescriptionText);
                routeDescriptionText.text = routeDesc;
            }
        }

        public void OnClickShortcut()
        {
            OutGameUIManager manager = OutGameUIManager.Instance;
            if (manager == null || string.IsNullOrEmpty(_shortcut)) return;

            ItemInfoPopup popup = GetComponentInParent<ItemInfoPopup>();
            manager.GoToQuestShortcut(_shortcut, _shortcutValue);
        }
    }
}
