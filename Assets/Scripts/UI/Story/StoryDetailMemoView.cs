using System;
using System.Collections.Generic;
using Scavenger.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// StorySelectPanel 우측 상세 메모지(DetailMemoCard) 표시와 다중 첫 열람 보상, 해금 조건, 주요 CTA 상태를 담당합니다.
    /// </summary>
    public class StoryDetailMemoView : MonoBehaviour
    {
        private static readonly Color ReadColor = new Color(0.424f, 0.518f, 0.337f, 1f);
        private static readonly Color ReadBadgeTextColor = new Color(0.300f, 0.440f, 0.220f, 1f);
        private static readonly Color UnreadColor = new Color(0.760f, 0.490f, 0.140f, 1f);
        private static readonly Color UnlockableColor = new Color(0.831f, 0.541f, 0.204f, 1f);
        private static readonly Color UnlockableBadgeTextColor = new Color(0.700f, 0.400f, 0.100f, 1f);
        private static readonly Color LockedBgColor = new Color(0.580f, 0.520f, 0.460f, 0.16f);
        private static readonly Color LockedTextColor = new Color(0.450f, 0.390f, 0.340f, 1f);
        private static readonly Color LockedBtnColor = new Color(0.680f, 0.640f, 0.590f, 1f);

        private static readonly Color PrereqMetBgColor = new Color(0.424f, 0.518f, 0.337f, 0.12f);
        private static readonly Color PrereqMetTextColor = new Color(0.280f, 0.420f, 0.240f, 1f);
        private static readonly Color PrereqUnmetBgColor = new Color(0.950f, 0.870f, 0.870f, 0.90f);
        private static readonly Color PrereqUnmetTextColor = new Color(0.620f, 0.240f, 0.240f, 1f);

        private static readonly Color RewardUnclaimedBgColor = new Color(0.957f, 0.929f, 0.878f, 1f);
        private static readonly Color RewardUnclaimedTextColor = new Color(0.290f, 0.230f, 0.180f, 1f);
        private static readonly Color RewardClaimedBgColor = new Color(0.910f, 0.930f, 0.890f, 0.85f);
        private static readonly Color RewardClaimedTextColor = new Color(0.420f, 0.500f, 0.360f, 1f);

        [Header("Root")]
        [SerializeField] private RectTransform detailMemoCard;

        [Header("Header")]
        [SerializeField] private TextMeshProUGUI episodeBadgeText;
        [SerializeField] private Image statusBadgeBg;
        [SerializeField] private TextMeshProUGUI statusBadgeText;
        [SerializeField] private TextMeshProUGUI detailTitleText;
        [SerializeField] private TextMeshProUGUI detailSubtitleText;

        [Header("Body Sections")]
        [SerializeField] private GameObject lockedNoticeBox;
        [SerializeField] private GameObject summaryBox;
        [SerializeField] private TextMeshProUGUI summaryText;
        [SerializeField] private TextMeshProUGUI excerptText;

        [Header("Unlock Conditions")]
        [SerializeField] private GameObject unlockConditionSection;
        [SerializeField] private GameObject prerequisiteList;
        [SerializeField] private GameObject prereqStoryRow;
        [SerializeField] private Image prereqStoryBg;
        [SerializeField] private Image prereqStoryIcon;
        [SerializeField] private TextMeshProUGUI prereqStoryLabel;
        [SerializeField] private GameObject prereqStageRow;
        [SerializeField] private Image prereqStageBg;
        [SerializeField] private Image prereqStageIcon;
        [SerializeField] private TextMeshProUGUI prereqStageLabel;
        [SerializeField] private RectTransform itemCostContainer;
        [SerializeField] private GameObject itemSlotPrefab;

        [Header("First-Read Rewards")]
        [SerializeField] private GameObject rewardSection;
        [SerializeField] private RectTransform rewardRow;
        [SerializeField] private GameObject rewardPillTemplate;

        [Header("Primary Action")]
        [SerializeField] private Button primaryActionButton;
        [SerializeField] private Image primaryActionBg;
        [SerializeField] private Image primaryActionIcon;
        [SerializeField] private TextMeshProUGUI primaryActionText;

        [Header("State Sprites")]
        [SerializeField] private Sprite checkSprite;
        [SerializeField] private Sprite lockSprite;
        [SerializeField] private Sprite unlockSprite;
        [SerializeField] private Sprite readSprite;

        private readonly List<GameObject> _rewardPillPool = new List<GameObject>();
        private Action _onPrimaryAction;
        private StoryEpisodeState _currentState;

        public void Bind(StoryData story, StoryEpisodeState state, bool isRewarded, Action onPrimaryAction)
        {
            _currentState = state;
            _onPrimaryAction = onPrimaryAction;

            if (detailMemoCard != null)
                detailMemoCard.gameObject.SetActive(story != null);

            if (story == null) return;

            if (episodeBadgeText != null)
            {
                LocalizedText.ApplyFont(episodeBadgeText);
                episodeBadgeText.text = $"EPISODE {story.episodeIndex:D2}";
            }

            if (detailTitleText != null)
            {
                LocalizedText.ApplyFont(detailTitleText);
                detailTitleText.text = story.GetLocalizedTitle();
            }

            if (detailSubtitleText != null)
            {
                LocalizedText.ApplyFont(detailSubtitleText);
                string subtitle = story.GetLocalizedSubtitle();
                detailSubtitleText.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
                detailSubtitleText.text = subtitle;
            }

            UpdateStatusBadge(state);

            bool isComingSoon = state == StoryEpisodeState.ComingSoon;
            bool isLockedOrUnlockable = state == StoryEpisodeState.Locked || state == StoryEpisodeState.Unlockable;
            bool hideBody = isLockedOrUnlockable || isComingSoon;

            if (lockedNoticeBox != null)
            {
                lockedNoticeBox.SetActive(hideBody);
                if (hideBody)
                {
                    LocalizedText noticeLoc = lockedNoticeBox.GetComponentInChildren<LocalizedText>(true);
                    if (noticeLoc != null)
                    {
                        noticeLoc.SetKey(isComingSoon ? "UI_STORY_COMING_SOON_NOTICE" : "UI_STORY_LOCKED_NOTICE");
                    }
                    else
                    {
                        TextMeshProUGUI noticeTmp = lockedNoticeBox.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (noticeTmp != null)
                        {
                            LocalizedText.ApplyFont(noticeTmp);
                            noticeTmp.text = isComingSoon
                                ? StoryUIHelper.GetLocalized("UI_STORY_COMING_SOON_NOTICE", "업데이트 예정인 스토리입니다.\n추후 업데이트를 통해 공개될 예정입니다.")
                                : StoryUIHelper.GetLocalized("UI_STORY_LOCKED_NOTICE", "잠겨 있는 스토리입니다.\n해금 조건을 충족하면 열람할 수 있습니다.");
                        }
                    }
                }
            }

            if (summaryBox != null)
                summaryBox.SetActive(!hideBody);

            if (!hideBody)
            {
                if (summaryText != null)
                {
                    LocalizedText.ApplyFont(summaryText);
                    summaryText.text = story.GetLocalizedSummary();
                }

                if (excerptText != null)
                {
                    LocalizedText.ApplyFont(excerptText);
                    string excerpt = story.GetLocalizedExcerpt();
                    excerptText.gameObject.SetActive(!string.IsNullOrEmpty(excerpt));
                    excerptText.text = excerpt;
                }
            }

            RefreshUnlockConditions(story, isLockedOrUnlockable);
            if (isComingSoon)
            {
                if (rewardSection != null)
                    rewardSection.SetActive(false);
            }
            else
            {
                RefreshRewardSection(story, isRewarded);
            }
            RefreshPrimaryCta(state);

            if (detailMemoCard != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(detailMemoCard);
            }
        }

        public void SetPrimaryActionInteractable(bool interactable)
        {
            if (primaryActionButton != null)
                primaryActionButton.interactable = interactable && _currentState != StoryEpisodeState.Locked && _currentState != StoryEpisodeState.ComingSoon;
        }

        private void UpdateStatusBadge(StoryEpisodeState state)
        {
            string label;
            Color accent;
            Color bgColor;
            Color textColor;

            switch (state)
            {
                case StoryEpisodeState.Read:
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_READ", "열람 완료");
                    accent = ReadColor;
                    bgColor = new Color(accent.r, accent.g, accent.b, 0.16f);
                    textColor = ReadBadgeTextColor;
                    break;
                case StoryEpisodeState.Unread:
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_UNREAD", "열람 가능");
                    accent = UnreadColor;
                    bgColor = new Color(accent.r, accent.g, accent.b, 0.16f);
                    textColor = accent;
                    break;
                case StoryEpisodeState.Unlockable:
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_UNLOCKABLE", "해금 가능");
                    accent = UnlockableColor;
                    bgColor = new Color(accent.r, accent.g, accent.b, 0.20f);
                    textColor = UnlockableBadgeTextColor;
                    break;
                case StoryEpisodeState.ComingSoon:
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_COMING_SOON", "업데이트 예정");
                    bgColor = LockedBgColor;
                    textColor = LockedTextColor;
                    break;
                default:
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_LOCKED", "잠김");
                    bgColor = LockedBgColor;
                    textColor = LockedTextColor;
                    break;
            }

            if (statusBadgeBg != null) statusBadgeBg.color = bgColor;
            if (statusBadgeText != null)
            {
                LocalizedText.ApplyFont(statusBadgeText);
                statusBadgeText.text = label;
                statusBadgeText.color = textColor;
            }
        }

        private void RefreshUnlockConditions(StoryData story, bool showSection)
        {
            StoryUIHelper.ClearChildrenImmediateSafe(itemCostContainer);

            if (unlockConditionSection == null) return;

            bool hasAnyCondition = showSection && story.HasAnyUnlockCondition;
            if (!hasAnyCondition)
            {
                unlockConditionSection.SetActive(false);
                return;
            }

            StoryProgressManager progressMgr = StoryProgressManager.Instance;
            bool hasPrereqRow = false;

            if (prereqStoryRow != null)
            {
                bool hasPreStory = story.preStoryId > 0;
                prereqStoryRow.SetActive(hasPreStory);
                if (hasPreStory)
                {
                    hasPrereqRow = true;
                    bool met = progressMgr != null && progressMgr.IsPreStoryMet(story);
                    StoryData preStory = DataManager.Instance != null
                        ? DataManager.Instance.GetData<StoryData>("Story", story.preStoryId)
                        : null;
                    string preLabel = preStory != null
                        ? StoryUIHelper.GetLocalizedFormat("UI_STORY_PREREQ_PRE_STORY", "이전 스토리 EP.{0} 열람 완료", $"{preStory.episodeIndex:D2}")
                        : StoryUIHelper.GetLocalizedFormat("UI_STORY_PREREQ_PRE_STORY_ID", "이전 스토리 #{0} 열람 완료", story.preStoryId);
                    ApplyPrereqRowStyle(prereqStoryBg, prereqStoryIcon, prereqStoryLabel, preLabel, met);
                }
            }

            if (prereqStageRow != null)
            {
                bool hasStageReq = story.requiredStageId > 0;
                prereqStageRow.SetActive(hasStageReq);
                if (hasStageReq)
                {
                    hasPrereqRow = true;
                    bool met = progressMgr != null && progressMgr.IsRequiredStageMet(story);
                    StageData stage = DataManager.Instance != null
                        ? DataManager.Instance.GetData<StageData>("Stage", story.requiredStageId)
                        : null;
                    string stageName = stage != null
                        ? stage.GetLocalizedName()
                        : StoryUIHelper.GetLocalizedFormat("UI_STORY_PREREQ_STAGE_FALLBACK", "스테이지 #{0}", story.requiredStageId);
                    ApplyPrereqRowStyle(
                        prereqStageBg,
                        prereqStageIcon,
                        prereqStageLabel,
                        StoryUIHelper.GetLocalizedFormat("UI_STORY_PREREQ_STAGE", "선행 스테이지 클리어 · {0}", stageName),
                        met);
                }
            }

            if (prerequisiteList != null)
                prerequisiteList.SetActive(hasPrereqRow);

            int costCount = StoryUIHelper.PopulateCostSlots(
                itemCostContainer,
                itemSlotPrefab,
                story.unlockCosts,
                new Vector2(132f, 192f),
                24f,
                26f);

            if (itemCostContainer != null)
                itemCostContainer.gameObject.SetActive(costCount > 0);

            unlockConditionSection.SetActive(hasPrereqRow || costCount > 0);
        }

        private void ApplyPrereqRowStyle(Image bg, Image icon, TextMeshProUGUI label, string text, bool met)
        {
            if (bg != null)
                bg.color = met ? PrereqMetBgColor : PrereqUnmetBgColor;

            Color accent = met ? PrereqMetTextColor : PrereqUnmetTextColor;
            if (icon != null)
            {
                icon.sprite = met ? checkSprite : lockSprite;
                icon.color = accent;
            }

            if (label != null)
            {
                LocalizedText.ApplyFont(label);
                label.text = text;
                label.color = accent;
            }
        }

        private void RefreshRewardSection(StoryData story, bool isRewarded)
        {
            if (rewardSection == null) return;

            var validRewards = CollectValidRewards(story.rewards);
            if (validRewards.Count == 0 || rewardRow == null || rewardPillTemplate == null)
            {
                rewardSection.SetActive(false);
                return;
            }

            EnsureRewardPillPool(validRewards.Count);
            rewardSection.SetActive(true);

            Color pillBgColor = isRewarded ? RewardClaimedBgColor : RewardUnclaimedBgColor;
            Color pillTextColor = isRewarded ? RewardClaimedTextColor : RewardUnclaimedTextColor;

            for (int i = 0; i < _rewardPillPool.Count; i++)
            {
                GameObject pillGo = _rewardPillPool[i];
                if (pillGo == null) continue;

                if (i >= validRewards.Count)
                {
                    pillGo.SetActive(false);
                    continue;
                }

                QuestReward reward = validRewards[i];
                pillGo.SetActive(true);
                StoryUIHelper.ResolveTypedEntry(reward.Type, reward.Id, out Sprite icon, out string displayName, out _);

                Image pillBg = pillGo.GetComponent<Image>();
                if (pillBg != null) pillBg.color = pillBgColor;

                Transform iconTf = pillGo.transform.Find("RewardIcon");
                if (iconTf != null)
                {
                    Image iconImg = iconTf.GetComponent<Image>();
                    if (iconImg != null)
                    {
                        iconImg.sprite = icon;
                        iconImg.gameObject.SetActive(icon != null);
                    }
                }

                Transform textTf = pillGo.transform.Find("RewardText");
                if (textTf != null)
                {
                    TextMeshProUGUI textTmp = textTf.GetComponent<TextMeshProUGUI>();
                    if (textTmp != null)
                    {
                        LocalizedText.ApplyFont(textTmp);
                        textTmp.text = isRewarded
                            ? StoryUIHelper.GetLocalizedFormat("UI_STORY_REWARD_CLAIMED_FORMAT", "지급 완료 · {0} x{1}", displayName, reward.Count)
                            : $"{displayName} x{reward.Count}";
                        textTmp.color = pillTextColor;
                    }
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rewardRow);
        }

        private static List<QuestReward> CollectValidRewards(QuestReward[] rewards)
        {
            var result = new List<QuestReward>();
            if (rewards == null) return result;

            foreach (QuestReward reward in rewards)
            {
                if (reward == null || reward.Id <= 0 || reward.Count <= 0) continue;
                string normalized = reward.Type != null ? reward.Type.Trim() : string.Empty;
                if (normalized != "ITEM" && normalized != "USER_ITEM") continue;
                result.Add(reward);
            }

            return result;
        }

        private void EnsureRewardPillPool(int requiredCount)
        {
            if (_rewardPillPool.Count == 0 && rewardPillTemplate != null)
            {
                _rewardPillPool.Add(rewardPillTemplate);
                for (int i = 0; i < rewardRow.childCount; i++)
                {
                    GameObject child = rewardRow.GetChild(i).gameObject;
                    if (child != rewardPillTemplate && !_rewardPillPool.Contains(child))
                        _rewardPillPool.Add(child);
                }
            }

            while (_rewardPillPool.Count < requiredCount)
            {
                GameObject instance = Instantiate(rewardPillTemplate, rewardRow, false);
                instance.name = $"RewardPill_{_rewardPillPool.Count}";
                _rewardPillPool.Add(instance);
            }
        }

        private void RefreshPrimaryCta(StoryEpisodeState state)
        {
            Color btnColor;
            string btnLabel;
            Sprite btnIcon;
            bool interactable;

            switch (state)
            {
                case StoryEpisodeState.Read:
                    btnColor = ReadColor;
                    btnLabel = StoryUIHelper.GetLocalized("UI_STORY_CTA_REREAD", "다시 열람하기");
                    btnIcon = readSprite != null ? readSprite : checkSprite;
                    interactable = true;
                    break;
                case StoryEpisodeState.Unread:
                    btnColor = UnreadColor;
                    btnLabel = StoryUIHelper.GetLocalized("UI_STORY_CTA_READ", "이야기 열람하기");
                    btnIcon = readSprite != null ? readSprite : checkSprite;
                    interactable = true;
                    break;
                case StoryEpisodeState.Unlockable:
                    btnColor = UnlockableColor;
                    btnLabel = StoryUIHelper.GetLocalized("UI_STORY_CTA_UNLOCK", "스토리 해금하기");
                    btnIcon = unlockSprite;
                    interactable = true;
                    break;
                case StoryEpisodeState.ComingSoon:
                    btnColor = LockedBtnColor;
                    btnLabel = StoryUIHelper.GetLocalized("UI_STORY_CTA_COMING_SOON", "업데이트 예정");
                    btnIcon = lockSprite;
                    interactable = false;
                    break;
                default:
                    btnColor = LockedBtnColor;
                    btnLabel = StoryUIHelper.GetLocalized("UI_STORY_CTA_LOCKED", "조건 미달성");
                    btnIcon = lockSprite;
                    interactable = false;
                    break;
            }

            if (primaryActionBg != null) primaryActionBg.color = btnColor;
            if (primaryActionIcon != null)
            {
                primaryActionIcon.sprite = btnIcon;
                primaryActionIcon.gameObject.SetActive(btnIcon != null);
            }
            if (primaryActionText != null)
            {
                LocalizedText.ApplyFont(primaryActionText);
                primaryActionText.text = btnLabel;
            }

            if (primaryActionButton != null)
            {
                primaryActionButton.interactable = interactable;
                primaryActionButton.onClick.RemoveAllListeners();
                primaryActionButton.onClick.AddListener(HandlePrimaryActionClicked);
            }
        }

        private void HandlePrimaryActionClicked()
        {
            _onPrimaryAction?.Invoke();
        }
    }
}
