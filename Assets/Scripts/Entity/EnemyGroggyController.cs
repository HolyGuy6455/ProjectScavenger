using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 무력화(그로기) 게이지 누적 및 그로기 상태 진입·유지·복귀를 제어하는 범용 컴포넌트입니다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Health), typeof(EnemyAnimator))]
public class EnemyGroggyController : NetworkBehaviour
{
    public enum GroggyPhase : byte
    {
        None = 0,
        Starting = 1,
        Looping = 2,
        Ending = 3
    }

    [Header("Stagger Settings")]
    [SerializeField, Min(1f)] private float maxStagger = 300f;
    [Tooltip("피격 시 DamageInfo.groggy 수치로 무력화 게이지를 누적할지 여부입니다.")]
    [FormerlySerializedAs("accumulateFromDamage")]
    [SerializeField] private bool accumulateOnHit = true;
    [Tooltip("받는 무력화(그로기) 수치에 곱해지는 배율입니다.")]
    [FormerlySerializedAs("damageToStaggerRatio")]
    [SerializeField, Min(0f)] private float groggyReceiveMultiplier = 1f;
    [SerializeField, Min(1f)] private float weakPointStaggerMultiplier = 1.5f;
    [SerializeField, Min(0.1f)] private float groggyLoopDuration = 5f;
    [SerializeField, Min(0f)] private float staggerRecoveryCooldown = 2f;

    [Header("Animations")]
    [SerializeField] private string groggyStartStateName = "Base Layer.Boss_Groggy_Start";
    [SerializeField] private string groggyLoopStateName = "Base Layer.Boss_Groggy_Loop";
    [SerializeField] private string groggyEndStateName = "Base Layer.Boss_Groggy_End";
    [SerializeField, Min(0.2f)] private float startFallbackDuration = 3.5f;
    [SerializeField, Min(0.2f)] private float endFallbackDuration = 2.5f;

