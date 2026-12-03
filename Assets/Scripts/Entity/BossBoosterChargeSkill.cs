using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 목표 방향을 고정한 뒤 부스터로 고속 돌진하고, 벽/기둥이나 최대 시간 도달 시 급제동하는 보스 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement), typeof(EnemyAnimator))]
public class BossBoosterChargeSkill : EnemySkill
{
    public enum ChargePhase { Idle, Preparing, Charging, Recovering }

    public override string SkillId => "BoosterCharge";
    public ChargePhase CurrentPhase { get; private set; }

    [Header("Charge Settings")]
    [Min(0f)] public float preparationTime = 0.87f;
    [SerializeField, Min(1f)] private float prepareTurnSpeedDeg = 240f;
    [Min(1f)] public float chargeSpeed = 15f;
    [Min(0.1f)] public float maxChargeTime = 1.2f;
    [Min(0.2f)] public float recoveryTime = 1.40f;
    [Min(0f)] public float brakeSlideDuration = 0.35f;

    [Header("Animations")]
    [SerializeField] private string prepareStateName = "Base Layer.Boss_Booster_Start";
    [SerializeField] private string chargeStateName = "Base Layer.Boss_Booster_Loop";
    [SerializeField] private string recoverStateName = "Base Layer.Boss_Booster_End";

    [Header("Attack & Knockback")]
    public float attackDamage = 35f;
    public float attackRadius = 2.0f;
    public Vector3 attackOffset = new Vector3(0f, 1.3f, 1.6f);
    public float knockbackSpeed = 13f;
    [Min(0f)] public float knockbackDuration = 0.26f;
    public LayerMask targetLayer = ~0;

    [Header("Obstacle Stop")]
    [SerializeField, Min(0.2f)] private float obstacleCheckRadius = 1.35f;
    [SerializeField, Min(0.2f)] private float obstacleStopDistance = 1.15f;
    [SerializeField] private float obstacleCheckHeight = 1.5f;
    [SerializeField] private LayerMask obstacleLayer = Physics.DefaultRaycastLayers;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private BossSkillVfxBridge _vfxBridge;

