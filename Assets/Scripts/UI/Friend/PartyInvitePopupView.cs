using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Compact analog memo-card popup shown when receiving a party support invite.
    /// Supports real-time unscaled countdown and static Edit-mode preview.
    /// </summary>
    public class PartyInvitePopupView : MonoBehaviour
    {
        [Header("Header & Queue")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private GameObject queueBadgeRoot;
        [SerializeField] private TextMeshProUGUI queueBadgeText;

        [Header("Inviter Info")]
        [SerializeField] private Image inviterAvatarImage;
        [SerializeField] private TextMeshProUGUI inviterNameText;
        [SerializeField] private TextMeshProUGUI inviterLevelText;
        [SerializeField] private TextMeshProUGUI inviteMessageText;

        [Header("Stage Info")]
        [SerializeField] private TextMeshProUGUI stageTypeText;
        [SerializeField] private TextMeshProUGUI stageNameText;

        [Header("Countdown Bar")]
        [SerializeField] private RectTransform timerFillRect;
        [SerializeField] private Image timerFillImage;
        [SerializeField] private TextMeshProUGUI timerRemainingText;

        [Header("Buttons")]
        [SerializeField] private Button declineButton;
        [SerializeField] private Button acceptButton;

        public event Action<string> OnAcceptClicked;
        public event Action<string> OnDeclineClicked;
        public event Action<string> OnExpired;

        private static readonly Color OliveGreen = new Color(0.318f, 0.467f, 0.267f, 1f);
        private static readonly Color WarningAmber = new Color(0.784f, 0.541f, 0.180f, 1f);
        private static readonly Color UrgentCrimson = new Color(0.698f, 0.278f, 0.278f, 1f);

        private string _inviteId = string.Empty;
        private float _totalSeconds = 30f;
        private float _remainingSeconds;
        private bool _timerRunning;
        private bool _listenersBound;

        public void BindReferences(
            TextMeshProUGUI titleLbl,
            GameObject queueRoot,
            TextMeshProUGUI queueLbl,
            Image avatarImg,
            TextMeshProUGUI nameLbl,
            TextMeshProUGUI levelLbl,
            TextMeshProUGUI msgLbl,
            TextMeshProUGUI stgTypeLbl,
            TextMeshProUGUI stgNameLbl,
            RectTransform fillRt,
            Image fillImg,
            TextMeshProUGUI remainLbl,
            Button declineBtn,
            Button acceptBtn)
        {
            titleText = titleLbl;
            queueBadgeRoot = queueRoot;
            queueBadgeText = queueLbl;
            inviterAvatarImage = avatarImg;
            inviterNameText = nameLbl;
            inviterLevelText = levelLbl;
            inviteMessageText = msgLbl;
            stageTypeText = stgTypeLbl;
            stageNameText = stgNameLbl;
            timerFillRect = fillRt;
            timerFillImage = fillImg;
            timerRemainingText = remainLbl;
            declineButton = declineBtn;
            acceptButton = acceptBtn;
        }

        private void Awake()
        {
            EnsureListeners();
        }

        public void Show(PartyInviteViewModel vm, float? previewRemainingSeconds = null)
        {
            if (vm == null) return;

            float remaining = previewRemainingSeconds.HasValue
                ? previewRemainingSeconds.Value
                : Mathf.Max(1f, vm.ExpiresInSeconds);
            ApplyViewModel(vm, remaining, runTimer: !previewRemainingSeconds.HasValue, activate: true);
        }

        public void ConfigureRuntime(PartyInviteViewModel vm, float remainingSeconds)
        {
            if (vm == null) return;
            ApplyViewModel(vm, remainingSeconds, runTimer: true, activate: false);
        }

        private void ApplyViewModel(PartyInviteViewModel vm, float remainingSeconds, bool runTimer, bool activate)
        {
            EnsureListeners();
            _inviteId = vm.InviteId ?? string.Empty;
            _totalSeconds = Mathf.Max(1f, vm.ExpiresInSeconds);
            _remainingSeconds = Mathf.Clamp(remainingSeconds, 0f, _totalSeconds);
            _timerRunning = runTimer && Application.isPlaying;

            if (titleText != null)
            {
                LocalizedText.ApplyFont(titleText);
                titleText.text = LocalizationManager.Get("UI_PARTY_INVITE_TITLE");
            }

            if (queueBadgeRoot != null)
            {
                queueBadgeRoot.SetActive(vm.QueueTotal > 1);
            }

            if (queueBadgeText != null)
            {
                LocalizedText.ApplyFont(queueBadgeText);
                queueBadgeText.text = $"{Mathf.Max(1, vm.QueueIndex)} / {Mathf.Max(1, vm.QueueTotal)}";
            }

            if (inviterAvatarImage != null)
            {
                Sprite sprite = vm.AvatarSpriteOverride != null
                    ? vm.AvatarSpriteOverride
                    : ProfileIconHelper.LoadProfileIconSprite(vm.InviterProfileIconId);
                inviterAvatarImage.sprite = sprite;
                inviterAvatarImage.enabled = sprite != null;
            }

            if (inviterNameText != null)
            {
                LocalizedText.ApplyFont(inviterNameText);
                inviterNameText.text = string.IsNullOrEmpty(vm.InviterUsername)
                    ? LocalizationManager.Get("UI_COMMON_MEMBER_FALLBACK", vm.InviterUserId)
                    : vm.InviterUsername;
            }

            if (inviterLevelText != null)
            {
                LocalizedText.ApplyFont(inviterLevelText);
                inviterLevelText.text = $"Lv.{Mathf.Max(1, vm.InviterLevel)}";
            }

            if (inviteMessageText != null)
            {
                LocalizedText.ApplyFont(inviteMessageText);
                string who = string.IsNullOrEmpty(vm.InviterUsername)
                    ? LocalizationManager.Get("UI_INVITEFRIEND_COL_FRIEND")
                    : vm.InviterUsername;
                inviteMessageText.text = LocalizationManager.Get("UI_PARTY_INVITE_MSG_FORMAT", who);
            }

            if (stageTypeText != null)
            {
                LocalizedText.ApplyFont(stageTypeText);
                stageTypeText.text = string.IsNullOrEmpty(vm.StageTypeLabel)
                    ? LocalizationManager.Get("UI_PARTY_INVITE_STAGE_TYPE_DEFAULT")
                    : vm.StageTypeLabel;
            }

            if (stageNameText != null)
            {
                LocalizedText.ApplyFont(stageNameText);
                stageNameText.text = string.IsNullOrEmpty(vm.StageDisplayName)
                    ? LocalizationManager.Get("UI_PARTY_INVITE_STAGE_FORMAT", 1)
                    : vm.StageDisplayName;
            }

            if (activate && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            RefreshTimerVisual();
        }

        public void Hide()
        {
            _timerRunning = false;
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!_timerRunning || !Application.isPlaying) return;

            _remainingSeconds = Mathf.Max(0f, _remainingSeconds - Time.unscaledDeltaTime);
            RefreshTimerVisual();

            if (_remainingSeconds <= 0f)
            {
                _timerRunning = false;
                string expiredId = _inviteId;
                OnExpired?.Invoke(expiredId);
            }
        }

        private void RefreshTimerVisual()
        {
            float ratio = _totalSeconds > 0f ? Mathf.Clamp01(_remainingSeconds / _totalSeconds) : 0f;

            if (timerFillRect != null)
            {
                timerFillRect.anchorMin = Vector2.zero;
                timerFillRect.anchorMax = new Vector2(ratio, 1f);
                timerFillRect.offsetMin = Vector2.zero;
                timerFillRect.offsetMax = Vector2.zero;
            }

            if (timerFillImage != null)
            {
                timerFillImage.color = _remainingSeconds <= 5f
                    ? UrgentCrimson
                    : (_remainingSeconds <= 10f ? WarningAmber : OliveGreen);
            }

            if (timerRemainingText != null)
            {
                LocalizedText.ApplyFont(timerRemainingText);
                timerRemainingText.text = LocalizationManager.Get("UI_PARTY_INVITE_TIMER_SEC_FORMAT", Mathf.CeilToInt(_remainingSeconds));
            }
        }

        private void EnsureListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            if (declineButton != null)
            {
                declineButton.onClick.AddListener(() =>
                {
                    _timerRunning = false;
                    OnDeclineClicked?.Invoke(_inviteId);
                });
            }

            if (acceptButton != null)
            {
                acceptButton.onClick.AddListener(() =>
                {
                    _timerRunning = false;
                    OnAcceptClicked?.Invoke(_inviteId);
                });
            }
        }
    }
}
