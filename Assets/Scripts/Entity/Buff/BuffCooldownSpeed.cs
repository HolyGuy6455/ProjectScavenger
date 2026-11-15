/// <summary>스킬 쿨타임 회복 속도를 배율(value)만큼 가속하는 버프입니다.</summary>
public class BuffCooldownSpeed : Buff
{
    public BuffCooldownSpeed(BuffData data) : base(data)
    {
    }

    public override float GetAdditionalCooldownSpeedMultiplier()
    {
        // 데이터 테이블의 value=2는 총 2배 속도(기본 1 + 추가 1)를 의미합니다.
        return value > 0f ? value - 1f : 0f;
    }
}
