using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 목표 방향을 고정하고 준비, 돌진, 후딜 순서로 실행하는 멧돼지 스킬입니다.
/// </summary>
[RequireComponent(typeof(EntityMovement))]
public class BoarChargeSkill : EnemySkill
{
    public enum ChargePhase { Idle, Preparing, Charging, Recovering }

    public override string SkillId => "Charge";
    public ChargePhase CurrentPhase { get; private set; }

    [Header("Charge Settings")]
    [Min(0f)] public float preparationTime = 1f;
    public float chargeSpeed = 8f;
    [Min(0f)] public float maxChargeTime = 1.5f;
    [Min(0f)] public float recoveryTime = 1.5f;

    [Header("Animations")]
    [SerializeField] private string prepareStateName = "Base Layer.Boar_ChargePrepare";
    [SerializeField] private string chargeStateName = "Base Layer.Boar_Charge";
    [SerializeField] private string recoverStateName = "Base Layer.Boar_ChargeRecover";
    
    [Header("Attack Settings")]
    public float attackDamage = 15f;
    public float attackRadius = 1.2f;
    public Vector3 attackOffset = new Vector3(0, 0.5f, 1.0f);
    public float knockbackSpeed = 6.5f;
    [Min(0f)] public float knockbackDuration = 0.16f;
    public LayerMask targetLayer = ~0;

    [Header("Telegraph Indicator")]
    [SerializeField] private bool showGroundTelegraph = true;
    [SerializeField, ColorUsage(true, true)] private Color telegraphBorderColor = new Color(1.85f, 0.22f, 0.14f, 0.96f);
    [SerializeField] private Color telegraphFillColor = new Color(1.0f, 0.18f, 0.12f, 0.24f);
    [SerializeField, Min(0f)] private float telegraphLaunchFadeDuration = 0.18f;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private RectIndicator _telegraphIndicator;
    private Vector3 _chargeDirection;
    private Vector3 _telegraphOrigin;
    private Vector3 _telegraphDir;
    private float _phaseEndTime;
    private float _telegraphElapsed;
    private float _telegraphFadeElapsed;
    private bool _movementWasEnabled;
    private bool _syncMovementAndFacingWasEnabled;
    private bool _telegraphPreparing;
    private bool _telegraphFading;
    private readonly HashSet<Health> _hitTargets = new HashSet<Health>();

    private void Awake()
    {
        CacheComponents();
    }

    private void CacheComponents()
    {
        if (_movement == null) _movement = GetComponent<EntityMovement>();
        if (_body == null) _body = GetComponent<Rigidbody>();
        if (_health == null) _health = GetComponent<Health>();
        if (_enemyAnimator == null) _enemyAnimator = GetComponent<EnemyAnimator>();
    }

    private void OnEnable()
    {
        CacheComponents();
        if (_enemyAnimator != null)
        {
            _enemyAnimator.OnSkillAnimationStarted += HandleSkillAnimationStarted;
            _enemyAnimator.OnSkillAnimationEnded += HandleSkillAnimationEnded;
        }
        if (_health != null)
        {
            _health.OnDeath += HandleDeath;
        }
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;
        if (_movement == null || !_movement.enabled) return;

        // 준비 중 플레이어가 움직여도 시전 시점의 방향은 바꾸지 않습니다.
        _chargeDirection = targetPos - transform.position;
        _chargeDirection.y = 0f;
        if (_chargeDirection.sqrMagnitude < 0.01f)
        {
            _chargeDirection = transform.forward;
            _chargeDirection.y = 0f;
        }
        _chargeDirection = _chargeDirection.sqrMagnitude > 0.001f
            ? _chargeDirection.normalized : Vector3.forward;

        IsExecuting = true;
        _hitTargets.Clear();
        _movementWasEnabled = _movement.enabled;
        _syncMovementAndFacingWasEnabled = _movement.SyncMovementAndFacing;
        StopMovement();
        _movement.enabled = false;
        _body.rotation = Quaternion.LookRotation(_chargeDirection);
        SetPhase(ChargePhase.Preparing, preparationTime);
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
        if (Time.time < _phaseEndTime) return;

        switch (CurrentPhase)
        {
            case ChargePhase.Preparing:
                if (maxChargeTime <= 0f)
                {
                    BeginRecovery();
                    break;
                }
                _movement.SyncMovementAndFacing = true;
                _movement.enabled = true;
                _movement.MoveInDirection(_chargeDirection, chargeSpeed);
                SetPhase(ChargePhase.Charging, maxChargeTime);
                PerformMeleeAttack();
                break;
            case ChargePhase.Charging:
                // 마지막 물리 이동 위치도 검사한 후 공격 판정을 닫습니다.
                PerformMeleeAttack();
                BeginRecovery();
                break;
            case ChargePhase.Recovering:
                CancelSkill();
                break;
        }
    }

