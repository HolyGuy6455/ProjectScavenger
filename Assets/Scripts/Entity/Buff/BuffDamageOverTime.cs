using UnityEngine;

/// <summary>
/// 출혈·화상 등 tickInterval 주기로 지속 피해를 입히는 DoT 버프입니다.
/// </summary>
public class BuffDamageOverTime : Buff
{
    private float timeSinceLastTick = 0f;

    public BuffDamageOverTime(BuffData data) : base(data)
    {
    }

    public override void OnTick(GameObject target, float dt)
    {
        if (tickInterval <= 0f || target == null) return;

        timeSinceLastTick += dt;

        Health health = target.GetComponent<Health>();
        while (timeSinceLastTick > 0f && timeSinceLastTick + 0.0001f >= tickInterval)
        {
            timeSinceLastTick = Mathf.Max(0f, timeSinceLastTick - tickInterval);
            float damageAmount = Mathf.Abs(value);
            if (health != null && !health.IsDead && damageAmount > 0f)
            {
                health.TakeDamage(new DamageInfo(damageAmount, hitPoint: target.transform.position));
            }
        }
    }
}
