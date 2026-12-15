using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class SelectStagePanel : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private Transform cardContainer;
        [SerializeField] private SelectStageCard cardPrefab;
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private TextMeshProUGUI stageCountText;

        private const string LockedStageToastKey = "UI_TOAST_STAGE_LOCKED";
        private const string DefaultLockedStageToastMessage = "아직 개방되지 않은 구역입니다.";

        private readonly List<SelectStageCard> _spawnedCards = new List<SelectStageCard>();
        private StageType _currentStageType = StageType.Normal;
        private Scavenger.Story.StoryProgressManager _boundStoryProgress;
        private UserDataManager _boundUserData;

        public void SetStageTypeForNextOpen(StageType stageType)
        {
            _currentStageType = stageType == StageType.None ? StageType.Normal : stageType;
        }

        private void OnEnable()
        {
            if (OutGameUIManager.Instance != null && OutGameUIManager.Instance.SelectedStageType != StageType.None)
            {
                _currentStageType = OutGameUIManager.Instance.SelectedStageType;
            }

            LocalizationManager.OnLanguageChanged += RefreshUI;

            _boundStoryProgress = Scavenger.Story.StoryProgressManager.Instance;
            if (_boundStoryProgress != null)
            {
                _boundStoryProgress.OnStoryStatesUpdated -= RefreshUI;
                _boundStoryProgress.OnStoryStatesUpdated += RefreshUI;
                if (!_boundStoryProgress.HasLoaded)
                {
                    _boundStoryProgress.FetchStoryList(showLoading: false, showErrorToast: false);
                }
            }

            _boundUserData = UserDataManager.Instance;
            if (_boundUserData != null)
            {
                _boundUserData.OnProfileUpdated -= RefreshUI;
                _boundUserData.OnProfileUpdated += RefreshUI;
                _boundUserData.OnItemDataUpdated -= RefreshUI;
                _boundUserData.OnItemDataUpdated += RefreshUI;
            }

            RefreshUI();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshUI;

            if (_boundStoryProgress != null)
            {
                _boundStoryProgress.OnStoryStatesUpdated -= RefreshUI;
                _boundStoryProgress = null;
            }

            if (_boundUserData != null)
            {
                _boundUserData.OnProfileUpdated -= RefreshUI;
                _boundUserData.OnItemDataUpdated -= RefreshUI;
                _boundUserData = null;
            }
        }

        public void RefreshUI()
        {
            List<StageData> stages = new List<StageData>();
            if (DataManager.Instance != null)
            {
                var allStages = DataManager.Instance.GetAllData<StageData>("Stage");
                if (allStages != null && allStages.Count > 0)
                {
                    stages = allStages
                        .Where(s => s != null && s.stageType == _currentStageType)
                        .OrderBy(s => s.id)
                        .ToList();

                    if (stages.Count == 0)
                    {
                        stages = allStages
                            .Where(s => s != null)
                            .OrderBy(s => s.id)
                            .ToList();
                    }
                }
            }

            if (stageCountText != null)
            {
                LocalizedText.ApplyFont(stageCountText);
                stageCountText.text = LocalizationManager.Get("UI_SELECTSTAGE_RECORDED_COUNT", $"{stages.Count:D2}");
            }

            EnsureCardPool(stages.Count);

            for (int i = 0; i < _spawnedCards.Count; i++)
            {
                SelectStageCard card = _spawnedCards[i];
                if (card == null) continue;

                if (i < stages.Count)
                {
                    int displayIndex = i + 1;
                    bool isLocked = IsStageLocked(stages[i]);
                    card.Setup(stages[i], displayIndex, isLocked, OnStageCardSelected, OnLockedStageCardSelected);
                }
                else
                {
                    card.gameObject.SetActive(false);
                }
            }

            if (cardContainer is RectTransform contentRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
            }

            if (scrollRect != null)
            {
                scrollRect.horizontalNormalizedPosition = 0f;
            }
        }

        private void EnsureCardPool(int requiredCount)
        {
            if (cardContainer == null) return;

            // Collect existing children on first run (e.g. preview cards in prefab)
            if (_spawnedCards.Count == 0)
            {
                foreach (Transform child in cardContainer)
                {
                    var existingCard = child.GetComponent<SelectStageCard>();
                    if (existingCard != null)
                    {
                        _spawnedCards.Add(existingCard);
                    }
                }
            }

            if (cardPrefab == null)
            {
                cardPrefab = Resources.Load<SelectStageCard>("UIPrefabs/Node/SelectStageCard");
            }

            while (_spawnedCards.Count < requiredCount && cardPrefab != null)
            {
                SelectStageCard newCard = Instantiate(cardPrefab, cardContainer, false);
                _spawnedCards.Add(newCard);
            }
        }

        private static bool IsStageLocked(StageData stageData)
        {
            return stageData == null || !UnlockConditionEvaluator.IsSatisfied(stageData.UnlockCondition);
        }

        private void OnStageCardSelected(StageData stageData)
        {
            if (stageData == null) return;

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.OpenStageInfo(stageData.id);
            }
        }

        private void OnLockedStageCardSelected(StageData stageData)
        {
            string message = stageData != null
                ? UnlockConditionEvaluator.GetLockedMessage(stageData.UnlockCondition)
                : (LocalizationManager.HasKey(LockedStageToastKey)
                    ? LocalizationManager.Get(LockedStageToastKey)
                    : DefaultLockedStageToastMessage);

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ShowToast(message);
            }
            else
            {
                Scavenger.Network.NetworkRequestManager.Instance?.ShowToast(message);
            }
        }
    }
}
