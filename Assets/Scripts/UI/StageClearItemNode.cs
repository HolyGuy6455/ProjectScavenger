using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    public class StageClearItemNode : MonoBehaviour
    {
        [SerializeField] private Image itemIcon;
        [SerializeField] private TextMeshProUGUI countText;
        [SerializeField] private GameObject bonusTag;
        [SerializeField] private GameObject glowEffect;
        [SerializeField] private FigmaImage rarityFrame;

        private FigmaFrameVisualBackup _rarityFrameBackup;

        private void Awake()
        {
            EnsureRarityFrame();
        }

        private void EnsureRarityFrame()
        {
            if (rarityFrame == null)
            {
                Transform bg = transform.Find("background");
                if (bg != null)
                {
                    rarityFrame = bg.GetComponent<FigmaImage>();
                }
            }
            _rarityFrameBackup.CaptureIfNeeded(rarityFrame);
        }

        private void ApplyRarityVisual(ItemRarity? rarity)
        {
            EnsureRarityFrame();
            ItemRarityPalette.ApplyToFigmaFrame(rarityFrame, ref _rarityFrameBackup, rarity);
        }

        public void Setup(ItemData itemData, int count, bool isBonus)
        {
            ApplyRarityVisual(itemData != null ? itemData.Rarity : (ItemRarity?)null);
            if (itemData != null && itemIcon != null)
            {
                Sprite sprite = SpriteManager.Instance.LoadSprite(itemData.uiResource);
                if (sprite != null)
                {
                    itemIcon.sprite = sprite;
                    itemIcon.enabled = true;
                }
                else
                {
                    itemIcon.enabled = false;
                }
            }

            if (countText != null)
            {
                countText.text = count.ToString();
            }

            if (bonusTag != null)
            {
                bonusTag.SetActive(isBonus);
            }

            if (glowEffect != null)
            {
                glowEffect.SetActive(isBonus);
            }
        }
    }
}
