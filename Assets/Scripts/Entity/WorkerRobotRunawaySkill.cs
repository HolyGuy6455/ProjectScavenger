using UnityEngine;

/// <summary>
/// 일꾼 로봇 전용 도주 스킬입니다. Runaway 애니메이션을 재생하며 목표 도주 지점으로 빠르게 달아납니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class WorkerRobotRunawaySkill : EnemySkill
{
    public override string SkillId => "WorkerRunaway";
    public override bool AllowMovementAnimation => false;

    [Header("Runaway Settings")]
    [SerializeField, Min(0.5f)] private float runawaySpeed = 4.2f;
    [SerializeField, Min(0.2f)] private float maxDuration = 3.5f;
    [SerializeField, Min(0.05f)] private float arrivalDistance = 0.4f;
    [SerializeField, Min(1f)] private float fallbackFleeDistance = 6.0f;
    [SerializeField] private string runawayStateName = "Base Layer.Runaway";

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;

    private Vector3 _destination;
    private float _endTime;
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

        _destination = ResolveDestination(targetObj, targetPos);
        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;
        _movement.SyncMovementAndFacing = true;

        if (!_movement.SmartMoveTo(_destination, runawaySpeed))
        {
            _movement.DumbMoveTo(_destination, runawaySpeed);
        }

        IsExecuting = true;
        _endTime = Time.time + maxDuration;

        if (_enemyAnimator != null && !string.IsNullOrEmpty(runawayStateName))
        {
            _enemyAnimator.PlaySkillAnimation(runawayStateName);
        }
    }

    private Vector3 ResolveDestination(GameObject targetObj, Vector3 targetPos)
    {
        Vector3 myPos = transform.position;
        Vector3 toTarget = targetPos - myPos;
        toTarget.y = 0f;
        if (targetPos != Vector3.zero && toTarget.sqrMagnitude > 0.2f * 0.2f)
        {
            return targetPos;
        }

        Vector3 fleeDir;
        if (targetObj != null)
        {
            fleeDir = myPos - targetObj.transform.position;
            fleeDir.y = 0f;
        }
        else
        {
            fleeDir = transform.forward;
            fleeDir.y = 0f;
        }

        if (fleeDir.sqrMagnitude < 0.001f) fleeDir = transform.forward;
        fleeDir.y = 0f;
        if (fleeDir.sqrMagnitude < 0.001f) fleeDir = Vector3.forward;

        return myPos + fleeDir.normalized * fallbackFleeDistance;
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead;
    }

    private void Update()
    {
        if (!IsExecuting) return;
        if (!CanExecute() || Time.time >= _endTime || !_movement.IsMoving)
        {
            CancelSkill();
            return;
        }

        Vector3 delta = _destination - transform.position;
        delta.y = 0f;
        if (delta.sqrMagnitude <= arrivalDistance * arrivalDistance)
        {
            CancelSkill();
        }
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        StopMovement();
        if (_movement != null)
        {
            _movement.SyncMovementAndFacing = _syncMovementAndFacingWasEnabled;
        }
        IsExecuting = false;

        if (_enemyAnimator != null)
            _enemyAnimator.EndSkillAnimation();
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
}
