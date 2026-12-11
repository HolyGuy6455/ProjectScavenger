using System.Collections.Generic;
using UnityEngine;

public enum QuantityShowType
{
    None = 0,
    Integer = 1,
    Fraction = 2
}

public enum ItemCategory
{
    All = 0,
    Important = 1, // 중요
    Food = 2,      // 음식
    Tool = 3,      // 도구
    Consumable = 4 // 소모품
}

public enum ItemRarity
{
    Common = 1,    // 일반 (색상 없음)
    Uncommon = 2,  // 고급 (파랑)
    Rare = 3,      // 희귀 (보라)
    Legendary = 4  // 전설 (노랑)
}

public enum ItemUseAnimType
{
    None = 0,
    Eat = 1,
    Drink = 2,
    Bandage = 3
}

[System.Serializable]
public class ItemData : IData
{
    public int id;
    public string name;
    public string Desc;
    public string effectDesc;
    public int useAnim;
    public int category;
    public string uiResource;
    public string[] tags;
    public int maxQuantity;
    public int[] func;
    public int[] value;
    public int quantityShowType;
    public int serverFunc;
    public int serverValue;
    // Numbered TSV columns (shortcut_1, shortcut_value_1, ...) keep matching array indices.
    public string[] shortcut;
    public string[] shortcut_value;
    public int rarity;
    public QuantityShowType QuantityShowType => (QuantityShowType)quantityShowType;
    public ItemCategory Category => (ItemCategory)category;
    public ItemRarity Rarity => rarity >= (int)ItemRarity.Common && rarity <= (int)ItemRarity.Legendary
        ? (ItemRarity)rarity
        : ItemRarity.Common;
    public ItemUseAnimType UseAnim
    {
        get
        {
            if (useAnim >= (int)ItemUseAnimType.Eat && useAnim <= (int)ItemUseAnimType.Bandage)
            {
                return (ItemUseAnimType)useAnim;
            }

            if (func != null)
            {
                for (int i = 0; i < func.Length; i++)
                {
                    if (func[i] == 1) return ItemUseAnimType.Drink;
                    if (func[i] == 2) return ItemUseAnimType.Eat;
                }
            }

            return ItemUseAnimType.None;
        }
    }

    public int GetId()
    {
        return id;
    }

    public string GetLocalizedName()
    {
        return LocalizationManager.Get(name);
    }

    public string GetLocalizedDesc()
    {
        return LocalizationManager.Get(Desc);
    }

    public string GetLocalizedEffectDesc()
    {
        if (!string.IsNullOrEmpty(effectDesc))
        {
            string localized = LocalizationManager.Get(effectDesc);
            if (!string.IsNullOrEmpty(localized) && localized != effectDesc)
            {
                return localized;
            }
        }
        return GetLocalizedDesc();
    }

    public bool HasInGameUsage()
    {
        if (func == null) return false;
        for (int i = 0; i < func.Length; i++)
        {
            if (func[i] != 0) return true;
        }
        return false;
    }

    public static string GetLocalizedCategoryName(ItemCategory category)
    {
        return category switch
        {
            ItemCategory.All => LocalizationManager.Get("UI_ITEM_CATEGORY_ALL"),
            ItemCategory.Important => LocalizationManager.Get("UI_ITEM_CATEGORY_IMPORTANT"),
            ItemCategory.Food => LocalizationManager.Get("UI_ITEM_CATEGORY_FOOD"),
            ItemCategory.Tool => LocalizationManager.Get("UI_ITEM_CATEGORY_TOOL"),
            ItemCategory.Consumable => LocalizationManager.Get("UI_ITEM_CATEGORY_CONSUMABLE"),
            _ => LocalizationManager.Get("UI_ITEM_CATEGORY_ETC")
        };
    }
}

[System.Serializable]
public class ItemDataList : IDataList<ItemData>
{
    public List<ItemData> items = new List<ItemData>();

    public List<ItemData> GetList()
    {
        return items;
    }
}
