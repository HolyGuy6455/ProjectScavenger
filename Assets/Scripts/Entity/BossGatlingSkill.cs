using UnityEngine;

/// <summary>
/// 상체 레이어로 가틀링 총열을 회전·발사하면서 Base Layer 걷기 애니메이션으로 타겟을 천천히 추적하는 보스 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement), typeof(Shooter), typeof(EnemyAnimator))]
public class BossGatlingSkill : EnemySkill
{
    private enum GatlingPhase
    {
        Idle,
        SpinUp,
        Firing,
        SpinDown
    }

    public override string SkillId => "Gatling";
    public override bool AllowMovementAnimation => true;

    [Header("Animation & Timing")]
    [SerializeField] private string gatlingStartStateName = "UpperBody Layer.Boss_Gatling_Start";
    [SerializeField] private string gatlingEndStateName = "UpperBody Layer.Boss_Gatling_End";
    [SerializeField, Min(0.05f)] private float spinUpDuration = 0.57f;
    [SerializeField, Min(0.2f)] private float fireDuration = 3.5f;
    [SerializeField, Min(0.05f)] private float spinDownDuration = 0.47f;

    [Header("Movement & Aiming")]
    [SerializeField, Min(0f)] private float walkSpeed = 1.1f;
    [SerializeField, Min(0f)] private float minKeepDistance = 4.5f;
    [SerializeField, Min(0.05f)] private float pathRefreshInterval = 0.3f;
    [SerializeField] private float aimHeightOffset = 1.0f;
    [SerializeField, Min(1f)] private float aimTrackSpeedDeg = 90f;

    [Header("Weapon Fallback")]
    [SerializeField] private int fallbackAmmoId = 7;
    [SerializeField] private bool autoRefillWhenEmpty = true;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Shooter _shooter;
    private EnemyAnimator _enemyAnimator;
    private Health _health;
    private BossSkillVfxBridge _vfxBridge;

    private GatlingPhase _phase;
    private GameObject _targetObj;
    private Health _targetHealth;
    private Vector3 _lastTargetPos;
    private Vector3 _currentAimDir;
    private float _phaseEndTime;
    private float _nextPathRefreshTime;
    private bool _syncFacingWasEnabled;

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _shooter = GetComponent<Shooter>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
        _health = GetComponent<Health>();
        _vfxBridge = GetComponent<BossSkillVfxBridge>();

