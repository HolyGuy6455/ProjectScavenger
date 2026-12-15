using Scavenger.Network;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Scavenger.UI
{
    public class UI_UserListItem : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI usernameText;
        [SerializeField] private Button inviteButton;

        private UserInfo _targetUser;

        private void Awake()
        {
            if (inviteButton != null)
            {
                inviteButton.onClick.AddListener(OnInviteButtonClicked);
            }
        }

        public void Initialize(UserInfo user)
        {
            _targetUser = user;
            
            if (usernameText != null)
            {
                usernameText.text = _targetUser.username;
            }
        }

        private void OnInviteButtonClicked()
        {
            if (_targetUser == null || NetworkPartyManager.Instance == null) return;

            int stageId = OutGameUIManager.Instance != null ? OutGameUIManager.Instance.SelectedStageId : 1;
            int stageType = OutGameUIManager.Instance != null ? (int)OutGameUIManager.Instance.SelectedStageType : 0;
            inviteButton.interactable = false;

            NetworkPartyManager.Instance.InviteToParty(_targetUser.id, stageId, stageType, result =>
            {
                if (this == null) return;
                if (result != null && result.success)
                {
                    OutGameUIManager.Instance?.ShowToast(LocalizationManager.Get("UI_PARTY_INVITE_SENT_SINGLE", _targetUser.username));
                }
                else
                {
                    if (inviteButton != null) inviteButton.interactable = true;
                    OutGameUIManager.Instance?.ShowToast(NetworkPartyManager.GetInviteErrorMessage(result));
                }
            });
        }
    }
}
