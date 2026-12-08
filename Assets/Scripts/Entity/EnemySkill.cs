using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모든 몬스터 스킬의 기본이 되는 추상 클래스입니다.
/// </summary>
public abstract class EnemySkill : MonoBehaviour
{
    private static readonly HashSet<Health> SharedHitHealths = new HashSet<Health>();

    /// <summary>
    /// Behavior Tree에서 이 스킬을 찾을 때 사용할 고유 문자열 ID입니다.
    /// 자식 클래스에서 하드코딩으로 반환합니다. (예: return "Charge";)
    /// </summary>
    public abstract string SkillId { get; }

    /// <summary>
    /// 현재 스킬이 실행 중인지 여부를 나타냅니다.
    /// 이 값이 true인 동안 BT는 RUNNING 상태를 대기합니다.
    /// </summary>
    public bool IsExecuting { get; protected set; }

    /// <summary>
    /// true이면 스킬 실행 중에도 EnemyAnimator가 Base Layer 이동/대기 애니메이션을 갱신합니다.
    /// </summary>
    public virtual bool AllowMovementAnimation => false;

    /// <summary>
    /// true이면 비전투 연출 등 외부 자극(전투/도주)에 의해 즉시 중단될 수 있습니다.
    /// </summary>
    public virtual bool IsInterruptible => false;

    /// <summary>
    /// BT에서 스킬을 발동시킬 때 호출하는 진입점입니다.
    /// </summary>
    /// <param name="targetObj">타겟(주로 플레이어) 게임오브젝트. 타겟이 없을 수도 있습니다.</param>
    /// <param name="targetPos">스킬을 시전할 목표 좌표(예: 장판기 위치, 돌진 목표 지점). 지정되지 않으면 Vector3.zero일 수 있습니다.</param>
    public abstract void ExecuteSkill(GameObject targetObj, Vector3 targetPos);

    /// <summary>
    /// 그로기나 사망 등으로 실행 중인 스킬을 즉시 중단합니다.
    /// </summary>
    public virtual void CancelSkill() { }

    protected static Vector3 ProjectToGround(Vector3 position, float rayUp = 4f, float rayDistance = 12f)
    {
        Vector3 origin = position + Vector3.up * rayUp;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            position.y = hit.point.y;
        }
        return position;
    }

    protected int DealAreaDamageToPlayers(
        Vector3 center,
        float radius,
        float damage,
        LayerMask targetLayer,
        Health selfHealth,
        Action<Health, Vector3> onPlayerHit = null)
    {
        Collider[] hits = Physics.OverlapSphere(center, radius, targetLayer, QueryTriggerInteraction.Ignore);
        SharedHitHealths.Clear();
        int hitCount = 0;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null) continue;

            Health targetHealth = col.GetComponentInParent<Health>();
            if (targetHealth == null || targetHealth == selfHealth || targetHealth.IsDead) continue;
            if (!targetHealth.CompareTag("Player") && targetHealth.GetComponentInParent<PlayerController>() == null) continue;
            if (!SharedHitHealths.Add(targetHealth)) continue;

            Vector3 hitPoint = col.ClosestPoint(center);
            Vector3 toHit = hitPoint - center;
            Vector3 hitNormal = toHit.sqrMagnitude > 0.0001f ? toHit.normalized : Vector3.up;
            targetHealth.TakeDamage(new DamageInfo(damage, gameObject, hitPoint, hitNormal));
            onPlayerHit?.Invoke(targetHealth, toHit);
            hitCount++;
        }

        SharedHitHealths.Clear();
        return hitCount;
    }

    protected static void ApplyKnockbackToTarget(Health targetHealth, Vector3 direction, float speed, float duration)
    {
        if (targetHealth == null || speed <= 0f || duration <= 0f) return;

        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f) return;
        Vector3 normalizedDir = direction.normalized;

        PlayerController player = targetHealth.GetComponentInParent<PlayerController>();
        if (player != null)
        {
            player.ApplyKnockback(normalizedDir, speed, duration);
            return;
        }

        EntityMovement targetMovement = targetHealth.GetComponent<EntityMovement>();
        if (targetMovement != null)
        {
            targetMovement.ApplyKnockback(normalizedDir, speed, duration);
        }
    }
}
