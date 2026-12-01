using UnityEngine;

/// <summary>
/// 약점 부위 콜라이더에 부착되어 피해를 배율 적용 후 본체 Health로 전달하고,
/// 약점 피격 시 지정된 약점 렌더러만 밝게 점멸시키는 IDamageable 프록시입니다.
/// </summary>
public class WeakPointHitbox : MonoBehaviour, IDamageable
{
    [SerializeField] private Health targetHealth;
    [SerializeField] private HitFlashEffect weakPointFlash;
    [SerializeField, Min(1f)] private float damageMultiplier = 1.5f;

    public float DamageMultiplier => damageMultiplier;

    private void Awake()
    {
        if (targetHealth == null) targetHealth = GetComponentInParent<Health>();
        if (weakPointFlash == null) weakPointFlash = GetComponent<HitFlashEffect>();
    }

    private void OnEnable()
    {
        if (targetHealth != null)
        {
            targetHealth.OnDamageTaken += HandleTargetDamageTaken;
        }
    }

    private void OnDisable()
    {
        if (targetHealth != null)
        {
            targetHealth.OnDamageTaken -= HandleTargetDamageTaken;
        }
    }

    private void HandleTargetDamageTaken(DamageInfo info)
    {
        if (info.isWeakPoint && weakPointFlash != null)
        {
            weakPointFlash.TriggerFlash(info.hitNormal);
        }
    }

    public void TakeDamage(DamageInfo damageInfo)
    {
        if (targetHealth == null) targetHealth = GetComponentInParent<Health>();
        if (targetHealth == null || targetHealth.IsDead || damageInfo.amount <= 0f) return;

        damageInfo.amount *= damageMultiplier;
        damageInfo.isWeakPoint = true;
        targetHealth.TakeDamage(damageInfo);
    }
}