    public NetworkVariable<float> NetworkCurrentStagger = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public NetworkVariable<byte> NetworkPhase = new NetworkVariable<byte>(
        (byte)GroggyPhase.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public GroggyPhase CurrentPhase => (GroggyPhase)NetworkPhase.Value;
    public bool IsGroggy => CurrentPhase != GroggyPhase.None;
    public float CurrentStagger => NetworkCurrentStagger.Value;
    public float MaxStagger => maxStagger;
    public float StaggerNormalized => maxStagger > 0f ? Mathf.Clamp01(CurrentStagger / maxStagger) : 0f;

    public event Action<float, float> OnStaggerChanged;
    public event Action OnGroggyStarted;
    public event Action OnGroggyEnded;

    private Health _health;
    private EnemyAnimator _enemyAnimator;
    private Animator _animator;
    private AIBrain _brain;
    private EntityMovement _movement;
    private Rigidbody _body;
    private Shooter _shooter;
    private BossIntroController _introController;
    private EnemySkill[] _skills;

    private bool _isSubscribed;
    private bool _holdingControl;
    private bool _brainWasEnabled;
    private bool _movementWasEnabled;
    private float _phaseStartedAt;
    private float _loopEndTime;
    private float _staggerCooldownUntil;

    private void Awake()
    {
        _health = GetComponent<Health>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
        _animator = GetComponentInChildren<Animator>();
        _brain = GetComponent<AIBrain>();
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _shooter = GetComponent<Shooter>();
        _introController = GetComponent<BossIntroController>();
        _skills = GetComponents<EnemySkill>();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        SubscribeEvents();

        if (IsServer)
        {
            NetworkCurrentStagger.Value = 0f;
            NetworkPhase.Value = (byte)GroggyPhase.None;
            _staggerCooldownUntil = 0f;
            _holdingControl = false;
        }

        OnStaggerChanged?.Invoke(CurrentStagger, maxStagger);
    }

    public override void OnNetworkDespawn()
    {
        UnsubscribeEvents();
        ReleaseControlIfSafe();
        base.OnNetworkDespawn();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
        ReleaseControlIfSafe();
    }

    private void SubscribeEvents()
    {
        if (_isSubscribed) return;
        _isSubscribed = true;

        NetworkCurrentStagger.OnValueChanged += HandleStaggerValueChanged;
        NetworkPhase.OnValueChanged += HandlePhaseValueChanged;

        if (_health != null)
        {
            _health.OnDamageTaken += HandleDamageTaken;
            _health.OnDeath += HandleDeath;
        }
    }

    private void UnsubscribeEvents()
    {
        if (!_isSubscribed) return;
        _isSubscribed = false;

        NetworkCurrentStagger.OnValueChanged -= HandleStaggerValueChanged;
        NetworkPhase.OnValueChanged -= HandlePhaseValueChanged;

        if (_health != null)
        {
            _health.OnDamageTaken -= HandleDamageTaken;
            _health.OnDeath -= HandleDeath;
        }
    }

    private void HandleStaggerValueChanged(float _, float newValue)
    {
        OnStaggerChanged?.Invoke(newValue, maxStagger);
    }

    private void HandlePhaseValueChanged(byte oldByte, byte newByte)
    {
        GroggyPhase oldPhase = (GroggyPhase)oldByte;
        GroggyPhase newPhase = (GroggyPhase)newByte;

        if (oldPhase == GroggyPhase.None && newPhase != GroggyPhase.None)
        {
            OnGroggyStarted?.Invoke();
        }
        else if (oldPhase != GroggyPhase.None && newPhase == GroggyPhase.None)
        {
            OnGroggyEnded?.Invoke();
        }
    }

    private void HandleDamageTaken(DamageInfo info)
    {
        if (!IsServer || !IsSpawned || !accumulateOnHit || groggyReceiveMultiplier <= 0f) return;
        if (info.groggy <= 0f) return;

        float multiplier = info.isWeakPoint ? weakPointStaggerMultiplier : 1f;
        AddStagger(info.groggy * groggyReceiveMultiplier * multiplier);
    }

    /// <summary>서버에서 무력화 수치를 누적하고 최대치 도달 시 그로기 상태로 전환합니다.</summary>
    public void AddStagger(float amount)
    {
        if (!CanAccumulateStagger() || amount <= 0f) return;

        float next = Mathf.Min(maxStagger, NetworkCurrentStagger.Value + amount);
        NetworkCurrentStagger.Value = next;

        if (next >= maxStagger)
        {
            EnterGroggy();
        }
    }

    /// <summary>서버에서 즉시 그로기 상태로 전환합니다.</summary>
    public void TriggerGroggy()
    {
        if (!IsServer || !IsSpawned || _health == null || _health.IsDead || IsGroggy || IsIntroActive()) return;

        NetworkCurrentStagger.Value = maxStagger;
        EnterGroggy();
    }

    /// <summary>서버에서 무력화 수치를 0으로 초기화합니다.</summary>
    public void ResetStagger()
    {
        if (!IsServer || !IsSpawned || IsGroggy) return;
        NetworkCurrentStagger.Value = 0f;
    }

    private bool CanAccumulateStagger()
    {
        return IsServer && IsSpawned
            && _health != null && !_health.IsDead && !_health.IsInvincible && !_health.IsClearProtected
            && !IsGroggy && !IsIntroActive()
            && Time.time >= _staggerCooldownUntil;
    }

    private bool IsIntroActive()
    {
        return _introController != null && _introController.IsIntroActive;
    }

    private void EnterGroggy()
    {
        if (!IsServer || !IsSpawned || _health == null || _health.IsDead || IsGroggy || IsIntroActive()) return;

        CancelActiveActions();
        AcquireControl();

        if (!_enemyAnimator.PlaySkillAnimation(groggyStartStateName))
        {
            Debug.LogWarning($"[EnemyGroggyController] 그로기 시작 애니메이션 상태를 찾을 수 없습니다: {groggyStartStateName}", this);
            ReleaseControlIfSafe();
            NetworkCurrentStagger.Value = 0f;
            return;
        }

        _phaseStartedAt = Time.time;
        NetworkPhase.Value = (byte)GroggyPhase.Starting;
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned || !IsGroggy) return;

        if (_health == null || _health.IsDead)
        {
            AbortOnDeath();
            return;
        }

        switch (CurrentPhase)
        {
            case GroggyPhase.Starting:
                if (IsAnimatorInState(groggyLoopStateName) || Time.time - _phaseStartedAt >= startFallbackDuration)
                {
                    _loopEndTime = Time.time + groggyLoopDuration;
                    NetworkPhase.Value = (byte)GroggyPhase.Looping;
                }
                break;

            case GroggyPhase.Looping:
                float remaining = Mathf.Max(0f, _loopEndTime - Time.time);
                NetworkCurrentStagger.Value = maxStagger * (remaining / groggyLoopDuration);

                if (Time.time >= _loopEndTime)
                {
                    NetworkCurrentStagger.Value = 0f;
                    _phaseStartedAt = Time.time;
                    NetworkPhase.Value = (byte)GroggyPhase.Ending;

                    if (!_enemyAnimator.PlaySkillAnimation(groggyEndStateName))
                    {
                        ExitGroggy();
                    }
                }
                break;

            case GroggyPhase.Ending:
                if (IsAnimatorStateFinished(groggyEndStateName) || Time.time - _phaseStartedAt >= endFallbackDuration)
                {
                    ExitGroggy();
                }
                break;
        }
    }

