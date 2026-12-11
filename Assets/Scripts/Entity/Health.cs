using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 체력 상태를 관리하고, 대미지 피격/치유 로직 및 관련 이벤트를 처리하는 범용 컴포넌트입니다.
/// </summary>
public class Health : NetworkBehaviour, IDamageable
{
    [Header("Health Settings")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private bool destroyOnDeath = false;
    [SerializeField] private float destroyDelay = 0f;

    // 네트워크 체력 동기화 변수 (서버만 쓰기 가능)
    public NetworkVariable<float> NetworkCurrentHealth = new NetworkVariable<float>(
        100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<float> NetworkMaxHealth = new NetworkVariable<float>(
        100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private NetworkVariable<bool> clearProtected = new NetworkVariable<bool>(false);
    private NetworkVariable<bool> _serverTimedInvincible = new NetworkVariable<bool>(false);

    private const float DefaultOwnerInvincibleTimeout = 8f;
    private const float MaxOwnerInvincibleTimeout = 15f;

    // 공격 주체(sourceKey)별 다단히트 쿨타임 관리 (서버 데미지 판정용 / 로컬 물리 충돌 판정용 분리로 Host 모드 충돌 방지)
    private readonly System.Collections.Generic.Dictionary<long, float> _serverHitCooldownUntil =
        new System.Collections.Generic.Dictionary<long, float>();
    private readonly System.Collections.Generic.Dictionary<long, float> _localHitCooldownUntil =
        new System.Collections.Generic.Dictionary<long, float>();

    // 다중 시스템(구르기/궁극기 등) 무적 상태 독립 관리 및 데디 서버 안전 만료 관리
    private readonly System.Collections.Generic.Dictionary<UnityEngine.Object, float> _invincibilitySources =
        new System.Collections.Generic.Dictionary<UnityEngine.Object, float>();
    private readonly System.Collections.Generic.List<UnityEngine.Object> _staleInvincibilitySources =
        new System.Collections.Generic.List<UnityEngine.Object>();
    private bool _manualInvincible;
    private bool _matchStartProtected;
    private float _serverOwnerInvincibleUntil;
    private float _serverTimedInvincibleUntil;
    private bool _localTimedInvincible;

    // 기존 코드 호환을 위한 프로퍼티
    public float CurrentHealth
    {
        get => NetworkCurrentHealth.Value;
        private set 
        {
            if (IsServer) NetworkCurrentHealth.Value = value;
        }
    }
    public float MaxHealth => IsSpawned ? NetworkMaxHealth.Value : maxHealth;
    public bool IsDead { get; private set; }
    public bool IsTimedInvincible => IsSpawned ? _serverTimedInvincible.Value : _localTimedInvincible;
    public bool IsInvincible
    {
        get => _manualInvincible
            || _matchStartProtected
            || HasActiveInvincibilitySource()
            || IsTimedInvincible
            || (IsServer && Time.unscaledTime < _serverOwnerInvincibleUntil);
        set => _manualInvincible = value;
    }
    public bool IsClearProtected => clearProtected.Value;

    #region C# Actions (스크립트용 이벤트)
    public event System.Action<float, float> OnHealthChanged; // (현재 체력, 최대 체력)
    public event System.Action<DamageInfo> OnDamageTaken;     // (피격 정보)
    public event System.Action<float> OnHealed;               // (치유량)
    public event System.Action<DamageInfo> OnDeath;           // (사망 피격 정보)
    #endregion

    #region Unity Events (인스펙터 바인딩용 이벤트)
    [System.Serializable] public class HealthChangedEvent : UnityEvent<float, float> { }
    [System.Serializable] public class DamageTakenEvent : UnityEvent<DamageInfo> { }
    [System.Serializable] public class HealedEvent : UnityEvent<float> { }
    [System.Serializable] public class DeathEvent : UnityEvent<DamageInfo> { }

    [Header("Events")]
    [SerializeField] private HealthChangedEvent onHealthChangedUnityEvent;
    [SerializeField] private DamageTakenEvent onDamageTakenUnityEvent;
    [SerializeField] private HealedEvent onHealedUnityEvent;
    [SerializeField] private DeathEvent onDeathUnityEvent;
    #endregion

    private void OnEnable()
    {
        GroundIndicatorMaskFeature.MarkExcludedHierarchy(gameObject);
        HitFlashEffect.EnsureForHealth(this);
    }

    public override void OnNetworkSpawn()
    {
        ClearInvincibilityState();

        if (IsServer)
        {
            clearProtected.Value = false;
            _serverTimedInvincible.Value = false;
            _serverTimedInvincibleUntil = 0f;
            NetworkMaxHealth.Value = maxHealth;
            ResetHealth();
        }

        // 체력 변경 시 UI 등 업데이트 트리거
        NetworkCurrentHealth.OnValueChanged -= HandleNetworkCurrentHealthChanged;
        NetworkCurrentHealth.OnValueChanged += HandleNetworkCurrentHealthChanged;
        NetworkMaxHealth.OnValueChanged -= HandleNetworkMaxHealthChanged;
        NetworkMaxHealth.OnValueChanged += HandleNetworkMaxHealthChanged;
        
        // 스폰 시점에 현재 체력 UI 동기화
        OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);
        onHealthChangedUnityEvent?.Invoke(CurrentHealth, MaxHealth);
    }

    private void HandleNetworkCurrentHealthChanged(float oldValue, float newValue)
    {
        if (newValue > 0f) IsDead = false;
        OnHealthChanged?.Invoke(newValue, MaxHealth);
        onHealthChangedUnityEvent?.Invoke(newValue, MaxHealth);
    }

    private void HandleNetworkMaxHealthChanged(float oldValue, float newValue)
    {
        OnHealthChanged?.Invoke(CurrentHealth, newValue);
        onHealthChangedUnityEvent?.Invoke(CurrentHealth, newValue);
    }

    public override void OnNetworkDespawn()
    {
        NetworkCurrentHealth.OnValueChanged -= HandleNetworkCurrentHealthChanged;
        NetworkMaxHealth.OnValueChanged -= HandleNetworkMaxHealthChanged;
        _matchStartProtected = false;
        ClearInvincibilityState();
        base.OnNetworkDespawn();
    }

    private void Update()
    {
        if (_serverTimedInvincibleUntil <= 0f) return;
        bool isOnline = IsSpawned && NetworkManager != null && NetworkManager.IsListening;
        if (isOnline && !IsServer) return;

        if (Time.time >= _serverTimedInvincibleUntil)
        {
            _serverTimedInvincibleUntil = 0f;
            _localTimedInvincible = false;
            if (isOnline)
            {
                _serverTimedInvincible.Value = false;
            }
        }
    }

    /// <summary>
    /// 대미지를 입히는 메서드입니다. (서버에서만 실행)
    /// </summary>
    public void TakeDamage(DamageInfo damageInfo)
    {
        if (IsInvincible || IsClearProtected) return; // 구르기 무적 종료가 클리어 보호를 해제하지 않습니다.
        if (!IsServer) return; // 서버만 데미지 처리 가능
        if (IsDead) return;
        if (damageInfo.amount <= 0) return;

        // 공격 주체(hitSourceKey)별 서버 측 피격 쿨타임 확인
        if (damageInfo.hitSourceKey != 0 && damageInfo.hitCooldown > 0f)
        {
            if (_serverHitCooldownUntil.TryGetValue(damageInfo.hitSourceKey, out float nextTime)
                && Time.time < nextTime)
            {
                return;
            }
            _serverHitCooldownUntil[damageInfo.hitSourceKey] = Time.time + damageInfo.hitCooldown;
        }

        CurrentHealth -= damageInfo.amount;
        
        // 특수 디버프/버프 적용
        if (damageInfo.buffId > 0)
        {
            BuffController buffController = GetComponent<BuffController>();
            if (buffController != null)
            {
                int slotIndex = 0;
                PlayerController pc = GetComponent<PlayerController>();
                if (pc != null)
                {
                    slotIndex = pc.ActiveSlotIndex;
                }
                buffController.AddSlotBuff(slotIndex, damageInfo.buffId);
            }
        }

        // 서버측 이벤트 호출
        OnDamageTaken?.Invoke(damageInfo);
        onDamageTakenUnityEvent?.Invoke(damageInfo);

        // 클라이언트들에게 피격 연출(이벤트)을 재생하라고 명령
        if (IsSpawned) TakeDamageClientRpc(damageInfo.amount, damageInfo.hitPoint, damageInfo.hitNormal, damageInfo.isWeakPoint);

        if (CurrentHealth <= 0)
        {
            CurrentHealth = 0;
            Die(damageInfo);
        }
    }

    /// <summary>탈출 확정 시 서버가 부여하며, 다음 네트워크 스폰까지 유지합니다.</summary>
    public void GrantClearProtection()
    {
        if (!IsServer)
        {
            Debug.LogError($"[Health] 클리어 보호는 서버에서 부여해야 합니다: {name}", this);
            return;
        }
        clearProtected.Value = true;
    }

    /// <summary>동시 매치 시작 대기 구간 동안 피격 보호 상태를 설정합니다.</summary>
    public void SetMatchStartProtected(bool active)
    {
        _matchStartProtected = active;
    }

    /// <summary>
    /// 소스별로 무적 상태를 독립 등록·해제합니다. 오너 클라이언트가 원격 접속 중이면 서버에도 동기화합니다.
    /// </summary>
    public void SetInvincible(UnityEngine.Object source, bool active, float maxServerDuration = DefaultOwnerInvincibleTimeout)
    {
        if (ReferenceEquals(source, null)) return;
        PruneInvalidInvincibilitySources();

        if (active)
        {
            if (source == null) return;
            if (IsSpawned && !IsOwner) return;

            float clamped = Mathf.Clamp(
                maxServerDuration > 0f ? maxServerDuration : DefaultOwnerInvincibleTimeout,
                0.1f,
                MaxOwnerInvincibleTimeout);
            _invincibilitySources[source] = Time.unscaledTime + clamped;

            if (IsServer && IsOwner)
            {
                _serverOwnerInvincibleUntil = 0f;
            }
            else if (IsSpawned && IsOwner && !IsServer && NetworkManager != null && NetworkManager.IsListening)
            {
                SyncOwnerInvincibleServerRpc(true, GetRemainingServerInvincibleDuration());
            }
        }
        else
        {
            bool removed = _invincibilitySources.Remove(source);
            if (!removed) return;

            if (IsSpawned && IsOwner && !IsServer && NetworkManager != null && NetworkManager.IsListening)
            {
                float remaining = GetRemainingServerInvincibleDuration();
                SyncOwnerInvincibleServerRpc(remaining > 0f, remaining);
            }
        }
    }

    /// <summary>
    /// 서버 주도 시간제 무적을 부여합니다. (예: 사망 후 캐릭터 교대 무적)
    /// </summary>
    public void GrantTimedInvincibility(float duration)
    {
        if (IsDead || duration <= 0f) return;
        bool isOnline = IsSpawned && NetworkManager != null && NetworkManager.IsListening;
        if (isOnline && !IsServer) return;

        float clamped = Mathf.Clamp(duration, 0.1f, MaxOwnerInvincibleTimeout);
        _serverTimedInvincibleUntil = Mathf.Max(_serverTimedInvincibleUntil, Time.time + clamped);
        if (isOnline)
        {
            _serverTimedInvincible.Value = true;
        }
        else
        {
            _localTimedInvincible = true;
        }
    }

    /// <summary>
    /// 서버가 원격 클라이언트의 궁극기 발동을 수락한 직후 왕복 지연 동안의 피격 공백을 방지하기 위한 유예 무적을 부여합니다.
    /// </summary>
    public void GrantServerInvincibilityWindow(float duration)
    {
        if (!IsServer || IsOwner || IsDead) return;
        float clamped = Mathf.Clamp(duration, 0f, MaxOwnerInvincibleTimeout);
        if (clamped <= 0f) return;
        _serverOwnerInvincibleUntil = Mathf.Max(_serverOwnerInvincibleUntil, Time.unscaledTime + clamped);
    }

    /// <summary>캐릭터 슬롯 교체 등 서버 주도 중단 시 오너 동기화 유예 무적을 즉시 해제합니다.</summary>
    public void ClearServerInvincibilityWindow()
    {
        if (!IsServer) return;
        _serverOwnerInvincibleUntil = 0f;
    }

    /// <summary>오너 클라이언트가 보유 중인 현재 무적 소스 상태를 서버에 즉시 재동기화합니다.</summary>
    public void SyncOwnerInvincibilityToServer()
    {
        if (!IsSpawned || !IsOwner || IsServer || NetworkManager == null || !NetworkManager.IsListening) return;
        PruneInvalidInvincibilitySources();
        float remaining = GetRemainingServerInvincibleDuration();
        SyncOwnerInvincibleServerRpc(remaining > 0f, remaining);
    }

    [ServerRpc]
    private void SyncOwnerInvincibleServerRpc(bool active, float maxDuration)
    {
        if (!active || IsDead || maxDuration <= 0f)
        {
            _serverOwnerInvincibleUntil = 0f;
            return;
        }
        _serverOwnerInvincibleUntil = Time.unscaledTime + Mathf.Clamp(maxDuration, 0.1f, MaxOwnerInvincibleTimeout);
    }

    private bool HasActiveInvincibilitySource()
    {
        foreach (var pair in _invincibilitySources)
        {
            if (pair.Key != null) return true;
        }
        return false;
    }

    private void PruneInvalidInvincibilitySources()
    {
        if (_invincibilitySources.Count == 0) return;
        _staleInvincibilitySources.Clear();
        foreach (var pair in _invincibilitySources)
        {
            if (pair.Key == null) _staleInvincibilitySources.Add(pair.Key);
        }
        for (int i = 0; i < _staleInvincibilitySources.Count; i++)
        {
            _invincibilitySources.Remove(_staleInvincibilitySources[i]);
        }
        _staleInvincibilitySources.Clear();
    }

    private float GetRemainingServerInvincibleDuration()
    {
        float maxRemaining = 0f;
        float now = Time.unscaledTime;
        foreach (var pair in _invincibilitySources)
        {
            if (pair.Key == null) continue;
            float remaining = Mathf.Max(0.25f, pair.Value - now);
            if (remaining > maxRemaining) maxRemaining = remaining;
        }
        return Mathf.Clamp(maxRemaining, 0f, MaxOwnerInvincibleTimeout);
    }

    private void ClearInvincibilityState()
    {
        _manualInvincible = false;
        _invincibilitySources.Clear();
        _staleInvincibilitySources.Clear();
        _serverOwnerInvincibleUntil = 0f;
        _serverTimedInvincibleUntil = 0f;
        _localTimedInvincible = false;
        if (IsServer && IsSpawned)
        {
            _serverTimedInvincible.Value = false;
        }
    }

    [ClientRpc]
    private void TakeDamageClientRpc(float amount, Vector3 hitPoint, Vector3 hitNormal, bool isWeakPoint)
    {
        if (IsServer) return; // 서버는 위에서 이미 처리했음

        DamageInfo clientInfo = new DamageInfo(amount, null, hitPoint, hitNormal, isWeakPoint: isWeakPoint);
        OnDamageTaken?.Invoke(clientInfo);
        onDamageTakenUnityEvent?.Invoke(clientInfo);
    }

    /// <summary>
    /// 체력을 회복시키는 메서드입니다. (서버 전용)
    /// </summary>
    public void Heal(float amount)
    {
        if (!IsServer) return;
        if (IsDead) return;
        if (amount <= 0) return;

        // BuffController가 있다면 힐량 증폭 배율을 적용
        BuffController buffController = GetComponent<BuffController>();
        if (buffController != null)
        {
            // 이 Health 컴포넌트가 부착된 엔티티가 플레이어라면,
            // 현재 활성화된 슬롯의 인덱스를 알아야 하지만, Health 컴포넌트 입장에서는 범용적으로 
            // 0번 슬롯(기본)을 참조하거나 PlayerController를 통해 활성 슬롯을 가져옵니다.
            int activeSlot = 0;
            PlayerController pc = GetComponent<PlayerController>();
            if (pc != null)
            {
                activeSlot = pc.ActiveSlotIndex;
            }
            float multiplier = buffController.GetTotalHealMultiplier(activeSlot);
            amount *= multiplier;
        }

        CurrentHealth += amount;
        if (CurrentHealth > maxHealth)
        {
            CurrentHealth = maxHealth;
        }

        OnHealed?.Invoke(amount);
        onHealedUnityEvent?.Invoke(amount);
    }

    /// <summary>
    /// 클라이언트(IsOwner) 측 물리 충돌 판정에서 특정 공격 주체(sourceKey)에 대한 피격 쿨타임을 확인합니다.
    /// </summary>
    public bool CanTakeLocalHitFrom(long sourceKey)
    {
        if (IsDead || IsInvincible || IsClearProtected) return false;
        if (sourceKey == 0) return true;
        return !_localHitCooldownUntil.TryGetValue(sourceKey, out float nextTime) || Time.time >= nextTime;
    }

    /// <summary>
    /// 클라이언트(IsOwner) 측 물리 충돌 판정에서 쿨타임을 확인하고 즉시 등록합니다.
    /// 서버의 TakeDamage 쿨타임 테이블(_serverHitCooldownUntil)과 분리되어 있어 Host(IsOwner && IsServer)에서도 이중 차단되지 않습니다.
    /// </summary>
    public bool TryConsumeLocalHitCooldown(long sourceKey, float cooldown)
    {
        if (!CanTakeLocalHitFrom(sourceKey)) return false;
        if (sourceKey != 0 && cooldown > 0f)
        {
            _localHitCooldownUntil[sourceKey] = Time.time + cooldown;
        }
        return true;
    }

    /// <summary>
    /// 체력을 최대치로 초기화하고 사망 플래그를 해제합니다. (서버 전용)
    /// </summary>
    public void ResetHealth()
    {
        _serverHitCooldownUntil.Clear();
        _localHitCooldownUntil.Clear();
        ClearInvincibilityState();
        if (!IsServer) return;
        IsDead = false;
        CurrentHealth = maxHealth;
    }

    /// <summary>
    /// 강제로 체력과 최대 체력을 설정합니다. (서버 전용)
    /// </summary>
    public void SetHealth(float hp, float maxHp)
    {
        if (!IsServer) return;
        bool wasDead = IsDead;
        maxHealth = maxHp;
        if (IsSpawned) NetworkMaxHealth.Value = maxHp;
        CurrentHealth = Mathf.Clamp(hp, 0f, maxHealth);
        if (CurrentHealth <= 0f && !wasDead && GetComponent<PlayerController>() != null)
            Die(new DamageInfo(0f, null, transform.position, Vector3.up));
        else
            IsDead = CurrentHealth <= 0f;
    }

    /// <summary>
    /// 사망 처리를 수행합니다. (서버 내부용)
    /// </summary>
    private void Die(DamageInfo damageInfo)
    {
        IsDead = true;
        _matchStartProtected = false;
        ClearInvincibilityState();

        OnDeath?.Invoke(damageInfo);
        onDeathUnityEvent?.Invoke(damageInfo);

        if (IsSpawned) DieClientRpc();

        if (destroyOnDeath && IsServer)
        {
            // NetworkObject는 파괴되면 클라이언트에서도 자동으로 제거됩니다.
            GetComponent<NetworkObject>()?.Despawn();
            Destroy(gameObject, destroyDelay);
        }
    }

    [ClientRpc]
    private void DieClientRpc()
    {
        if (IsServer) return;
        IsDead = true;
        _matchStartProtected = false;
        ClearInvincibilityState();
        DamageInfo clientInfo = new DamageInfo(0, null, transform.position, Vector3.up);
        OnDeath?.Invoke(clientInfo);
        onDeathUnityEvent?.Invoke(clientInfo);
    }

    public virtual void PlayDeathAnimation()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.SetBool("IsDeath", true);
        }
    }

    public virtual void DeathAnimationDone()
    {
        if (IsServer)
        {
            GetComponent<NetworkObject>()?.Despawn();
        }
        Destroy(gameObject);
    }

    private void OnValidate()
    {
        if (maxHealth < 0) maxHealth = 0;

        // 플레이 모드에서 인스펙터로 체력을 직접 수정할 경우 이벤트를 발생시켜 UI 등을 동기화합니다.
        if (Application.isPlaying && IsServer)
        {
            // OnValidate에서는 NetworkVariable 할당이 문제를 일으킬 수 있으므로 주의
        }
    }
}
