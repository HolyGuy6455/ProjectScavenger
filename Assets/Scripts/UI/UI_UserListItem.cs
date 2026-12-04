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
                    OutGameUIManager.Instance?.ShowToast($"{_targetUser.username}님에게 파티 초대를 보냈습니다.");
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
