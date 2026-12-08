using UnityEngine;

/// <summary>
/// 감독관의 근접 블레이드 베기 스킬입니다.
/// 짧은 쿨타임과 높은 피해량으로 근접전을 허용한 플레이어에게 강한 위협을 줍니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class ProctorSlashSkill : EnemySkill
{
    public override string SkillId => "ProctorSlash";

    [Header("Slash Damage")]
    [SerializeField, Min(0f)] private float attackDamage = 35f;
    [SerializeField, Min(0.1f)] private float attackRadius = 1.6f;
    [SerializeField] private Vector3 attackOffset = new Vector3(0f, 0.5f, 1.0f);
    [SerializeField] private LayerMask targetLayer = ~0;

    [Header("Timing & Lunge")]
    [SerializeField, Min(0.05f)] private float windupTime = 0.26f;
    [SerializeField, Min(0f)] private float recoveryTime = 0.30f;
    [SerializeField, Min(0f)] private float lungeSpeed = 3.2f;
    [SerializeField, Min(0f)] private float lungeDuration = 0.14f;

    [Header("Knockback & Animation")]
    [SerializeField, Min(0f)] private float knockbackSpeed = 4.5f;
    [SerializeField, Min(0f)] private float knockbackDuration = 0.12f;
    [SerializeField] private string slashStateName = "Base Layer.Slash";

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;

    private Vector3 _slashDir;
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
        _slashDir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
        _slashDir.y = 0f;
        if (_slashDir.sqrMagnitude < 0.001f) _slashDir = Vector3.forward;
        _slashDir.Normalize();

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
        _movement.SetLookAtPosition(transform.position + _slashDir * 2f);
        if (_body != null) _body.rotation = Quaternion.LookRotation(_slashDir);

        if (!_lungeStopped)
            _movement.MoveInDirection(_slashDir, lungeSpeed);

        if (_enemyAnimator != null && !string.IsNullOrEmpty(slashStateName))
            _enemyAnimator.PlaySkillAnimation(slashStateName);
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
                Vector3 pushDir = _slashDir + (toHit.sqrMagnitude > 0.0001f ? toHit.normalized * 0.35f : Vector3.zero);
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
