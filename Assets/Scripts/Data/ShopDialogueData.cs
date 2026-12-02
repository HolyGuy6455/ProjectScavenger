using System.Collections.Generic;

public enum ShopDialogueType
{
    Enter = 0,
    Idle = 1,
    Touch = 2,
    TouchSpam = 3,
    SelectBuyTab = 4,
    SelectSellTab = 5,
    BuyComplete = 6,
    SellComplete = 7
}

[System.Serializable]
public class ShopDialogueData : IData
{
    public int id;
    public ShopDialogueType type;
    public string textKey;
    public string expression;

    public int GetId() => id;

    public string GetLocalizedText()
    {
        return string.IsNullOrEmpty(textKey) ? string.Empty : LocalizationManager.Get(textKey);
    }
}

[System.Serializable]
public class ShopDialogueDataList : IDataList<ShopDialogueData>
{
    public List<ShopDialogueData> dialogues = new List<ShopDialogueData>();

    public List<ShopDialogueData> GetList() => dialogues;
}