    private void ExitGroggy()
    {
        if (!IsGroggy) return;

        NetworkPhase.Value = (byte)GroggyPhase.None;
        NetworkCurrentStagger.Value = 0f;
        _staggerCooldownUntil = Time.time + staggerRecoveryCooldown;
        _enemyAnimator.EndSkillAnimation();
        ReleaseControlIfSafe();
    }

    private void HandleDeath(DamageInfo _)
    {
        AbortOnDeath();
    }

    private void AbortOnDeath()
    {
        // 사망 처리가 꺼둔 이동/AI를 그로기 종료가 다시 켜지 않도록 제어권만 해제합니다.
        _holdingControl = false;
        if (IsServer && IsSpawned)
        {
            NetworkPhase.Value = (byte)GroggyPhase.None;
            NetworkCurrentStagger.Value = 0f;
        }
    }

    private void CancelActiveActions()
    {
        if (_skills != null)
        {
            for (int i = 0; i < _skills.Length; i++)
            {
                if (_skills[i] != null && _skills[i].IsExecuting)
                {
                    _skills[i].CancelSkill();
                }
            }
        }

        if (_shooter != null)
        {
            _shooter.SetTrigger(false);
            _shooter.CancelReload();
        }
    }

    private void AcquireControl()
    {
        if (_holdingControl) return;
        _holdingControl = true;

        if (_brain != null)
        {
            _brainWasEnabled = _brain.enabled;
            _brain.enabled = false;
        }

        if (_movement != null)
        {
            _movementWasEnabled = _movement.enabled;
            if (_body != null && !_body.isKinematic) _movement.Stop();
            _movement.enabled = false;
        }
    }

    private void ReleaseControlIfSafe()
    {
        if (!_holdingControl) return;
        _holdingControl = false;

        if (_health != null && _health.IsDead) return;
        if (IsIntroActive()) return;

        if (_movement != null) _movement.enabled = _movementWasEnabled;
        if (_brain != null) _brain.enabled = _brainWasEnabled;
    }

    private bool IsAnimatorInState(string stateName)
    {
        if (_animator == null || string.IsNullOrEmpty(stateName) || _animator.IsInTransition(0)) return false;
        return _animator.GetCurrentAnimatorStateInfo(0).IsName(stateName);
    }

    private bool IsAnimatorStateFinished(string stateName)
    {
        if (_animator == null || string.IsNullOrEmpty(stateName) || _animator.IsInTransition(0)) return false;
        var state = _animator.GetCurrentAnimatorStateInfo(0);
        return state.IsName(stateName) && state.normalizedTime >= 1f;
    }
}
