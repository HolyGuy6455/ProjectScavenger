using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Scavenger.UI;

public class ItemSlotWrapper : MonoBehaviour
{
    [SerializeField] private Image itemIcon;
    [SerializeField] private TextMeshProUGUI itemNameText;
    [SerializeField] private TextMeshProUGUI itemAmountText;
    [SerializeField] private UI_ItemInfoButton itemInfoButton;
    [SerializeField] private UI_EnemyInfoButton enemyInfoButton;

    [Header("Colors")]
    [SerializeField] private Color sufficientColor = Color.white;
    [SerializeField] private Color insufficientColor = Color.red;

    [Header("Rarity Frame")]
    [SerializeField] private Image rarityBorderImage;
    [SerializeField] private Image rarityBackgroundImage;

    private const float SlotWrapperFillTintStrength = 0.18f;
    private ImageFrameVisualBackup _rarityFrameBackup;

    private void Awake()
    {
        EnsureRarityFrame();
    }

    private void EnsureRarityFrame()
    {
        if (rarityBackgroundImage == null)
        {
            Transform backCard = transform.Find("BackCard");
            if (backCard != null)
            {
                rarityBackgroundImage = backCard.GetComponent<Image>();
            }
        }

        if (rarityBorderImage == null)
        {
            Transform stroke = transform.Find("BackCard/Stroke");
            if (stroke != null)
            {
                rarityBorderImage = stroke.GetComponent<Image>();
            }
        }

        _rarityFrameBackup.CaptureIfNeeded(rarityBorderImage, rarityBackgroundImage);
    }

    private void ApplyRarityByItemId(int itemId)
    {
        EnsureRarityFrame();
        ItemRarity? rarity = ItemRarityPalette.TryGetItemRarity(itemId, out ItemRarity resolved)
            ? resolved
            : (ItemRarity?)null;
        ItemRarityPalette.ApplyToImageFrame(
            rarityBorderImage,
            rarityBackgroundImage,
            ref _rarityFrameBackup,
            rarity,
            SlotWrapperFillTintStrength);
    }

    private void ConfigureInfoButtons(int itemId, int enemyId)
    {
        if (enemyId > 0)
        {
            if (itemInfoButton != null)
            {
                itemInfoButton.SetItemId(0);
                itemInfoButton.enabled = false;
            }

            if (enemyInfoButton == null)
            {
                GameObject target = itemInfoButton != null ? itemInfoButton.gameObject : gameObject;
                enemyInfoButton = target.GetComponent<UI_EnemyInfoButton>();
                if (enemyInfoButton == null)
                {
                    enemyInfoButton = target.AddComponent<UI_EnemyInfoButton>();
                }
            }

            enemyInfoButton.enabled = true;
            enemyInfoButton.SetEnemyId(enemyId);
            return;
        }

        if (enemyInfoButton != null)
        {
            enemyInfoButton.SetEnemyId(0);
            enemyInfoButton.enabled = false;
        }

        if (itemInfoButton != null)
        {
            itemInfoButton.enabled = true;
            itemInfoButton.SetItemId(itemId);
        }
    }

    public void SetData(Sprite icon, string name, int requiredAmount, int currentAmount, int itemId = 0)
    {
        ConfigureInfoButtons(itemId, 0);
        ApplyRarityByItemId(itemId);

        if (itemIcon != null && icon != null)
        {
            itemIcon.sprite = icon;
            itemIcon.enabled = true;
        }

        if (itemNameText != null)
        {
            LocalizedText.ApplyFont(itemNameText);
            itemNameText.text = name ?? "";
        }

        if (itemAmountText != null)
        {
            // (현재 수량) / (필요 수량)
            itemAmountText.text = $"{currentAmount} / {requiredAmount}";
            
            if (currentAmount >= requiredAmount)
            {
                itemAmountText.color = sufficientColor;
            }
            else
            {
                itemAmountText.color = insufficientColor;
            }
        }
    }

    public void SetRewardData(Sprite icon, int amount, int itemId = 0)
    {
        ConfigureInfoButtons(itemId, 0);
        ApplyRarityByItemId(itemId);

        if (itemIcon != null)
        {
            itemIcon.sprite = icon;
            itemIcon.enabled = icon != null;
        }

        if (itemAmountText != null)
        {
            itemAmountText.text = amount.ToString("N0");
            itemAmountText.color = sufficientColor;
        }
    }

    public void SetRewardData(Sprite icon, string itemName, int amount, int itemId = 0)
    {
        SetRewardData(icon, amount, itemId);

        if (itemAmountText != null)
        {
            itemAmountText.gameObject.SetActive(true);
        }

        if (itemNameText != null)
        {
            bool hasName = !string.IsNullOrEmpty(itemName);
            itemNameText.gameObject.SetActive(hasName);
            if (hasName)
            {
                LocalizedText.ApplyFont(itemNameText);
                itemNameText.text = itemName;
            }
        }
    }

    public void SetIconOnlyData(Sprite icon, int itemId = 0)
    {
        ConfigureInfoButtons(itemId, 0);
        ApplyRarityByItemId(itemId);

        if (itemIcon != null)
        {
            itemIcon.sprite = icon;
            itemIcon.enabled = icon != null;
        }

        if (itemNameText != null)
        {
            itemNameText.gameObject.SetActive(false);
        }

        if (itemAmountText != null)
        {
            itemAmountText.gameObject.SetActive(false);
        }
    }

    public void SetEnemyIconData(Sprite icon, int enemyId)
    {
        ConfigureInfoButtons(0, enemyId);
        ApplyRarityByItemId(0);

        if (itemIcon != null)
        {
            itemIcon.sprite = icon;
            itemIcon.enabled = icon != null;
        }

        if (itemNameText != null)
        {
            itemNameText.gameObject.SetActive(false);
        }

        if (itemAmountText != null)
        {
            itemAmountText.gameObject.SetActive(false);
        }
    }
}
