using Scavenger.Story;

/// <summary>
/// 클라이언트 측 캐시된 유저 상태(스토리 열람, 계정 레벨, 스테이지 클리어)로 <see cref="UnlockCondition"/>을 판정합니다.
/// </summary>
public static class UnlockConditionEvaluator
{
    private const string LockedStageToastKey = "UI_TOAST_STAGE_LOCKED";
    private const string UnlockStoryNamedKey = "UI_TOAST_UNLOCK_STORY_NAMED";
    private const string UnlockStoryDefaultKey = "UI_TOAST_UNLOCK_STORY_DEFAULT";
    private const string UnlockPlayerLevelKey = "UI_TOAST_UNLOCK_PLAYER_LEVEL";
    private const string UnlockStageNamedKey = "UI_TOAST_UNLOCK_STAGE_NAMED";
    private const string UnlockStageDefaultKey = "UI_TOAST_UNLOCK_STAGE_DEFAULT";

    private const string DefaultLockedStageToastMessage = "아직 개방되지 않은 구역입니다.";

    public static bool IsSatisfied(UnlockCondition condition)
    {
        switch (condition.Type)
        {
            case UnlockConditionType.None:
                return true;
            case UnlockConditionType.Locked:
                return false;
            case UnlockConditionType.StoryRead:
                return condition.Target > 0
                    && StoryProgressManager.Instance != null
                    && StoryProgressManager.Instance.IsRead(condition.Target);
            case UnlockConditionType.PlayerLevel:
                return UserDataManager.Instance?.MyProfile != null
                    && UserDataManager.Instance.MyProfile.level >= condition.Value;
            case UnlockConditionType.StageClear:
                return condition.Target > 0
                    && UserDataManager.Instance != null
                    && UserDataManager.Instance.IsStageCleared(condition.Target);
            default:
                return false;
        }
    }

    public static string GetLockedMessage(UnlockCondition condition)
    {
        switch (condition.Type)
        {
            case UnlockConditionType.StoryRead:
            {
                string title = DataManager.Instance?.GetData<StoryData>("Story", condition.Target)?.GetLocalizedTitle();
                if (!string.IsNullOrEmpty(title))
                {
                    return FormatLocalized(UnlockStoryNamedKey, "'{0}' 스토리를 먼저 감상해야 합니다.", title);
                }
                return GetLocalized(UnlockStoryDefaultKey, "선행 스토리를 먼저 감상해야 합니다.");
            }
            case UnlockConditionType.PlayerLevel:
                return FormatLocalized(UnlockPlayerLevelKey, "계정 레벨 {0} 달성 시 개방됩니다.", condition.Value);
            case UnlockConditionType.StageClear:
            {
                string name = DataManager.Instance?.GetData<StageData>("Stage", condition.Target)?.GetLocalizedName();
                if (!string.IsNullOrEmpty(name))
                {
                    return FormatLocalized(UnlockStageNamedKey, "'{0}' 구역을 먼저 클리어해야 합니다.", name);
                }
                return GetLocalized(UnlockStageDefaultKey, "선행 구역을 먼저 클리어해야 합니다.");
            }
            case UnlockConditionType.Locked:
            default:
                return GetLocalized(LockedStageToastKey, DefaultLockedStageToastMessage);
        }
    }

    private static string GetLocalized(string key, string fallback)
    {
        return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
    }

    private static string FormatLocalized(string key, string fallbackFormat, object arg)
    {
        string format = GetLocalized(key, fallbackFormat);
        return string.Format(format, arg);
    }
}
