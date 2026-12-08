using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Scavenger.Network.DTOs;
using Scavenger.RedDot;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    public class UI_QuestBoardPostit : MonoBehaviour
    {
        [Serializable]
        public struct PostitPalette
        {
            public Color postitFill;
            public Color stripeFill;
            public Color magnetFill;
            public Color magnetStroke;

            public PostitPalette(string p, string s, string mf, string ms)
            {
                ColorUtility.TryParseHtmlString("#" + p, out postitFill);
                ColorUtility.TryParseHtmlString("#" + s, out stripeFill);
                ColorUtility.TryParseHtmlString("#" + mf, out magnetFill);
                ColorUtility.TryParseHtmlString("#" + ms, out magnetStroke);
            }
        }

        private static readonly PostitPalette[] Palettes = new PostitPalette[]
        {
            new PostitPalette("FFFDE7", "F6C90E", "F6C90E", "D4A017"),
            new PostitPalette("FFF5F5", "FEB2B2", "FEB2B2", "E05252"),
            new PostitPalette("FAF5FF", "B794F4", "B794F4", "805AD5"),
            new PostitPalette("F0FFF4", "9AE6B4", "68D391", "38A169"),
            new PostitPalette("EBF8FF", "63B3ED", "63B3ED", "3182CE")
        };
        [Header("UI Texts")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI descText;
        [SerializeField] private TextMeshProUGUI progressText;
        [SerializeField] private Image progressFill;

        [Header("Rewards")]
        [SerializeField] private List<ItemSlotWrapper> rewardSlots;

        [Header("Figma Images for Styling")]
        [SerializeField] private FigmaImage bgFigmaImage;
        [SerializeField] private FigmaImage stripeFigmaImage;
        [SerializeField] private FigmaImage magnetFigmaImage;

        [Header("UI Elements")]
        [SerializeField] private GameObject goObject; 
        [SerializeField] private Button goButton;  

        [SerializeField] private GameObject claimObject; 
        [SerializeField] private Button claimButton;       
        
        [SerializeField] private GameObject stampReceived;
        [SerializeField] private RedDotBadge redDotBadge;

        private UserQuestDto _currentQuest;
        private QuestData _masterData;
        private Action<int> _onClaimRequested;
        private bool _canClaim = true;

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += RefreshLocalizedTexts;
            RefreshLocalizedTexts();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshLocalizedTexts;
        }

        public void RefreshLocalizedTexts()
        {
            if (_masterData == null) return;

            if (titleText != null)
            {
                LocalizedText.ApplyFont(titleText);
                titleText.text = _masterData.GetLocalizedName();
            }

            if (descText != null)
            {
                LocalizedText.ApplyFont(descText);
                descText.text = _masterData.GetLocalizedDesc();
            }
        }

        public void Setup(UserQuestDto quest, Action<int> onClaimRequested)
        {
            _currentQuest = quest;
            _onClaimRequested = onClaimRequested;

            _masterData = DataManager.Instance.GetData<QuestData>("Quest", _currentQuest.questId);
            if (_masterData == null) return;

            RefreshLocalizedTexts();
            
            if (progressText != null)
            {
                progressText.text = $"{_currentQuest.progressValue}/{_masterData.TargetCount}";
            }
            if (progressFill != null && _masterData.TargetCount > 0)
            {
                progressFill.fillAmount = (float)_currentQuest.progressValue / _masterData.TargetCount;
            }

            // 보상 슬롯 세팅 (에디터에서 연결한 ItemSlotWrapper 개수만큼 처리)
            if (rewardSlots != null)
            {
                for (int i = 0; i < rewardSlots.Count; i++)
                {
                    if (_masterData.Rewards != null && i < _masterData.Rewards.Length)
                    {
                        rewardSlots[i].gameObject.SetActive(true);
                        var rewardInfo = _masterData.Rewards[i];
                        rewardSlots[i].SetRewardData(LoadRewardIcon(rewardInfo), rewardInfo.Count,
                            rewardInfo.Type == "ITEM" ? rewardInfo.Id : 0);
                    }
                    else
                    {
                        rewardSlots[i].gameObject.SetActive(false);
                    }
                }
            }

            ApplyRandomStyle();
            UpdateState();
            BindRedDot();
        }

        private void BindRedDot()
        {
            if (_currentQuest == null || _masterData == null) return;

            if (redDotBadge == null)
            {
                redDotBadge = GetComponentInChildren<RedDotBadge>(true);
            }
            if (redDotBadge != null)
            {
                redDotBadge.Bind(RedDotCategory.Quest, QuestRedDotGroup.FromCycleType(_masterData.CycleType), _currentQuest.questId);
            }
        }

        private Sprite LoadRewardIcon(QuestReward reward)
        {
            if (reward.Type == "USER_ITEM")
            {
                var currency = DataManager.Instance.GetData<UserCurrencyData>("UserCurrency", reward.Id);
                return SpriteManager.Instance.LoadSprite(currency?.ui_resources);
            }

            if (reward.Type == "ITEM")
            {
                var item = DataManager.Instance.GetData<ItemData>("Item", reward.Id);
                return SpriteManager.Instance.LoadSprite(item?.uiResource);
            }

            return null;
        }

        private void ApplyRandomStyle()
        {
            var palette = Palettes[UnityEngine.Random.Range(0, Palettes.Length)];
            
            if (bgFigmaImage != null)
                bgFigmaImage.FillColor = palette.postitFill;
                
            if (stripeFigmaImage != null)
                stripeFigmaImage.FillColor = palette.stripeFill;
                
            if (magnetFigmaImage != null)
            {
                magnetFigmaImage.FillColor = palette.magnetFill;
                magnetFigmaImage.StrokeColor = palette.magnetStroke;
            }

            float randomZ = UnityEngine.Random.Range(-3f, 3f);
            transform.localRotation = Quaternion.Euler(0, 0, randomZ);
        }

        private void UpdateState()
        {
            if (goObject != null) goObject.SetActive(false); 
            if (claimObject != null) claimObject.SetActive(false);
            if (stampReceived != null) stampReceived.SetActive(false);

            if (_currentQuest.isRewarded)
            {
                // 보상 수령 완료
                if (stampReceived != null) stampReceived.SetActive(true);
            }
            else if (_currentQuest.isCompleted)
            {
                // 목표 달성, 보상 미수령
                if (claimObject != null) claimObject.SetActive(true);
                if (claimButton != null)
                {
                    claimButton.onClick.RemoveAllListeners();
                    claimButton.onClick.AddListener(OnClickClaim);
                }
            }
            else
            {
                // 목표 미달성 (바로가기 정보가 있을 때만 버튼 표시)
                bool hasShortcut = _masterData != null
                    && !string.IsNullOrWhiteSpace(_masterData.Shortcut)
                    && _masterData.Shortcut != "_";
                if (hasShortcut && goObject != null)
                {
                    goObject.SetActive(true);
                    if (goButton != null)
                    {
                        goButton.onClick.RemoveAllListeners();
                        goButton.onClick.AddListener(OnClickGo);
                    }
                }
            }

            SetClaimInteractable(_canClaim);
        }

        public void SetClaimInteractable(bool canClaim)
        {
            _canClaim = canClaim;
            if (claimButton != null)
                claimButton.interactable = canClaim && _currentQuest != null && _currentQuest.isCompleted && !_currentQuest.isRewarded;
        }

        private void OnClickGo()
        {
            if (_masterData == null || OutGameUIManager.Instance == null) return;

            OutGameUIManager.Instance.GoToQuestShortcut(_masterData.Shortcut, _masterData.ShortcutValue);
        }

        private void OnClickClaim()
        {
            if (!_canClaim || _currentQuest == null || !_currentQuest.isCompleted || _currentQuest.isRewarded) return;
            _onClaimRequested?.Invoke(_currentQuest.questId);
        }
    }
}