        if (_shooter != null) _shooter.Target = BulletTarget.Player;
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_shooter.IsReloading || !TryEnsureAmmoReady()) return;

        if (!_enemyAnimator.PlayUpperBodyAnimation(gatlingStartStateName))
        {
            Debug.LogWarning($"[BossGatlingSkill] 상체 애니메이션 상태를 찾을 수 없습니다: {gatlingStartStateName}", this);
            return;
        }

        _shooter.Target = BulletTarget.Player;
        _targetObj = targetObj;
        _targetHealth = targetObj != null ? targetObj.GetComponentInParent<Health>() : null;
        _lastTargetPos = targetObj != null ? targetObj.transform.position : targetPos;

        _syncFacingWasEnabled = _movement.SyncMovementAndFacing;
        _movement.SyncMovementAndFacing = false;
        _nextPathRefreshTime = 0f;

        Vector3 aimTarget = ResolveAimPoint();
        Vector3 toAim = aimTarget - _shooter.FirePoint.position;
        _currentAimDir = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : transform.forward;

        _phase = GatlingPhase.SpinUp;
        _phaseEndTime = Time.time + spinUpDuration;
        IsExecuting = true;

        UpdateStalkMovement(forcePathUpdate: true);
    }

    private void Update()
    {
        if (!IsExecuting) return;

        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        bool hasLiveTarget = TryRefreshTargetPosition();

        switch (_phase)
        {
            case GatlingPhase.SpinUp:
                UpdateStalkMovement(forcePathUpdate: false);
                if (Time.time >= _phaseEndTime)
                {
                    BeginFiring();
                }
                break;

            case GatlingPhase.Firing:
                if (!hasLiveTarget || _shooter.CurrentAmmo <= 0 || Time.time >= _phaseEndTime)
                {
                    BeginSpinDown();
                    break;
                }
                UpdateStalkMovement(forcePathUpdate: false);
                UpdateAim(Time.deltaTime);
                break;

            case GatlingPhase.SpinDown:
                if (Time.time >= _phaseEndTime)
                {
                    CompleteSkillNormally();
                }
                break;
        }
    }

    private void BeginFiring()
    {
        Vector3 toAim = ResolveAimPoint() - _shooter.FirePoint.position;
        if (toAim.sqrMagnitude > 0.0001f) _currentAimDir = toAim.normalized;

        _phase = GatlingPhase.Firing;
        _phaseEndTime = Time.time + fireDuration;
        _shooter.SetTrigger(true, _currentAimDir);
        _vfxBridge?.SetGatlingFiringActive(true);
    }

    private void BeginSpinDown()
    {
        _shooter.SetTrigger(false);
        _vfxBridge?.SetGatlingFiringActive(false);
        StopMovementSafe();
        _enemyAnimator.EndUpperBodyAnimation(gatlingEndStateName);
        _phase = GatlingPhase.SpinDown;
        _phaseEndTime = Time.time + spinDownDuration;
    }

    private void CompleteSkillNormally()
    {
        RestoreMovementFacing();
        _targetObj = null;
        _targetHealth = null;
        _phase = GatlingPhase.Idle;
        IsExecuting = false;
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        _shooter.SetTrigger(false);
        _vfxBridge?.SetGatlingFiringActive(false);
        StopMovementSafe();
        RestoreMovementFacing();
        _enemyAnimator?.EndUpperBodyAnimation();

        _targetObj = null;
        _targetHealth = null;
        _phase = GatlingPhase.Idle;
        IsExecuting = false;
    }

    private bool TryEnsureAmmoReady()
    {
        if (_shooter.CurrentAmmoData == null && fallbackAmmoId > 0 && DataManager.Instance != null)
        {
            AmmoData ammo = DataManager.Instance.GetData<AmmoData>("Ammo", fallbackAmmoId);
            if (ammo != null) _shooter.EquipGun(ammo);
        }

        if (_shooter.CurrentAmmoData == null) return false;

        if (_shooter.CurrentAmmo <= 0 && autoRefillWhenEmpty)
        {
            _shooter.EquipGun(_shooter.CurrentAmmoData);
        }

        return _shooter.CurrentAmmo > 0;
    }

    private bool TryRefreshTargetPosition()
    {
        if (_targetObj == null) return _lastTargetPos != Vector3.zero;
        if (_targetHealth != null && _targetHealth.IsDead) return false;

        _lastTargetPos = _targetObj.transform.position;
        return true;
    }

    private Vector3 ResolveAimPoint()
    {
        return _lastTargetPos + Vector3.up * aimHeightOffset;
    }

    private void UpdateAim(float deltaTime)
    {
        Vector3 desiredDir = ResolveAimPoint() - _shooter.FirePoint.position;
        if (desiredDir.sqrMagnitude < 0.0001f) return;

        desiredDir.Normalize();
        float maxRadians = aimTrackSpeedDeg * Mathf.Deg2Rad * deltaTime;
        _currentAimDir = Vector3.RotateTowards(_currentAimDir, desiredDir, maxRadians, 0f);
        _shooter.UpdateAimDirection(_currentAimDir);
    }

    private void UpdateStalkMovement(bool forcePathUpdate)
    {
        if (_movement == null || !_movement.enabled) return;

        _movement.SetLookAtPosition(_lastTargetPos);

        if (!forcePathUpdate && Time.time < _nextPathRefreshTime) return;
        _nextPathRefreshTime = Time.time + pathRefreshInterval;

        Vector3 toTarget = _lastTargetPos - transform.position;
        toTarget.y = 0f;

        if (toTarget.sqrMagnitude <= minKeepDistance * minKeepDistance)
        {
            StopMovementSafe();
            return;
        }

        if (!_movement.SmartMoveTo(_lastTargetPos, walkSpeed))
        {
            _movement.DumbMoveTo(_lastTargetPos, walkSpeed);
        }
    }

    private void StopMovementSafe()
    {
        if (_movement == null) return;
        if (_body != null && _body.isKinematic)
            _movement.MoveInDirection(Vector3.zero, 0f);
        else
            _movement.Stop();
    }

    private void RestoreMovementFacing()
    {
        if (_movement == null) return;
        _movement.SyncMovementAndFacing = _syncFacingWasEnabled;
        _movement.ClearLookAtPosition();
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead
            && _shooter != null && _shooter.IsSpawned && _shooter.IsServer && _shooter.IsOwner;
    }

    private void OnDisable()
    {
        CancelSkill();
    }
}
