using System;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class ProfileIconNode : MonoBehaviour
    {
        [SerializeField] private Image iconImage;
        [SerializeField] private GameObject selectedFrameObj;
        [SerializeField] private GameObject equippedBadgeObj;
        [SerializeField] private Button selectButton;

        private int _iconId;
        private Action<int> _onClick;

        public int IconId => _iconId;

        public void Initialize(int iconId, Sprite sprite, bool isEquipped, bool isSelected, Action<int> onClick)
        {
            _iconId = iconId;
            _onClick = onClick;

            if (iconImage != null)
            {
                iconImage.sprite = sprite;
                iconImage.enabled = sprite != null;
            }

            if (equippedBadgeObj != null)
            {
                equippedBadgeObj.SetActive(isEquipped);
            }

            SetSelected(isSelected);

            if (selectButton != null)
            {
                selectButton.onClick.RemoveAllListeners();
                selectButton.onClick.AddListener(HandleClick);
            }
        }

        public void SetSelected(bool isSelected)
        {
            if (selectedFrameObj != null)
            {
                selectedFrameObj.SetActive(isSelected);
            }
        }

        private void HandleClick()
        {
            _onClick?.Invoke(_iconId);
        }
    }
}
