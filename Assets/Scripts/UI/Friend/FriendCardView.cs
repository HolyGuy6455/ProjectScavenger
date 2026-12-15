using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Analog paper card representing a friend, pending request, search result, or recommended user.
    /// </summary>
    public class FriendCardView : MonoBehaviour
    {
        [Header("Card Chrome")]
        [SerializeField] private Image cardBackground;
        [SerializeField] private Image accentStripe;
        [SerializeField] private Button profileButton;
        [SerializeField] private Image avatarImage;
        [SerializeField] private Image presenceDot;

        [Header("Identity & Status")]
        [SerializeField] private RectTransform identityColumnRect;
        [SerializeField] private TextMeshProUGUI usernameText;
        [SerializeField] private TextMeshProUGUI levelText;
        [SerializeField] private Image statusPillBg;
        [SerializeField] private TextMeshProUGUI statusPillText;

        [Header("Action Buttons")]
        [SerializeField] private Button primaryActionButton;
        [SerializeField] private Image primaryActionBg;
        [SerializeField] private TextMeshProUGUI primaryActionLabel;
        [SerializeField] private Button secondaryActionButton;
        [SerializeField] private Image secondaryActionBg;
        [SerializeField] private TextMeshProUGUI secondaryActionLabel;

        public event Action<int> OnProfileClicked;
        public event Action<int, FriendCardMode> OnPrimaryActionClicked;
        public event Action<int, FriendCardMode> OnSecondaryActionClicked;

        private static readonly Color OnlineGreen = new Color(0.318f, 0.467f, 0.267f, 1f);
        private static readonly Color InPartyAmber = new Color(0.784f, 0.541f, 0.180f, 1f);
        private static readonly Color OfflineTaupe = new Color(0.557f, 0.486f, 0.420f, 1f);
        private static readonly Color OnlinePillBg = new Color(0.890f, 0.925f, 0.851f, 1f);
        private static readonly Color InPartyPillBg = new Color(0.961f, 0.902f, 0.788f, 1f);
        private static readonly Color NeutralPillBg = new Color(0.914f, 0.875f, 0.808f, 1f);

        private static readonly Color IvoryText = new Color(0.980f, 0.965f, 0.933f, 1f);
        private static readonly Color MutedInk = new Color(0.420f, 0.357f, 0.306f, 1f);
        private static readonly Color EspressoDark = new Color(0.251f, 0.208f, 0.173f, 1f);
        private static readonly Color StampCrimson = new Color(0.698f, 0.278f, 0.278f, 1f);
        private static readonly Color MutedActionBg = new Color(0.820f, 0.773f, 0.698f, 1f);
        private static readonly Color CancelSepiaBg = new Color(0.510f, 0.435f, 0.369f, 1f);

        private int _userId;
        private FriendCardMode _mode;
        private bool _listenersBound;

        public void BindReferences(
            Image bg,
            Image stripe,
            Button profBtn,
            Image avatarImg,
            Image dotImg,
            TextMeshProUGUI nameLbl,
            TextMeshProUGUI lvlLbl,
            Image pillBg,
            TextMeshProUGUI pillLbl,
            Button primaryBtn,
            Image primaryBg,
            TextMeshProUGUI primaryLbl,
            Button secondaryBtn,
            Image secondaryBg,
            TextMeshProUGUI secondaryLbl)
        {
            cardBackground = bg;
            accentStripe = stripe;
            profileButton = profBtn;
            avatarImage = avatarImg;
            presenceDot = dotImg;
            usernameText = nameLbl;
            levelText = lvlLbl;
            statusPillBg = pillBg;
            statusPillText = pillLbl;
            primaryActionButton = primaryBtn;
            primaryActionBg = primaryBg;
            primaryActionLabel = primaryLbl;
            secondaryActionButton = secondaryBtn;
            secondaryActionBg = secondaryBg;
            secondaryActionLabel = secondaryLbl;
        }

        private void Awake()
        {
            EnsureListeners();
        }

        public void Setup(FriendCardViewModel vm)
        {
            if (vm == null) return;

            EnsureListeners();
            _userId = vm.UserId;
            _mode = vm.Mode;

            if (usernameText != null)
            {
                LocalizedText.ApplyFont(usernameText);
                usernameText.text = string.IsNullOrEmpty(vm.Username)
                    ? LocalizationManager.Get("UI_COMMON_MEMBER_FALLBACK", vm.UserId)
                    : vm.Username;
            }

            if (levelText != null)
            {
                LocalizedText.ApplyFont(levelText);
                levelText.text = $"Lv.{Mathf.Max(1, vm.Level)}";
            }

            if (avatarImage != null)
            {
                Sprite resolved = vm.AvatarSpriteOverride != null
                    ? vm.AvatarSpriteOverride
                    : ProfileIconHelper.LoadProfileIconSprite(vm.ProfileIconId);
                avatarImage.sprite = resolved;
                avatarImage.enabled = resolved != null;
            }

            ApplyPresenceAndStatus(vm);
            ApplyActionButtons(vm.Mode);
        }

        private void ApplyPresenceAndStatus(FriendCardViewModel vm)
        {
            Color dotColor = vm.InParty
                ? InPartyAmber
                : (vm.IsOnline ? OnlineGreen : OfflineTaupe);

            if (presenceDot != null)
            {
                presenceDot.color = dotColor;
                presenceDot.gameObject.SetActive(vm.Mode == FriendCardMode.Friend || vm.IsOnline);
            }

            if (accentStripe != null)
            {
                accentStripe.color = vm.Mode == FriendCardMode.Friend
                    ? dotColor
                    : (vm.Mode == FriendCardMode.IncomingRequest ? InPartyAmber : OfflineTaupe);
            }

            if (statusPillText != null && statusPillBg != null)
            {
                LocalizedText.ApplyFont(statusPillText);
                if (vm.Mode == FriendCardMode.Friend)
                {
                    if (vm.InParty)
                    {
                        statusPillBg.color = InPartyPillBg;
                        statusPillText.color = new Color(0.510f, 0.333f, 0.086f, 1f);
                        statusPillText.text = LocalizationManager.Get("UI_FRIEND_STATUS_IN_PARTY");
                    }
                    else if (vm.IsOnline)
                    {
                        statusPillBg.color = OnlinePillBg;
                        statusPillText.color = OnlineGreen;
                        statusPillText.text = LocalizationManager.Get("UI_FRIEND_STATUS_ONLINE");
                    }
                    else
                    {
                        statusPillBg.color = NeutralPillBg;
                        statusPillText.color = MutedInk;
                        statusPillText.text = LocalizationManager.Get("UI_FRIEND_STATUS_OFFLINE");
                    }
                }
                else
                {
                    statusPillBg.color = NeutralPillBg;
                    statusPillText.color = MutedInk;
                    statusPillText.text = $"UID {vm.UserId}";
                }
            }
        }

        private void ApplyActionButtons(FriendCardMode mode)
        {
            switch (mode)
            {
                case FriendCardMode.Friend:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, true, EspressoDark, IvoryText, LocalizationManager.Get("UI_FRIEND_BTN_PROFILE"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, true, true, StampCrimson, IvoryText, LocalizationManager.Get("UI_COMMON_DELETE"));
                    break;

                case FriendCardMode.IncomingRequest:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, true, OnlineGreen, IvoryText, LocalizationManager.Get("UI_FRIEND_BTN_ACCEPT"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, true, true, StampCrimson, IvoryText, LocalizationManager.Get("UI_FRIEND_BTN_DECLINE"));
                    break;

                case FriendCardMode.OutgoingRequest:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, true, CancelSepiaBg, IvoryText, LocalizationManager.Get("UI_FRIEND_BTN_CANCEL_REQUEST"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, false, false, MutedActionBg, MutedInk, string.Empty);
                    break;

                case FriendCardMode.Addable:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, true, OnlineGreen, IvoryText, LocalizationManager.Get("UI_FRIEND_BTN_ADD"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, false, false, MutedActionBg, MutedInk, string.Empty);
                    break;

                case FriendCardMode.RequestSent:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, false, MutedActionBg, MutedInk, LocalizationManager.Get("UI_FRIEND_BTN_REQUEST_SENT"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, false, false, MutedActionBg, MutedInk, string.Empty);
                    break;

                case FriendCardMode.AlreadyFriend:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, false, MutedActionBg, MutedInk, LocalizationManager.Get("UI_FRIEND_BTN_ALREADY_FRIEND"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, false, false, MutedActionBg, MutedInk, string.Empty);
                    break;

                case FriendCardMode.Self:
                    SetButton(primaryActionButton, primaryActionBg, primaryActionLabel, true, false, MutedActionBg, MutedInk, LocalizationManager.Get("UI_FRIEND_BTN_SELF"));
                    SetButton(secondaryActionButton, secondaryActionBg, secondaryActionLabel, false, false, MutedActionBg, MutedInk, string.Empty);
                    break;
            }

            if (identityColumnRect == null && usernameText != null)
            {
                identityColumnRect = usernameText.transform.parent as RectTransform;
            }

            if (secondaryActionButton != null)
            {
                bool twoButtons = secondaryActionButton.gameObject.activeSelf;
                if (primaryActionButton != null)
                {
                    RectTransform pRt = primaryActionButton.GetComponent<RectTransform>();
                    pRt.anchoredPosition = new Vector2(twoButtons ? -128f : -16f, 0f);
                }

                if (identityColumnRect != null)
                {
                    identityColumnRect.offsetMax = new Vector2(twoButtons ? -246f : -136f, -14f);
                }
            }
        }

        private static void SetButton(
            Button button,
            Image bg,
            TextMeshProUGUI label,
            bool visible,
            bool interactable,
            Color bgColor,
            Color textColor,
            string text)
        {
            if (button == null) return;
            button.gameObject.SetActive(visible);
            if (!visible) return;

            button.interactable = interactable;
            if (bg != null) bg.color = bgColor;
            if (label != null)
            {
                LocalizedText.ApplyFont(label);
                label.color = textColor;
                label.text = text;
            }
        }

        private void EnsureListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            if (profileButton != null)
            {
                profileButton.onClick.RemoveListener(HandleProfileClicked);
                profileButton.onClick.AddListener(HandleProfileClicked);
            }

            if (primaryActionButton != null)
            {
                primaryActionButton.onClick.RemoveListener(HandlePrimaryClicked);
                primaryActionButton.onClick.AddListener(HandlePrimaryClicked);
            }

            if (secondaryActionButton != null)
            {
                secondaryActionButton.onClick.RemoveListener(HandleSecondaryClicked);
                secondaryActionButton.onClick.AddListener(HandleSecondaryClicked);
            }
        }

        private void HandleProfileClicked()
        {
            if (_userId > 0) OnProfileClicked?.Invoke(_userId);
        }

        private void HandlePrimaryClicked()
        {
            if (_userId > 0) OnPrimaryActionClicked?.Invoke(_userId, _mode);
        }

        private void HandleSecondaryClicked()
        {
            if (_userId > 0) OnSecondaryActionClicked?.Invoke(_userId, _mode);
        }
    }
}
