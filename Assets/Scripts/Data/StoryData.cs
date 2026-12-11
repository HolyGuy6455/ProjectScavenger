using System.Collections.Generic;

[System.Serializable]
public class StoryUnlockCost
{
    public string Type;
    public int Id;
    public int Count;
}

[System.Serializable]
public class StoryData : IData
{
    public int id;
    public int chapterId;
    public int episodeIndex;
    public string scriptId;

    public string title;
    public string subtitle;
    public string summary;
    public string excerpt;
    public string excerptSource;

    public bool isComingSoon;
    public int preStoryId;
    public int requiredStageId;
    public StoryUnlockCost[] unlockCosts;

    public QuestReward[] rewards;

    public bool HasAnyUnlockCondition =>
        isComingSoon || preStoryId > 0 || requiredStageId > 0 || (unlockCosts != null && unlockCosts.Length > 0);

    public int GetId() => id;

    public string GetLocalizedTitle() => LocalizationManager.Get(title);
    public string GetLocalizedSubtitle() => LocalizationManager.Get(subtitle);
    public string GetLocalizedSummary() => LocalizationManager.Get(summary);
    public string GetLocalizedExcerpt() => LocalizationManager.Get(excerpt);
    public string GetLocalizedExcerptSource() => LocalizationManager.Get(excerptSource);
}

[System.Serializable]
public class StoryDataList : IDataList<StoryData>
{
    public List<StoryData> stories = new List<StoryData>();

    public List<StoryData> GetList() => stories;
}
