using System;
using Scavenger.Network;
using Scavenger.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 스토리 해금 시 소모 재화·아이템을 최종 확인하는 2분할 기록 열람 승인서 티켓 팝업입니다.
    /// </summary>
    public class StoryUnlockPopup : MonoBehaviour, IOutGameBackHandler
    {
        public void HandleBack() => CloseSelf();

        [Header("Ticket Root & Buttons")]
        [SerializeField] private RectTransform ticketCard;
        [SerializeField] private Button dimBackdropButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button confirmUnlockButton;

        [Header("Texts & Badges")]
        [SerializeField] private TextMeshProUGUI permitSerialText;
        [SerializeField] private TextMeshProUGUI headerTitleText;
        [SerializeField] private TextMeshProUGUI episodeTitleText;
        [SerializeField] private GameObject prereqPill;
        [SerializeField] private TextMeshProUGUI confirmGuideText;

        [Header("Dynamic Unlock Cost Slots")]
        [SerializeField] private GameObject costSlotSection;
        [SerializeField] private Transform costSlotContainer;
        [SerializeField] private GameObject itemSlotPrefab;

        private StoryData _story;
        private Action _onUnlocked;
        private bool _isUnlocking;
        private bool _openedViaOutGameUIManager;

        public void Open(StoryData story, Action onUnlocked, bool openedViaOutGameUIManager = false)
        {
            _story = story;
            _onUnlocked = onUnlocked;
            _isUnlocking = false;
            _openedViaOutGameUIManager = openedViaOutGameUIManager;

            if (_story == null)
            {
                CloseSelf();
                return;
            }

            if (permitSerialText != null)
            {
                permitSerialText.text = $"ARCHIVE PERMIT  //  NO. {_story.chapterId:D2}-{_story.episodeIndex:D2}";
            }

            if (headerTitleText != null)
            {
                LocalizedText.ApplyFont(headerTitleText);
                headerTitleText.text = StoryUIHelper.GetLocalizedFormat(
                    "UI_STORY_UNLOCK_HEADER_FORMAT",
                    "기록 열람 승인서  ·  EP.{0}",
                    $"{_story.episodeIndex:D2}");
            }

            if (episodeTitleText != null)
            {
                LocalizedText.ApplyFont(episodeTitleText);
                episodeTitleText.text = _story.GetLocalizedTitle();
            }

            if (prereqPill != null)
            {
                prereqPill.SetActive(_story.preStoryId > 0 || _story.requiredStageId > 0);
            }

            int costCount = StoryUIHelper.PopulateCostSlots(
                costSlotContainer,
                itemSlotPrefab,
                _story.unlockCosts,
                new Vector2(154f, 236f),
                26f,
                28f);

            if (costSlotSection != null)
                costSlotSection.SetActive(costCount > 0);

            if (confirmGuideText != null)
            {
                LocalizedText.ApplyFont(confirmGuideText);
                confirmGuideText.text = costCount > 0
                    ? StoryUIHelper.GetLocalized("UI_STORY_UNLOCK_GUIDE_WITH_COST", "아래 물자를 반납하고 열람을 승인할까요?")
                    : StoryUIHelper.GetLocalized("UI_STORY_UNLOCK_GUIDE_NO_COST", "해금 조건을 모두 충족했습니다. 열람을 승인할까요?");
            }

            BindButtons();
            SetButtonsInteractable(true);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            if (ticketCard != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(ticketCard);
            }
        }

        private void BindButtons()
        {
            BindCloseListener(dimBackdropButton);
            BindCloseListener(closeButton);
            BindCloseListener(cancelButton);

            if (confirmUnlockButton != null)
            {
                confirmUnlockButton.onClick.RemoveAllListeners();
                confirmUnlockButton.onClick.AddListener(OnConfirmUnlockClicked);
            }
        }

        private void BindCloseListener(Button btn)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(CloseSelf);
        }

        private void SetButtonsInteractable(bool interactable)
        {
            if (confirmUnlockButton != null) confirmUnlockButton.interactable = interactable;
            if (cancelButton != null) cancelButton.interactable = interactable;
            if (closeButton != null) closeButton.interactable = interactable;
        }

        private void OnConfirmUnlockClicked()
        {
            if (_isUnlocking || _story == null) return;

            _isUnlocking = true;
            SetButtonsInteractable(false);

            int targetStoryId = _story.id;
            StoryProgressManager.Instance.UnlockStory(
                targetStoryId,
                onSuccess: _ =>
                {
                    if (this == null) return;
                    _isUnlocking = false;
                    Action callback = _onUnlocked;
                    CloseSelf();
                    callback?.Invoke();
                },
                onFailure: message =>
                {
                    if (this == null) return;
                    _isUnlocking = false;
                    SetButtonsInteractable(true);
                    string fallback = string.IsNullOrEmpty(message)
                        ? StoryUIHelper.GetLocalized("UI_STORY_UNLOCK_ERR_FAILED", "스토리 해금에 실패했습니다.")
                        : message;
                    if (OutGameUIManager.Instance != null)
                        OutGameUIManager.Instance.ShowToast(fallback);
                    else
                        NetworkRequestManager.Instance.ShowToast(fallback);
                });
        }

        public void CloseSelf()
        {
            if (_isUnlocking) return;

            if (_openedViaOutGameUIManager && OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ClosePopup(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }
}
