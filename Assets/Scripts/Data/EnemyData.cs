using UnityEngine;
using System.Collections.Generic;

[System.Serializable]
public class EnemyData : IData
{
    public int id;
    public string name;
    public string desc;
    public string icon;
    public int hp;
    public int lootTable;
    public string prefabName;
    public int ammoId; // 0이면 사격 무기 없음
    public string[] tags;

    public bool HasTag(string tag)
    {
        if (tags == null || string.IsNullOrWhiteSpace(tag)) return false;
        string target = tag.Trim();
        for (int i = 0; i < tags.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(tags[i])
                && string.Equals(tags[i].Trim(), target, System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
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
        return string.IsNullOrEmpty(desc) ? string.Empty : LocalizationManager.Get(desc);
    }

    public string GetLocalizedCategoryText()
    {
        string roleText = HasTag("Boss")
            ? LocalizationManager.Get("UI_ENEMY_TAG_BOSS")
            : LocalizationManager.Get("UI_ENEMY_TAG_NORMAL");

        string typeText = HasTag("Mechanical")
            ? LocalizationManager.Get("UI_ENEMY_TAG_MECHANICAL")
            : (HasTag("Biological") ? LocalizationManager.Get("UI_ENEMY_TAG_BIOLOGICAL") : string.Empty);

        return string.IsNullOrEmpty(typeText) ? roleText : $"{roleText} · {typeText}";
    }
}

[System.Serializable]
public class EnemyDataList : IDataList<EnemyData>
{
    public List<EnemyData> enemies = new List<EnemyData>();

    public List<EnemyData> GetList()
    {
        return enemies;
    }
}
