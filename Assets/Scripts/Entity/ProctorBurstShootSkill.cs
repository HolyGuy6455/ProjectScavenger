using UnityEngine;

/// <summary>
/// 감독관의 정지 2점사 사격 스킬입니다.
/// 이동을 멈추고 상체 사격 레이어만 재생하며 지정 횟수만큼 빠르게 사격합니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class ProctorBurstShootSkill : EnemySkill
{
    public override string SkillId => "ProctorBurstShoot";

    [Header("Burst Settings")]
    [SerializeField, Min(1)] private int shotsPerBurst = 2;
    [SerializeField, Min(0f)] private float aimDelay = 0.12f;
    [SerializeField, Min(0.05f)] private float burstShotInterval = 0.22f;
    [SerializeField, Min(0f)] private float postBurstDelay = 0.16f;
    [SerializeField, Min(0.1f)] private float fallbackDamage = 5f;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private Shooter _shooter;

    private GameObject _targetObj;
    private Vector3 _fallbackTargetPos;
    private int _shotsFired;
    private float _nextShotTime;
    private float _endTime;
    private bool _syncMovementAndFacingWasEnabled;

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _health = GetComponent<Health>();
        _shooter = GetComponent<Shooter>();
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_movement == null || !_movement.enabled) return;

        IsExecuting = true;
        _targetObj = targetObj;
        _fallbackTargetPos = targetObj != null ? targetObj.transform.position : targetPos;
        _shotsFired = 0;

        float now = Time.time;
        _nextShotTime = now + aimDelay;
        _endTime = now + aimDelay + Mathf.Max(0, shotsPerBurst - 1) * burstShotInterval + postBurstDelay;

        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;
        StopMovement();
        _movement.SyncMovementAndFacing = false;
        _movement.SetLookAtPosition(_fallbackTargetPos);

        Vector3 dir = _fallbackTargetPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f && _body != null)
            _body.rotation = Quaternion.LookRotation(dir.normalized);
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead
            && _shooter != null && _shooter.IsSpawned && _shooter.IsServer && _shooter.IsOwner && _shooter.CurrentAmmo > 0;
    }

    private void Update()
    {
        if (!IsExecuting) return;
        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        Vector3 aimPos = _targetObj != null ? _targetObj.transform.position : _fallbackTargetPos;
        if (_movement != null) _movement.SetLookAtPosition(aimPos);

        float now = Time.time;
        if (_shotsFired < shotsPerBurst && now >= _nextShotTime)
        {
            FireBurstShot(aimPos);
            _shotsFired++;
            _nextShotTime = now + burstShotInterval;
        }

        if (_shotsFired >= shotsPerBurst && now >= _endTime)
        {
            CancelSkill();
        }
    }

    private void FireBurstShot(Vector3 aimPos)
    {
        Vector3 origin = _shooter.FirePoint != null ? _shooter.FirePoint.position : transform.position;
        Vector3 dir = aimPos - origin;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            dir = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (dir.sqrMagnitude < 0.0001f)
            dir = Vector3.forward;
        dir.Normalize();

        float dmg = (_shooter.CurrentAmmoData != null && _shooter.CurrentAmmoData.damage > 0f)
            ? _shooter.CurrentAmmoData.damage
            : fallbackDamage;

        if (_shotsFired == 0 && _shooter.TryShoot(dir, aimPos)) return;
        _shooter.FireBonusShot(dir, dmg);
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        StopMovement();
        if (_movement != null)
            _movement.SyncMovementAndFacing = _syncMovementAndFacingWasEnabled;
        _targetObj = null;
        IsExecuting = false;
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
