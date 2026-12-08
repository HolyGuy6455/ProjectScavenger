/// <summary>
/// 스테이지·콘텐츠 등의 공통 해금 조건 유형입니다.
/// </summary>
public enum UnlockConditionType
{
    None = 0,
    Locked = 1,
    StoryRead = 2,
    PlayerLevel = 3,
    StageClear = 4
}

/// <summary>
/// 마스터 데이터 및 UI에서 공통으로 사용하는 해금 조건 값입니다.
/// </summary>
public readonly struct UnlockCondition
{
    public readonly UnlockConditionType Type;
    public readonly int Target;
    public readonly int Value;

    public UnlockCondition(UnlockConditionType type, int target = 0, int value = 0)
    {
        Type = type;
        Target = target;
        Value = value;
    }
}
