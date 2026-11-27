using System.Collections.Generic;

public enum UserItemType
{
    None = 0,
    Gem = 1,
    Cash = 2,
    Ticket = 3,
    ProfilePic = 4
}

[System.Serializable]
public class UserCurrencyData : IData
{
    public int id;
    public UserItemType itemType;
    public string name;
    public int maxStack;
    public int linkedCharId;
    public string ui_resources;

    public int GetId()
    {
        return id;
    }

    public string GetLocalizedName()
    {
        return string.IsNullOrEmpty(name) ? string.Empty : LocalizationManager.Get(name);
    }
}

[System.Serializable]
public class UserCurrencyDataList : IDataList<UserCurrencyData>
{
    public List<UserCurrencyData> items = new List<UserCurrencyData>();

    public List<UserCurrencyData> GetList()
    {
        return items;
    }
}