    private void FixedUpdate()
    {
        if (CurrentPhase != ChargePhase.Charging) return;
        if (!CanExecute())
        {
            CancelSkill();
            return;
        }
        PerformMeleeAttack();
    }

    private void SetPhase(ChargePhase phase, float duration)
    {
        CurrentPhase = phase;
        _phaseEndTime = Time.time + Mathf.Max(0f, duration);

        string stateName = phase switch
        {
            ChargePhase.Preparing => prepareStateName,
            ChargePhase.Charging => chargeStateName,
            ChargePhase.Recovering => recoverStateName,
            _ => null
        };
        if (_enemyAnimator != null && !string.IsNullOrEmpty(stateName))
            _enemyAnimator.PlaySkillAnimation(stateName);
    }

    private void BeginRecovery()
    {
        StopMovement();
        _movement.enabled = false;
        SetPhase(ChargePhase.Recovering, recoveryTime);
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        StopMovement();
        _movement.SyncMovementAndFacing = _syncMovementAndFacingWasEnabled;
        _movement.enabled = _movementWasEnabled;
        _hitTargets.Clear();
        CurrentPhase = ChargePhase.Idle;
        IsExecuting = false;
        if (_enemyAnimator != null) _enemyAnimator.EndSkillAnimation();
    }

    private void StopMovement()
    {
        if (_movement == null) return;

        // Despawn 직후에는 NetworkRigidbody가 이미 kinematic으로 바뀔 수 있습니다.
        // 이 경우 속도를 쓰지 않고 남아 있는 방향 이동 명령만 0으로 만듭니다.
        if (_body != null && _body.isKinematic)
            _movement.MoveInDirection(Vector3.zero, 0f);
        else
            _movement.Stop();
    }

    private void LateUpdate()
    {
        UpdateTelegraph(Time.deltaTime);
    }

