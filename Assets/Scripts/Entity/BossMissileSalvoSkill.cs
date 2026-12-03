using System.Collections.Generic;
using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 양쪽 등 미사일 포드에서 12발의 미사일을 곡선 궤적으로 일제 발사해 주변 지면에 시차 폭격을 가하는 보스 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement), typeof(EnemyAnimator))]
public class BossMissileSalvoSkill : EnemySkill
{
    private enum SalvoPhase
    {
        Idle,
        Launching,
        WaitingImpacts,
        Closing
    }

    private struct PendingImpact
    {
        public Vector3 Position;
        public float ImpactTime;
    }

    public override string SkillId => "MissileSalvo";

    [Header("Animation & Timing")]
    [SerializeField] private string startFireStateName = "Base Layer.Boss_Missile_Start_Fire";
    [SerializeField] private string endStateName = "Base Layer.Boss_Missile_End";
    [SerializeField, Min(0f)] private float launchStartDelay = 0.95f;
    [SerializeField, Min(1f)] private float prepareTurnSpeedDeg = 200f;
    [SerializeField, Min(0.02f)] private float launchInterval = 0.10f;
    [SerializeField, Min(1)] private int missileCount = 12;
    [SerializeField, Min(0.3f)] private float minFlightDuration = 1.35f;
    [SerializeField, Min(0.3f)] private float maxFlightDuration = 1.65f;
    [SerializeField, Min(0f)] private float postImpactHoldDelay = 0.35f;
    [SerializeField, Min(0.2f)] private float endAnimationDuration = 1.77f;

    [Header("Targeting & Damage")]
    [SerializeField, Min(1f)] private float scatterRadius = 7.5f;
    [SerializeField, Min(0.5f)] private float minImpactSpacing = 1.8f;
    [SerializeField, Min(0.5f)] private float explosionRadius = 2.4f;
    [SerializeField, Min(0f)] private float missileDamage = 25f;
    [SerializeField] private LayerMask targetLayer = ~0;

    [Header("Trajectory & Muzzles")]
    [SerializeField, Min(1f)] private float arcHeightMin = 6.5f;
    [SerializeField, Min(1f)] private float arcHeightMax = 9.5f;
    [SerializeField, Min(0f)] private float lateralOffsetRange = 3.5f;
    [SerializeField] private Transform[] muzzlePoints;

    [Header("Audio")]
    [SerializeField] private SoundKey launchSoundKey = SoundKey.BossRobotMissileLaunch;
    [SerializeField] private SoundKey impactSoundKey = SoundKey.GrenadeExplosion;

    private readonly List<PendingImpact> _pendingImpacts = new List<PendingImpact>(16);
    private readonly List<Vector3> _chosenTargets = new List<Vector3>(16);

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private BossSkillVfxBridge _vfxBridge;

    private SalvoPhase _phase;
    private GameObject _targetObj;
    private Health _targetHealth;
    private Vector3 _salvoAnchorPos;
    private int _launchedCount;
    private float _nextLaunchTime;
    private float _phaseEndTime;
    private bool _movementWasEnabled;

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

        if (!_enemyAnimator.PlaySkillAnimation(startFireStateName))
        {
            Debug.LogWarning($"[BossMissileSalvoSkill] 애니메이션 상태를 찾을 수 없습니다: {startFireStateName}", this);
            return;
        }

        _targetObj = targetObj;
        _targetHealth = targetObj != null ? targetObj.GetComponentInParent<Health>() : null;
        _salvoAnchorPos = targetObj != null ? targetObj.transform.position : targetPos;
        if (_salvoAnchorPos == Vector3.zero)
        {
            _salvoAnchorPos = transform.position + transform.forward * 8f;
        }

        _movementWasEnabled = _movement != null && _movement.enabled;
        if (_movement != null)
        {
            StopMovementSafe();
            _movement.enabled = false;
        }

