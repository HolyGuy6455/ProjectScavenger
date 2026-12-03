using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 왼팔로 지면을 강하게 내려찍어 전방 원형 범위에 광역 피해와 넉백을 주는 보스 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement), typeof(EnemyAnimator))]
public class BossLeftArmSlamSkill : EnemySkill
{
    public override string SkillId => "LeftArmSlam";

    [Header("Animation & Timing")]
    [SerializeField] private string slamStateName = "Base Layer.Boss_LeftArm_Slam";
    [SerializeField, Min(0f)] private float windupTrackDuration = 0.55f;
    [SerializeField, Min(0.1f)] private float impactDelay = 1.45f;
    [SerializeField, Min(0.2f)] private float totalDuration = 3.50f;
    [SerializeField, Min(0f)] private float turnSpeedDeg = 180f;

    [Header("Impact Area")]
    [SerializeField] private Vector3 impactLocalOffset = new Vector3(-1.1f, 0f, 2.8f);
    [SerializeField, Min(0.5f)] private float impactRadius = 3.6f;
    [SerializeField, Min(0f)] private float damage = 35f;
    [SerializeField, Min(0f)] private float knockbackSpeed = 9f;
    [SerializeField, Min(0f)] private float knockbackDuration = 0.22f;
    [SerializeField] private LayerMask targetLayer = ~0;

    [Header("VFX & Audio")]
    [SerializeField, Min(0.1f)] private float impactEffectScale = 1.35f;
    [SerializeField] private SoundKey impactSoundKey = SoundKey.BossRobotStomp;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private BossSkillVfxBridge _vfxBridge;

    private GameObject _targetObj;
    private Health _targetHealth;
    private Vector3 _fallbackTargetPos;
    private Vector3 _impactCenter;
    private float _elapsed;
    private bool _movementWasEnabled;
    private bool _telegraphShown;
    private bool _impactTriggered;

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

        if (!_enemyAnimator.PlaySkillAnimation(slamStateName))
        {
            Debug.LogWarning($"[BossLeftArmSlamSkill] 애니메이션 상태를 찾을 수 없습니다: {slamStateName}", this);
            return;
        }

        _targetObj = targetObj;
        _targetHealth = targetObj != null ? targetObj.GetComponentInParent<Health>() : null;
        _fallbackTargetPos = targetPos;
        _elapsed = 0f;
        _telegraphShown = false;
        _impactTriggered = false;

        _movementWasEnabled = _movement != null && _movement.enabled;
        if (_movement != null)
        {
            StopMovementSafe();
            _movement.enabled = false;
        }

        IsExecuting = true;
    }

    private void Update()
    {
        if (!IsExecuting) return;

        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        _elapsed += Time.deltaTime;

        if (!_telegraphShown && _elapsed < windupTrackDuration)
        {
            RotateTowardTarget(Time.deltaTime);
        }

        if (!_telegraphShown && _elapsed >= windupTrackDuration)
        {
            _telegraphShown = true;
            _impactCenter = ProjectToGround(transform.TransformPoint(impactLocalOffset));
            float telegraphDuration = Mathf.Max(0.1f, impactDelay - windupTrackDuration);
            _vfxBridge?.ShowCircleTelegraph(_impactCenter, impactRadius, telegraphDuration);
        }

        if (!_impactTriggered && _elapsed >= impactDelay)
        {
            _impactTriggered = true;
            if (!_telegraphShown)
            {
                _telegraphShown = true;
                _impactCenter = ProjectToGround(transform.TransformPoint(impactLocalOffset));
            }
            TriggerImpact();
        }

        if (_elapsed >= totalDuration)
        {
            FinishSkill(cancelled: false);
        }
    }

    private void TriggerImpact()
    {
        DealAreaDamageToPlayers(
            _impactCenter,
            impactRadius,
            damage,
            targetLayer,
            _health,
            ApplyKnockbackToTarget);

        _vfxBridge?.PlayImpactEffect(_impactCenter, impactEffectScale, impactSoundKey);
    }

    private void ApplyKnockbackToTarget(Health targetHealth, Vector3 toHit)
    {
        if (knockbackSpeed <= 0f || knockbackDuration <= 0f || targetHealth == null) return;

        Vector3 pushDir = targetHealth.transform.position - _impactCenter;
        pushDir.y = 0f;
        if (pushDir.sqrMagnitude < 0.0001f)
        {
            pushDir = new Vector3(toHit.x, 0f, toHit.z);
        }
        if (pushDir.sqrMagnitude < 0.0001f)
        {
            pushDir = transform.forward;
        }

        ApplyKnockbackToTarget(targetHealth, pushDir, knockbackSpeed, knockbackDuration);
    }

    private void RotateTowardTarget(float deltaTime)
    {
        Vector3 lookTarget = (_targetObj != null && (_targetHealth == null || !_targetHealth.IsDead))
            ? _targetObj.transform.position
            : _fallbackTargetPos;

        Vector3 flatDir = lookTarget - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.001f) return;

        Quaternion desired = Quaternion.LookRotation(flatDir.normalized);
        if (_body != null)
        {
            Quaternion next = Quaternion.RotateTowards(_body.rotation, desired, turnSpeedDeg * deltaTime);
            _body.MoveRotation(next);
        }
        else
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, turnSpeedDeg * deltaTime);
        }
    }

    public override void CancelSkill()
    {
        FinishSkill(cancelled: true);
    }

    private void FinishSkill(bool cancelled)
    {
        if (!IsExecuting) return;

        if (cancelled && !_impactTriggered)
        {
            _vfxBridge?.CancelCircleTelegraphs();
        }

        StopMovementSafe();
        if (_movement != null) _movement.enabled = _movementWasEnabled;
        _enemyAnimator?.EndSkillAnimation();

        _targetObj = null;
        _targetHealth = null;
        IsExecuting = false;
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
        Gizmos.color = new Color(1f, 0.35f, 0.1f, 0.45f);
        Vector3 center = transform.TransformPoint(impactLocalOffset);
        Gizmos.DrawWireSphere(center, impactRadius);
    }
}