    private void HandleSkillAnimationStarted(string stateName)
    {
        if (!showGroundTelegraph || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return;
        if (_health != null && _health.IsDead)
            return;

        if (!string.IsNullOrEmpty(prepareStateName) && stateName == prepareStateName)
        {
            if (_telegraphIndicator == null)
            {
                GameObject indicatorGo = new GameObject("BoarChargeTelegraph");
                _telegraphIndicator = indicatorGo.AddComponent<RectIndicator>();
            }
            _telegraphIndicator.SetColors(telegraphBorderColor, telegraphFillColor);

            _telegraphPreparing = true;
            _telegraphFading = false;
            _telegraphElapsed = 0f;
            _telegraphFadeElapsed = 0f;
            _telegraphOrigin = ProjectToGround(transform.position);
            _telegraphDir = ResolveTelegraphDirection();

            ComputeTelegraphDimensions(out float width, out float length);
            _telegraphIndicator.DrawLane(_telegraphOrigin, _telegraphDir, width, length, 0f, 0f, 1f);
        }
        else if (!string.IsNullOrEmpty(chargeStateName) && stateName == chargeStateName)
        {
            if (_telegraphPreparing)
            {
                _telegraphPreparing = false;
                _telegraphFading = true;
                _telegraphFadeElapsed = 0f;
            }
        }
        else
        {
            HideTelegraph();
        }
    }

    private void HandleSkillAnimationEnded()
    {
        HideTelegraph();
    }

    private void HandleDeath(DamageInfo _)
    {
        HideTelegraph();
    }

    private void UpdateTelegraph(float deltaTime)
    {
        if (_telegraphIndicator == null || (!_telegraphPreparing && !_telegraphFading))
            return;

        if (_health != null && _health.IsDead)
        {
            HideTelegraph();
            return;
        }

        ComputeTelegraphDimensions(out float width, out float length);

        if (_telegraphPreparing)
        {
            _telegraphElapsed += deltaTime;
            _telegraphOrigin = ProjectToGround(transform.position);
            _telegraphDir = ResolveTelegraphDirection();

            float progress = preparationTime > 0.001f
                ? Mathf.Clamp01(_telegraphElapsed / preparationTime)
                : 1f;
            _telegraphIndicator.DrawLane(_telegraphOrigin, _telegraphDir, width, length, progress, 0f, 1f);
            return;
        }

        _telegraphFadeElapsed += deltaTime;
        if (telegraphLaunchFadeDuration <= 0.001f || _telegraphFadeElapsed >= telegraphLaunchFadeDuration)
        {
            HideTelegraph();
            return;
        }

        float t = Mathf.Clamp01(_telegraphFadeElapsed / telegraphLaunchFadeDuration);
        float fade = 1f - t;
        _telegraphIndicator.DrawLane(_telegraphOrigin, _telegraphDir, width, length, 1f, fade, fade);
    }

    private Vector3 ResolveTelegraphDirection()
    {
        Vector3 dir = IsExecuting ? _chargeDirection : transform.forward;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
    }

    private void ComputeTelegraphDimensions(out float width, out float length)
    {
        width = Mathf.Max(0.4f, attackRadius * 2f);
        length = Mathf.Max(1f, chargeSpeed * maxChargeTime + attackOffset.z);
    }

    private void HideTelegraph()
    {
        _telegraphPreparing = false;
        _telegraphFading = false;
        _telegraphElapsed = 0f;
        _telegraphFadeElapsed = 0f;
        if (_telegraphIndicator != null)
        {
            _telegraphIndicator.Hide();
        }
    }

    private void OnDisable()
    {
        if (_enemyAnimator != null)
        {
            _enemyAnimator.OnSkillAnimationStarted -= HandleSkillAnimationStarted;
            _enemyAnimator.OnSkillAnimationEnded -= HandleSkillAnimationEnded;
        }
        if (_health != null)
        {
            _health.OnDeath -= HandleDeath;
        }
        CancelSkill();
        HideTelegraph();
    }

    private void OnDestroy()
    {
        if (_telegraphIndicator != null)
        {
            Destroy(_telegraphIndicator.gameObject);
            _telegraphIndicator = null;
        }
    }

    /// <summary>
    /// 돌진 중 물리 주기마다 호출합니다. 나중에 애니메이션 이벤트가 연결되어도
    /// 같은 돌진에서는 플레이어 한 명당 한 번만 피해를 줍니다.
    /// </summary>
    public void PerformMeleeAttack()
    {
        if (!IsExecuting || CurrentPhase != ChargePhase.Charging || !CanExecute()) return;

        Vector3 sphereCenter = _body.position + _body.rotation * attackOffset;
        Collider[] hitColliders = Physics.OverlapSphere(
            sphereCenter, attackRadius, targetLayer, QueryTriggerInteraction.Ignore);

        foreach (var hitCollider in hitColliders)
        {
            Health targetHealth = hitCollider.GetComponentInParent<Health>();
            if (targetHealth == null || targetHealth == _health || targetHealth.IsDead) continue;
            if (!targetHealth.CompareTag("Player")
                && targetHealth.GetComponentInParent<PlayerController>() == null) continue;
            if (!_hitTargets.Add(targetHealth)) continue;

            Vector3 hitPoint = hitCollider.ClosestPoint(sphereCenter);
            Vector3 hitNormal = (hitPoint - sphereCenter).normalized;
            targetHealth.TakeDamage(new DamageInfo(attackDamage, gameObject, hitPoint, hitNormal));
            GetComponent<EnemyAnimator>()?.PlayOneShotSound(Scavenger.Audio.SoundKey.BoarImpact, hitPoint);

            Vector3 outward = targetHealth.transform.position - _body.position;
            outward.y = 0f;
            Vector3 pushDir = _chargeDirection + (outward.sqrMagnitude > 0.0001f ? outward.normalized * 0.45f : Vector3.zero);
            ApplyKnockbackToTarget(targetHealth, pushDir, knockbackSpeed, knockbackDuration);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1, 0, 0, 0.5f);
        Vector3 sphereCenter = transform.position + transform.rotation * attackOffset;
        Gizmos.DrawSphere(sphereCenter, attackRadius);
    }
}
