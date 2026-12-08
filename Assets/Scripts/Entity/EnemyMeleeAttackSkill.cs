using UnityEngine;

/// <summary>
/// 인스펙터에서 스킬 ID와 공격/애니메이션 파라미터를 설정하는 범용 근접 공격 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class EnemyMeleeAttackSkill : EnemySkill
{
    [SerializeField] private string skillId = "MeleeAttack";

    public override string SkillId => skillId;

    [Header("Melee Damage")]
    [SerializeField, Min(0f)] private float attackDamage = 15f;
    [SerializeField, Min(0.1f)] private float attackRadius = 1.15f;
    [SerializeField] private Vector3 attackOffset = new Vector3(0f, 0.45f, 0.85f);
    [SerializeField] private LayerMask targetLayer = ~0;

    [Header("Timing & Lunge")]
    [SerializeField, Min(0.01f)] private float windupTime = 0.53f;
    [SerializeField, Min(0f)] private float recoveryTime = 0.54f;
    [SerializeField, Min(0f)] private float lungeSpeed = 2.0f;
    [SerializeField, Min(0f)] private float lungeDuration = 0.16f;

    [Header("Knockback & Animation")]
    [SerializeField, Min(0f)] private float knockbackSpeed = 4.0f;
    [SerializeField, Min(0f)] private float knockbackDuration = 0.12f;
    [SerializeField] private string attackStateName = "Base Layer.Attack";

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;

    private Vector3 _attackDir;
    private float _lungeEndTime;
    private float _hitTime;
    private float _endTime;
    private bool _lungeStopped;
    private bool _hasDealtDamage;
    private bool _movementWasEnabled;
    private bool _syncMovementAndFacingWasEnabled;

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _health = GetComponent<Health>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_movement == null || !_movement.enabled) return;

        Vector3 aimPos = targetObj != null ? targetObj.transform.position : targetPos;
        Vector3 dir = aimPos - transform.position;
        dir.y = 0f;
        _attackDir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
        _attackDir.y = 0f;
        if (_attackDir.sqrMagnitude < 0.001f) _attackDir = Vector3.forward;
        _attackDir.Normalize();

        IsExecuting = true;
        _hasDealtDamage = false;
        _lungeStopped = lungeSpeed <= 0f || lungeDuration <= 0f;

        float now = Time.time;
        _lungeEndTime = now + lungeDuration;
        _hitTime = now + windupTime;
        _endTime = _hitTime + recoveryTime;

        _movementWasEnabled = _movement.enabled;
        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;
        StopMovement();
        _movement.SyncMovementAndFacing = false;
        _movement.SetLookAtPosition(transform.position + _attackDir * 2f);
        if (_body != null) _body.rotation = Quaternion.LookRotation(_attackDir);

        if (!_lungeStopped)
            _movement.MoveInDirection(_attackDir, lungeSpeed);

        if (_enemyAnimator != null && !string.IsNullOrEmpty(attackStateName))
            _enemyAnimator.PlaySkillAnimation(attackStateName);
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead;
    }

    private void Update()
    {
        if (!IsExecuting) return;
        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        float now = Time.time;
        if (!_lungeStopped && now >= _lungeEndTime)
        {
            _lungeStopped = true;
            StopMovement();
        }

        if (!_hasDealtDamage && now >= _hitTime)
        {
            _hasDealtDamage = true;
            PerformHitCheck();
        }

        if (now >= _endTime)
        {
            CancelSkill();
        }
    }

    private void PerformHitCheck()
    {
        Vector3 origin = _body != null ? _body.position : transform.position;
        Quaternion rot = _body != null ? _body.rotation : transform.rotation;
        Vector3 center = origin + rot * attackOffset;

        DealAreaDamageToPlayers(
            center,
            attackRadius,
            attackDamage,
            targetLayer,
            _health,
            (targetHealth, toHit) =>
            {
                Vector3 pushDir = _attackDir + (toHit.sqrMagnitude > 0.0001f ? toHit.normalized * 0.35f : Vector3.zero);
                ApplyKnockbackToTarget(targetHealth, pushDir, knockbackSpeed, knockbackDuration);
            });
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        StopMovement();
        if (_movement != null)
        {
            _movement.SyncMovementAndFacing = _syncMovementAndFacingWasEnabled;
            _movement.enabled = _movementWasEnabled;
        }
        IsExecuting = false;
        if (_enemyAnimator != null) _enemyAnimator.EndSkillAnimation();
    }

    private void StopMovement()
    {
        if (_movement == null) return;
        if (_body != null && _body.isKinematic)
            _movement.MoveInDirection(Vector3.zero, 0f);
        else
            _movement.Stop();
    }

    private void OnDisable()
    {
        CancelSkill();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.45f);
        Gizmos.DrawSphere(transform.position + transform.rotation * attackOffset, attackRadius);
    }
}
