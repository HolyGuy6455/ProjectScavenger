using UnityEngine;

/// <summary>
/// 감독관의 4방향 기동 대쉬 스킬입니다.
/// ProctorBulletSensor의 총알 위협도에 따라 전방(근접 강제), 측면(위치 이탈), 후방(화력 회피) 대쉬를 선택합니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class ProctorDashSkill : EnemySkill
{
    public override string SkillId => "ProctorDash";

    [Header("Dash Timing & Distance")]
    [SerializeField, Min(0.5f)] private float dashDistance = 3.2f;
    [SerializeField, Min(0.05f)] private float dashDuration = 0.28f;
    [SerializeField, Min(0f)] private float recoveryTime = 0.12f;

    [Header("Forward Dash Range")]
    [SerializeField, Min(0f)] private float forwardDashMinRange = 2.5f;
    [SerializeField, Min(0.5f)] private float forwardDashMaxRange = 12.0f;
    [SerializeField, Min(0.5f)] private float forwardStopBuffer = 1.5f;

    [Header("Wall Clearance")]
    [SerializeField, Min(0.1f)] private float minClearanceDistance = 0.8f;
    [SerializeField, Min(0.1f)] private float wallCheckRadius = 0.35f;
    [SerializeField, Min(0f)] private float wallCheckHeightOffset = 0.5f;
    [SerializeField] private LayerMask obstacleMask = 257;

    [Header("Animations")]
    [SerializeField] private string dashForwardStateName = "Base Layer.Dash_F";
    [SerializeField] private string dashBackStateName = "Base Layer.Dash_B";
    [SerializeField] private string dashLeftStateName = "Base Layer.Dash_L";
    [SerializeField] private string dashRightStateName = "Base Layer.Dash_R";

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private ProctorBulletSensor _bulletSensor;

    private GameObject _targetObj;
    private Vector3 _fallbackTargetPos;
    private Vector3 _dashDir;
    private float _dashSpeed;
    private float _dashEndTime;
    private float _recoveryEndTime;
    private bool _isRecovering;
    private bool _preferRight = true;
    private bool _movementWasEnabled;
    private bool _syncMovementAndFacingWasEnabled;

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _health = GetComponent<Health>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
        _bulletSensor = GetComponent<ProctorBulletSensor>();
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_movement == null || !_movement.enabled) return;

        Vector3 lookTarget = targetObj != null ? targetObj.transform.position : targetPos;
        Vector3 toTarget = lookTarget - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        if (dist < 0.01f) return;

        Vector3 toTargetDir = toTarget / dist;
        ProctorDashMode mode = _bulletSensor != null ? _bulletSensor.EvaluateDashMode() : ProctorDashMode.Forward;

        if (mode == ProctorDashMode.Forward && (dist < forwardDashMinRange || dist > forwardDashMaxRange))
            return;

        if (!TrySelectDashDirection(mode, toTargetDir, dist, out Vector3 chosenDir, out float desiredDist, out string stateName))
            return;

        float clearance = MeasureClearance(chosenDir, desiredDist);
        if (clearance < minClearanceDistance) return;

        float actualDist = Mathf.Min(desiredDist, clearance);
        _targetObj = targetObj;
        _fallbackTargetPos = lookTarget;
        _dashDir = chosenDir;
        _dashSpeed = actualDist / Mathf.Max(0.05f, dashDuration);

        IsExecuting = true;
        _isRecovering = false;
        _dashEndTime = Time.time + dashDuration;
        _recoveryEndTime = _dashEndTime + recoveryTime;

        _movementWasEnabled = _movement.enabled;
        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;
        _movement.SyncMovementAndFacing = false;
        _movement.SetLookAtPosition(lookTarget);
        if (_body != null) _body.rotation = Quaternion.LookRotation(toTargetDir);

        _movement.MoveInDirection(_dashDir, _dashSpeed);
        if (_enemyAnimator != null && !string.IsNullOrEmpty(stateName))
            _enemyAnimator.PlaySkillAnimation(stateName);
    }

    private bool TrySelectDashDirection(
        ProctorDashMode mode,
        Vector3 toTargetDir,
        float targetDist,
        out Vector3 chosenDir,
        out float desiredDist,
        out string stateName)
    {
        desiredDist = dashDistance;

        switch (mode)
        {
            case ProctorDashMode.Forward:
                chosenDir = toTargetDir;
                desiredDist = Mathf.Min(dashDistance, Mathf.Max(0f, targetDist - forwardStopBuffer));
                stateName = dashForwardStateName;
                return desiredDist >= minClearanceDistance;

            case ProctorDashMode.Back:
                chosenDir = -toTargetDir;
                stateName = dashBackStateName;
                return true;

            case ProctorDashMode.Side:
            default:
                Vector3 right = Vector3.Cross(Vector3.up, toTargetDir).normalized;
                Vector3 left = -right;
                float rightClear = MeasureClearance(right, dashDistance);
                float leftClear = MeasureClearance(left, dashDistance);

                bool pickRight;
                if (Mathf.Abs(rightClear - leftClear) > 0.35f)
                    pickRight = rightClear > leftClear;
                else
                {
                    pickRight = _preferRight;
                    _preferRight = !_preferRight;
                }

                chosenDir = pickRight ? right : left;
                stateName = pickRight ? dashRightStateName : dashLeftStateName;
                return true;
        }
    }

    private float MeasureClearance(Vector3 dir, float maxDistance)
    {
        Vector3 origin = transform.position + Vector3.up * wallCheckHeightOffset;
        if (Physics.SphereCast(origin, wallCheckRadius, dir, out RaycastHit hit, maxDistance, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            return Mathf.Max(0f, hit.distance - 0.1f);
        }
        return maxDistance;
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

        Vector3 lookTarget = _targetObj != null ? _targetObj.transform.position : _fallbackTargetPos;
        if (_movement != null) _movement.SetLookAtPosition(lookTarget);

        if (!_isRecovering && Time.time >= _dashEndTime)
        {
            _isRecovering = true;
            StopMovement();
        }

        if (Time.time >= _recoveryEndTime)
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
            _movement.enabled = _movementWasEnabled;
        }
        _targetObj = null;
        _isRecovering = false;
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
}
