/// <summary>목마름 감소량을 일정 비율(value)만큼 경감하는 버프입니다.</summary>
public class BuffThirstReduction : Buff
{
    public BuffThirstReduction(BuffData data) : base(data)
    {
    }

    public override float GetThirstDrainReduction()
    {
        return value;
    }
}
