using Scavenger.Network;
using UnityEngine;
using TMPro;

namespace Scavenger.UI
{
    public class UI_PartyListItem : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI usernameText;
        [SerializeField] private UnityEngine.UI.Image readyIcon;

        public void Initialize(UserInfo user)
        {
            if (usernameText != null)
            {
                LocalizedText.ApplyFont(usernameText);
                // 본인 이름이면 텍스트에 '(나)'를 붙이고 노란색으로 강조
                if (NetworkAuthManager.Instance != null && user.username == NetworkAuthManager.Instance.Username)
                {
                    string selfTag = LocalizationManager.Get("UI_PARTY_SELF_TAG");
                    usernameText.text = $"{user.username} <color=yellow>{selfTag}</color>";
                }
                else
                {
                    usernameText.text = user.username;
                }
            }

            if (readyIcon != null)
            {
                readyIcon.gameObject.SetActive(user.isReady);
            }
        }
    }
}
