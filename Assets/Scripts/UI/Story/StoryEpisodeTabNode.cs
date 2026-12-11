using System;
using Scavenger.RedDot;
using Scavenger.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// StorySelectPanel 좌측 에피소드 책갈피 목록의 단일 항목을 제어합니다.
    /// </summary>
    public class StoryEpisodeTabNode : MonoBehaviour
    {
        private static readonly Color ReadAccentColor = new Color(0.424f, 0.518f, 0.337f, 1f);
        private static readonly Color UnreadAccentColor = new Color(0.76f, 0.49f, 0.14f, 1f);
        private static readonly Color UnlockableAccentColor = new Color(0.831f, 0.541f, 0.204f, 1f);
        private static readonly Color LockedAccentColor = new Color(0.60f, 0.54f, 0.48f, 0.90f);

        private static readonly Color ReadPaperColor = new Color(0.985f, 0.972f, 0.945f, 0.85f);
        private static readonly Color ActivePaperColor = new Color(0.995f, 0.982f, 0.945f, 0.96f);
        private static readonly Color LockedPaperColor = new Color(0.94f, 0.92f, 0.89f, 0.72f);

        private static readonly Color NormalTitleColor = new Color(0.169f, 0.129f, 0.094f, 1f);
        private static readonly Color LockedTitleColor = new Color(0.35f, 0.29f, 0.24f, 0.88f);

        [Header("Hierarchy References")]
        [SerializeField] private Button button;
        [SerializeField] private RectTransform contentPivot;
        [SerializeField] private Image paperBg;
        [SerializeField] private GameObject selectedBorder;
        [SerializeField] private Image topAccentBar;
        [SerializeField] private TextMeshProUGUI episodeNumText;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI stateLabelText;
        [SerializeField] private Image statusIconBox;
        [SerializeField] private Image statusIcon;

        [Header("State Sprites")]
        [SerializeField] private Sprite checkSprite;
        [SerializeField] private Sprite unreadSprite;
        [SerializeField] private Sprite unlockableSprite;
        [SerializeField] private Sprite lockedSprite;
        [SerializeField] private RedDotBadge redDotBadge;

        private StoryData _storyData;
        private Action<StoryData> _onClicked;

        public StoryData StoryData => _storyData;

        public void Setup(StoryData data, StoryEpisodeState state, bool isSelected, Action<StoryData> onClicked)
        {
            _storyData = data;
            _onClicked = onClicked;

            if (data == null)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);

            if (episodeNumText != null)
            {
                LocalizedText.ApplyFont(episodeNumText);
                episodeNumText.text = $"EP.{data.episodeIndex:D2}";
            }

            bool isLockedStyle = state == StoryEpisodeState.Locked || state == StoryEpisodeState.ComingSoon;

            if (titleText != null)
            {
                LocalizedText.ApplyFont(titleText);
                titleText.text = StoryUIHelper.FormatVerticalTitle(data.GetLocalizedTitle());
                titleText.color = isLockedStyle ? LockedTitleColor : NormalTitleColor;
            }

            ApplyStateVisual(state, isSelected);

            if (contentPivot != null)
                contentPivot.anchoredPosition = isSelected ? new Vector2(0f, -24f) : Vector2.zero;

            if (selectedBorder != null)
                selectedBorder.SetActive(isSelected);

            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(HandleClicked);
            }

            BindRedDot(data);
        }

        private void BindRedDot(StoryData data)
        {
            if (data == null || data.id <= 0) return;

            if (redDotBadge == null)
            {
                redDotBadge = GetComponentInChildren<RedDotBadge>(true);
            }
            if (redDotBadge != null)
            {
                int chapterId = data.chapterId > 0 ? data.chapterId : 0;
                redDotBadge.Bind(RedDotCategory.Story, chapterId, data.id);
            }
        }

        private void ApplyStateVisual(StoryEpisodeState state, bool isSelected)
        {
            Color accent;
            string label;
            Sprite icon;

            switch (state)
            {
                case StoryEpisodeState.Read:
                    accent = ReadAccentColor;
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_READ", "열람 완료");
                    icon = checkSprite;
                    break;
                case StoryEpisodeState.Unread:
                    accent = UnreadAccentColor;
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_UNREAD", "열람 가능");
                    icon = unreadSprite != null ? unreadSprite : unlockableSprite;
                    break;
                case StoryEpisodeState.Unlockable:
                    accent = UnlockableAccentColor;
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_UNLOCKABLE", "해금 가능");
                    icon = unlockableSprite;
                    break;
                case StoryEpisodeState.ComingSoon:
                    accent = LockedAccentColor;
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_COMING_SOON", "업데이트 예정");
                    icon = lockedSprite;
                    break;
                default:
                    accent = LockedAccentColor;
                    label = StoryUIHelper.GetLocalized("UI_STORY_STATE_LOCKED", "잠김");
                    icon = lockedSprite;
                    break;
            }

            bool isLockedStyle = state == StoryEpisodeState.Locked || state == StoryEpisodeState.ComingSoon;

            if (paperBg != null)
            {
                paperBg.color = isSelected
                    ? ActivePaperColor
                    : (isLockedStyle ? LockedPaperColor : ReadPaperColor);
            }

            if (topAccentBar != null) topAccentBar.color = accent;

            if (stateLabelText != null)
            {
                LocalizedText.ApplyFont(stateLabelText);
                stateLabelText.text = label;
                stateLabelText.color = isLockedStyle
                    ? new Color(0.56f, 0.49f, 0.43f, 1f)
                    : accent;
            }

            if (statusIconBox != null)
                statusIconBox.color = new Color(accent.r, accent.g, accent.b, 0.16f);

            if (statusIcon != null)
            {
                statusIcon.sprite = icon;
                statusIcon.color = accent;
            }
        }

        private void HandleClicked()
        {
            if (_storyData != null)
                _onClicked?.Invoke(_storyData);
        }
    }
}
