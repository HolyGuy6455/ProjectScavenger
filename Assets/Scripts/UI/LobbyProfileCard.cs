using Scavenger.Network;
using Scavenger.Network.DTOs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class LobbyProfileCard : MonoBehaviour
    {
        [SerializeField] private Image profileImage;
        [SerializeField] private TextMeshProUGUI playerNameText;
        [SerializeField] private TextMeshProUGUI levelText;
        [SerializeField] private Button openProfileButton;

        private void Awake()
        {
            if (openProfileButton != null)
            {
                openProfileButton.onClick.RemoveListener(OnClickOpenProfile);
                openProfileButton.onClick.AddListener(OnClickOpenProfile);
            }
        }

        private void OnEnable()
        {
            var dataManager = UserDataManager.Instance;
            if (dataManager != null)
            {
                dataManager.OnProfileUpdated -= Refresh;
                dataManager.OnProfileUpdated += Refresh;
                if (dataManager.MyProfile == null)
                {
                    dataManager.FetchMyProfile(showLoading: false, showErrorToast: false);
                }
            }

            Refresh();
        }

        private void OnDisable()
        {
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnProfileUpdated -= Refresh;
            }
        }

        public void Refresh()
        {
            ProfileResponse profile = UserDataManager.Instance != null ? UserDataManager.Instance.MyProfile : null;
            if (profile != null)
            {
                if (playerNameText != null)
                    playerNameText.text = profile.username ?? string.Empty;

                if (levelText != null)
                    levelText.text = $"Lv. {Mathf.Max(1, profile.level)}";

                if (profileImage != null)
                {
                    Sprite sp = ProfileIconHelper.LoadProfileIconSprite(profile.profileIconId);
                    if (sp != null) profileImage.sprite = sp;
                }
                return;
            }

            if (playerNameText != null && NetworkAuthManager.Instance != null && !string.IsNullOrEmpty(NetworkAuthManager.Instance.Username))
            {
                playerNameText.text = NetworkAuthManager.Instance.Username;
            }
        }

        private void OnClickOpenProfile()
        {
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.OpenMyProfile();
            }
        }
    }
}