        _chosenTargets.Clear();
        _launchedCount = 0;
        _nextLaunchTime = Time.time + launchStartDelay;
        _phase = SalvoPhase.Launching;
        IsExecuting = true;
    }

    private void Update()
    {
        TickPendingImpacts();

        if (!IsExecuting) return;

        if (!CanExecute())
        {
            CancelSkill();
            return;
        }

        switch (_phase)
        {
            case SalvoPhase.Launching:
                if (_launchedCount == 0)
                {
                    Vector3 aimPos = (_targetObj != null && (_targetHealth == null || !_targetHealth.IsDead))
                        ? _targetObj.transform.position
                        : _salvoAnchorPos;
                    RotateTowardTarget(aimPos, prepareTurnSpeedDeg * Time.deltaTime);
                }

                while (_launchedCount < missileCount && Time.time >= _nextLaunchTime)
                {
                    LaunchOneMissile(_launchedCount);
                    _launchedCount++;
                    _nextLaunchTime += launchInterval;
                }

                if (_launchedCount >= missileCount)
                {
                    _phase = SalvoPhase.WaitingImpacts;
                    _phaseEndTime = float.PositiveInfinity;
                }
                break;

            case SalvoPhase.WaitingImpacts:
                if (_pendingImpacts.Count == 0)
                {
                    if (float.IsPositiveInfinity(_phaseEndTime))
                    {
                        _phaseEndTime = Time.time + postImpactHoldDelay;
                    }
                    else if (Time.time >= _phaseEndTime)
                    {
                        BeginClosing();
                    }
                }
                break;

            case SalvoPhase.Closing:
                if (Time.time >= _phaseEndTime)
                {
                    FinishSkillNormally();
                }
                break;
        }
    }

    private void TickPendingImpacts()
    {
        if (_pendingImpacts.Count == 0) return;

        if (!CanExecute())
        {
            _pendingImpacts.Clear();
            return;
        }

        for (int i = _pendingImpacts.Count - 1; i >= 0; i--)
        {
            PendingImpact impact = _pendingImpacts[i];
            if (Time.time >= impact.ImpactTime)
            {
                _pendingImpacts.RemoveAt(i);
                DealAreaDamageToPlayers(impact.Position, explosionRadius, missileDamage, targetLayer, _health);
            }
        }
    }

    private void LaunchOneMissile(int index)
    {
        Vector3 startPos = ResolveMuzzlePosition(index);
        Vector3 targetPos = SampleImpactPoint(index);
        _chosenTargets.Add(targetPos);

        float flightDuration = Random.Range(minFlightDuration, Mathf.Max(minFlightDuration, maxFlightDuration));
        float arcHeight = Random.Range(arcHeightMin, Mathf.Max(arcHeightMin, arcHeightMax));
        float lateralSign = (index % 2 == 0) ? -1f : 1f;
        float lateralMag = lateralOffsetRange > 0f ? Random.Range(lateralOffsetRange * 0.45f, lateralOffsetRange) : 0f;
        float lateralOffset = lateralSign * lateralMag;

        _pendingImpacts.Add(new PendingImpact
        {
            Position = targetPos,
            ImpactTime = Time.time + flightDuration
        });

        _vfxBridge?.LaunchMissileVisual(
            startPos,
            targetPos,
            flightDuration,
            arcHeight,
            lateralOffset,
            explosionRadius,
            launchSoundKey,
            impactSoundKey);
    }

    private Vector3 ResolveMuzzlePosition(int index)
    {
        if (muzzlePoints != null && muzzlePoints.Length > 0)
        {
            Transform muzzle = muzzlePoints[index % muzzlePoints.Length];
            if (muzzle != null) return muzzle.position;
        }
        return transform.position + Vector3.up * 4f - transform.forward * 1.5f;
    }

    private Vector3 SampleImpactPoint(int index)
    {
        Vector3 anchor = (_targetObj != null && (_targetHealth == null || !_targetHealth.IsDead))
            ? _targetObj.transform.position
            : _salvoAnchorPos;

        if (index == 0)
        {
            Vector2 slight = Random.insideUnitCircle * 1.2f;
            return ProjectToGround(anchor + new Vector3(slight.x, 0f, slight.y));
        }

        float minSq = minImpactSpacing * minImpactSpacing;
        Vector3 fallback = anchor;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 offset2D = Random.insideUnitCircle * scatterRadius;
            Vector3 candidate = ProjectToGround(anchor + new Vector3(offset2D.x, 0f, offset2D.y));
            fallback = candidate;

            bool tooClose = false;
            for (int j = 0; j < _chosenTargets.Count; j++)
            {
                Vector3 delta = candidate - _chosenTargets[j];
                delta.y = 0f;
                if (delta.sqrMagnitude < minSq)
                {
                    tooClose = true;
                    break;
                }
            }

            if (!tooClose) return candidate;
        }

        return fallback;
    }

    private void BeginClosing()
    {
        _phase = SalvoPhase.Closing;
        _phaseEndTime = Time.time + endAnimationDuration;

        if (!_enemyAnimator.PlaySkillAnimation(endStateName))
        {
            FinishSkillNormally();
        }
    }

    private void FinishSkillNormally()
    {
        StopMovementSafe();
        if (_movement != null) _movement.enabled = _movementWasEnabled;
        _enemyAnimator?.EndSkillAnimation();

        _targetObj = null;
        _targetHealth = null;
        _phase = SalvoPhase.Idle;
        IsExecuting = false;
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        // 이미 비행 중인 미사일은 클라이언트 연출과 맞춰 착탄 판정을 마무리하도록 _pendingImpacts를 유지합니다.
        StopMovementSafe();
        if (_movement != null) _movement.enabled = _movementWasEnabled;
        _enemyAnimator?.EndSkillAnimation();

        _targetObj = null;
        _targetHealth = null;
        _phase = SalvoPhase.Idle;
        IsExecuting = false;
    }

    private void RotateTowardTarget(Vector3 targetPos, float maxDegreesDelta)
    {
        Vector3 flatDir = targetPos - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.001f) return;

        Quaternion rot = Quaternion.LookRotation(flatDir.normalized);
        if (_body != null)
            _body.rotation = Quaternion.RotateTowards(_body.rotation, rot, maxDegreesDelta);
        else
            transform.rotation = Quaternion.RotateTowards(transform.rotation, rot, maxDegreesDelta);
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
        _pendingImpacts.Clear();
    }
}
