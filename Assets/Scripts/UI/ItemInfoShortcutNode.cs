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

            bool isStage = _shortcut == "STAGE_SELECT";
            RefreshTexts();
            if (routeIconImage != null) routeIconImage.enabled = isStage;
            if (shortcutButton != null) shortcutButton.interactable = !string.IsNullOrEmpty(_shortcut);
        }

        public void SetupStageAppearance(int stageId)
        {
            _appearanceStageId = stageId;
            _shortcut = stageId > 0 ? "STAGE_SELECT" : string.Empty;
            _shortcutValue = stageId > 0 ? stageId.ToString() : string.Empty;

            RefreshTexts();
            if (routeIconImage != null) routeIconImage.enabled = stageId > 0;
            if (shortcutButton != null) shortcutButton.interactable = stageId > 0;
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

            bool isStage = _shortcut == "STAGE_SELECT";
            if (routeNameText != null)
            {
                LocalizedText.ApplyFont(routeNameText);
                routeNameText.text = isStage
                    ? (string.IsNullOrEmpty(_shortcutValue)
                        ? LocalizationManager.Get("UI_ITEMINFO_ROUTE_STAGE_GENERAL")
                        : LocalizationManager.Get("UI_ITEMINFO_ROUTE_STAGE_FORMAT", _shortcutValue))
                    : LocalizationManager.Get("UI_ITEMINFO_ROUTE_DEFAULT");
            }
            if (routeDescriptionText != null)
            {
                LocalizedText.ApplyFont(routeDescriptionText);
                routeDescriptionText.text = isStage
                    ? LocalizationManager.Get("UI_ITEMINFO_ROUTE_DESC_STAGE")
                    : string.Empty;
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