    private Vector3 _chargeDirection;
    private float _phaseEndTime;
    private float _brakeSlideStartTime;
    private float _brakeSlideEndTime;
    private bool _isSlidingBrake;
    private bool _movementWasEnabled;
    private bool _syncMovementAndFacingWasEnabled;
    private readonly HashSet<Health> _hitTargets = new HashSet<Health>();

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _health = GetComponent<Health>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
        _vfxBridge = GetComponent<BossSkillVfxBridge>();
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_movement == null || !_movement.enabled) return;

        Vector3 aimPos = targetObj != null ? targetObj.transform.position : targetPos;
        _chargeDirection = aimPos - transform.position;
        _chargeDirection.y = 0f;
        if (_chargeDirection.sqrMagnitude < 0.01f)
        {
            _chargeDirection = transform.forward;
            _chargeDirection.y = 0f;
        }
        _chargeDirection = _chargeDirection.sqrMagnitude > 0.001f
            ? _chargeDirection.normalized
            : Vector3.forward;

        IsExecuting = true;
        _hitTargets.Clear();
        _isSlidingBrake = false;
        _movementWasEnabled = _movement.enabled;
        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;

        StopMovementSafe();
        _movement.enabled = false;

        CurrentPhase = ChargePhase.Preparing;
        _phaseEndTime = Time.time + Mathf.Max(0f, preparationTime);
        _enemyAnimator?.PlaySkillAnimation(prepareStateName);
        _vfxBridge?.PlayBoosterPrepEffect();
    }

    private void Update()
    {
        if (!IsExecuting) return;
        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        if (CurrentPhase == ChargePhase.Preparing)
        {
            RotateTowardChargeDirection(prepareTurnSpeedDeg * Time.deltaTime);
        }

        if (CurrentPhase == ChargePhase.Recovering && _isSlidingBrake)
        {
            if (Time.time >= _brakeSlideEndTime)
            {
                _isSlidingBrake = false;
                StopMovementSafe();
                _movement.enabled = false;
            }
            else
            {
                float denom = Mathf.Max(0.01f, _brakeSlideEndTime - _brakeSlideStartTime);
                float t = Mathf.Clamp01((Time.time - _brakeSlideStartTime) / denom);
                float speed = Mathf.Lerp(chargeSpeed, 0f, t);
                _movement.MoveInDirection(_chargeDirection, speed);
            }
        }

        if (Time.time < _phaseEndTime) return;

        switch (CurrentPhase)
        {
            case ChargePhase.Preparing:
                BeginCharging();
                break;

            case ChargePhase.Charging:
                PerformChargeHit();
                BeginRecovery(hitObstacle: false);
                break;

            case ChargePhase.Recovering:
                CancelSkill();
                break;
        }
    }

    private void FixedUpdate()
    {
        if (!IsExecuting || CurrentPhase != ChargePhase.Charging) return;
        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        if (IsBlockedByObstacle())
        {
            BeginRecovery(hitObstacle: true);
            return;
        }

        PerformChargeHit();
    }

    private void BeginCharging()
    {
        if (maxChargeTime <= 0f)
        {
            BeginRecovery(hitObstacle: false);
            return;
        }

        _movement.SyncMovementAndFacing = true;
        _movement.enabled = true;
        if (_body != null) _body.rotation = Quaternion.LookRotation(_chargeDirection);
        else transform.rotation = Quaternion.LookRotation(_chargeDirection);
        _movement.MoveInDirection(_chargeDirection, chargeSpeed);

        CurrentPhase = ChargePhase.Charging;
        _phaseEndTime = Time.time + maxChargeTime;

        _enemyAnimator?.PlaySkillAnimation(chargeStateName);
        _vfxBridge?.SetBoosterThrustersActive(true);
        PerformChargeHit();
    }

    private void BeginRecovery(bool hitObstacle)
    {
        _vfxBridge?.SetBoosterThrustersActive(false, playBrakeSound: true, hitObstacle: hitObstacle);

        CurrentPhase = ChargePhase.Recovering;
        _phaseEndTime = Time.time + Mathf.Max(0.1f, recoveryTime);
        _enemyAnimator?.PlaySkillAnimation(recoverStateName);

        if (hitObstacle || brakeSlideDuration <= 0f)
        {
            _isSlidingBrake = false;
            StopMovementSafe();
            _movement.enabled = false;
        }
        else
        {
            _isSlidingBrake = true;
            _brakeSlideStartTime = Time.time;
            _brakeSlideEndTime = Time.time + brakeSlideDuration;
        }
    }

    private bool IsBlockedByObstacle()
    {
        Vector3 origin = _body.position + Vector3.up * obstacleCheckHeight;
        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            obstacleCheckRadius,
            _chargeDirection,
            obstacleStopDistance,
            obstacleLayer,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform)) continue;
            if (col.CompareTag("Player") || col.GetComponentInParent<PlayerController>() != null) continue;
            if (col.GetComponentInParent<IDamageable>() != null) continue;
            return true;
        }

        return false;
    }

    private void PerformChargeHit()
    {
        Vector3 sphereCenter = _body.position + _body.rotation * attackOffset;
        Collider[] hitColliders = Physics.OverlapSphere(
            sphereCenter, attackRadius, targetLayer, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitColliders.Length; i++)
        {
            Collider hitCollider = hitColliders[i];
            if (hitCollider == null) continue;

            Health targetHealth = hitCollider.GetComponentInParent<Health>();
            if (targetHealth == null || targetHealth == _health || targetHealth.IsDead) continue;
            if (!targetHealth.CompareTag("Player")
                && targetHealth.GetComponentInParent<PlayerController>() == null) continue;
            if (!_hitTargets.Add(targetHealth)) continue;

            Vector3 hitPoint = hitCollider.ClosestPoint(sphereCenter);
            Vector3 hitNormal = (hitPoint - sphereCenter).normalized;
            targetHealth.TakeDamage(new DamageInfo(attackDamage, gameObject, hitPoint, hitNormal));

            Vector3 outward = targetHealth.transform.position - _body.position;
            outward.y = 0f;
            Vector3 pushDir = _chargeDirection + (outward.sqrMagnitude > 0.0001f ? outward.normalized * 0.65f : Vector3.zero);
            ApplyKnockbackToTarget(targetHealth, pushDir, knockbackSpeed, knockbackDuration);
        }
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        _vfxBridge?.SetBoosterThrustersActive(false, playBrakeSound: false);
        _isSlidingBrake = false;
        StopMovementSafe();

        if (_movement != null)
        {
            _movement.SyncMovementAndFacing = _syncMovementAndFacingWasEnabled;
            _movement.enabled = _movementWasEnabled;
        }

        _hitTargets.Clear();
        CurrentPhase = ChargePhase.Idle;
        IsExecuting = false;
        _enemyAnimator?.EndSkillAnimation();
    }

    private void RotateTowardChargeDirection(float maxDegreesDelta)
    {
        if (_chargeDirection.sqrMagnitude < 0.001f) return;
        Quaternion targetRot = Quaternion.LookRotation(_chargeDirection);
        if (_body != null)
            _body.rotation = Quaternion.RotateTowards(_body.rotation, targetRot, maxDegreesDelta);
        else
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, maxDegreesDelta);
    }

    private void StopMovementSafe()
    {
        if (_movement == null) return;

        if (_body != null && _body.isKinematic)
            _movement.MoveInDirection(Vector3.zero, 0f);
        else
            _movement.Stop();
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead;
    }

    private void OnDisable()
    {
        CancelSkill();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.45f, 0f, 0.45f);
        Vector3 sphereCenter = transform.position + transform.rotation * attackOffset;
        Gizmos.DrawWireSphere(sphereCenter, attackRadius);
    }
}
