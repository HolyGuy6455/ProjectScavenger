using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using System.Collections.Generic;
using Scavenger.Audio;

/// <summary>
/// 쿼터뷰 캐릭터 이동 스크립트
/// Unity Input System을 통해 키보드(WASD/화살표), 게임패드(XInput), 안드로이드 가상 조이스틱을 지원합니다.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : NetworkBehaviour, IShooterAnimationReceiver
{
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float rotationSpeed = 720f;
    private const float MovementAnimDampTime = 0.08f;

    [Header("Vertical Physics")]
    [SerializeField, Min(0f)] private float extraGravity = 25f;
    [SerializeField, Min(1f)] private float maxFallSpeed = 30f;
    [SerializeField, Min(0f)] private float groundStickDistance = 0.28f;
    [SerializeField, Min(0f)] private float groundStickSpeed = 8f;
    [SerializeField] private float fallRescueMinY = -20f;
    [SerializeField, Min(0f)] private float fallRescueCooldown = 1.5f;

    private float _nextFallRescueTime;
    
    [Header("Combat")]
    [SerializeField] private Shooter shooter;

    [Header("Animation")]
    [SerializeField] private Animator _animator;

    [Header("Character Position")]
    [SerializeField] private Transform _prefabsPosition;

    private Rigidbody _rb;
    private PlayerInputActions _inputActions;
    private Vector2 _keyboardInput;
    private Vector2 _joystickInput;
    private Vector2 _joystickRotationInput;
    public Vector2 JoystickRotationInput => _joystickRotationInput;
    private bool _isShooting = false;
    private bool _isCinematicPlaying = false;
    private bool _isRolling = false;
    private Coroutine _cinematicRoutine;
    private CharacterAnimationPresenter _animationPresenter;
    private CharacterCinematicController _activeCinematicController;
    private int _cinematicCameraToken;
    private int _cinematicAnimationToken;
    private SoundHandle _cinematicSoundHandle;
    private System.Action _cinematicOnComplete;
    private System.Action _cinematicOnCancelled;
    private Coroutine _rollRoutine;
    private Coroutine _remoteRollRoutine;
    private int _remoteRollPlayback;
    private Vector3 _knockbackDirection;
    private float _knockbackSpeed;
    private float _knockbackDuration;
    private float _knockbackEndTime;
    private bool _deathHandled;
    private bool _interruptingPresentation;
    public int PresentationVersion => _presentationInterruptionVersion;
    public bool IsDeathPresented => _deathHandled;
    public bool IsWaitingForDeathAnimation { get; private set; }
    public event System.Action PresentationInterrupted;
    private int _presentationInterruptionVersion;
    public bool IsRolling => _isRolling || _netIsRolling.Value;
    private readonly HashSet<UnityEngine.Object> _cinematicInputLocks = new HashSet<UnityEngine.Object>();
    public bool HasCleared => _health != null && _health.IsClearProtected;
    public bool IsInputLocked => _deathHandled || HasCleared || _isCinematicPlaying || _cinematicInputLocks.Count > 0
        || (IsSpawned && !IsMatchReadyForGameplay)
        || (IsOwner && IsSpawned && !IsLoadingReady)
        || (IsOwner && IsSpawned && !IsServer && _receivedStateSlot != ActiveSlotIndex);
    public bool CanChangeCharacter => (!IsInputLocked || IsAwaitingManualRevive)
        && !(GetActiveUltimateSkill()?.IsPresentationPlaying ?? false)
        && !IsControlOverrideBlockingCharacterSwitch();
    private Health _health;
    private BuffController _buffController;
    private PlayerCollisionMover _collisionMover;
    private SectorIndicator _sectorIndicator;
    public SectorIndicator SectorIndicator => _sectorIndicator;
    private readonly List<ICharacterControlOverride> _controlOverrideBuffer = new List<ICharacterControlOverride>(4);
    private float _footstepNoiseMultiplier = 1f;

    /// <summary>발소리 오디오 및 AI 소음 반경 배율입니다. 0이면 발소리가 무음이 됩니다.</summary>
    public float FootstepNoiseMultiplier
    {
        get => _footstepNoiseMultiplier;
        set => _footstepNoiseMultiplier = Mathf.Max(0f, value);
    }

    // 네트워크 동기화를 위한 변수 (오너가 쓰고 모두가 읽음)
    private static readonly List<PlayerController> s_activePlayers = new List<PlayerController>();
    public static IReadOnlyList<PlayerController> ActivePlayers => s_activePlayers;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetActivePlayersRegistry() => s_activePlayers.Clear();

    private NetworkVariable<bool> _netIsEliminated = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public bool IsEliminated => IsSpawned ? _netIsEliminated.Value : IsLocallyEliminated();

    private bool IsLocallyEliminated() =>
        _deathHandled
        && !IsWaitingForDeathAnimation
        && (_health == null || _health.IsDead || _health.CurrentHealth <= 0f)
        && !HasLivingReserveCharacter();

    private void RefreshServerEliminatedState()
    {
        if (!IsServer || !IsSpawned) return;
        bool eliminated = IsLocallyEliminated();
        if (_netIsEliminated.Value != eliminated)
        {
            _netIsEliminated.Value = eliminated;
        }
    }

    public string GetDisplayName()
    {
        var allySpawner = GetComponent<OffScreenAllySpawner>();
        if (allySpawner != null && allySpawner.NetPlayerName.Value.Length > 0)
        {
            return allySpawner.NetPlayerName.Value.ToString();
        }
        string localized = LocalizationManager.Get("UI_SPECTATOR_FALLBACK_PLAYER", OwnerClientId + 1);
        return !string.IsNullOrEmpty(localized) && !localized.StartsWith("#", System.StringComparison.Ordinal)
            ? localized
            : $"Player {OwnerClientId + 1}";
    }

    private NetworkVariable<Vector2> _netAnimInput = new NetworkVariable<Vector2>(Vector2.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Remote clients also suppress walking sounds while the owner is rolling.
    private NetworkVariable<bool> _netIsRolling = new NetworkVariable<bool>(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> _netAutoSwitchOnDeath = new NetworkVariable<bool>(
        Scavenger.Manager.SettingManager.DefaultAutoSwitchOnDeath,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);
    private bool IsAutoSwitchOnDeathEnabled => IsSpawned
        ? _netAutoSwitchOnDeath.Value
        : Scavenger.Manager.SettingManager.AutoSwitchOnDeath;
    
    // 캐릭터 동적 교체를 위한 변수
    private NetworkVariable<int> _activeSlotIndex = new NetworkVariable<int>(0);
    public int ActiveSlotIndex => _activeSlotIndex.Value;
    private readonly CharacterState[] _characterStates = new CharacterState[4];
    private int _receivedStateSlot = -1;
    private float _nextStateSync;
    
    private GameObject[] _characterModels = new GameObject[4];
    
    public struct CharacterDeckData : INetworkSerializable, System.IEquatable<CharacterDeckData>
    {
        public int char1;
        public int char2;
        public int char3;
        public int char4;
        public int lvl1;
        public int lvl2;
        public int lvl3;
        public int lvl4;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref char1);
            serializer.SerializeValue(ref char2);
            serializer.SerializeValue(ref char3);
            serializer.SerializeValue(ref char4);
            serializer.SerializeValue(ref lvl1);
            serializer.SerializeValue(ref lvl2);
            serializer.SerializeValue(ref lvl3);
            serializer.SerializeValue(ref lvl4);
        }

        public bool Equals(CharacterDeckData other)
        {
            return char1 == other.char1 && char2 == other.char2 && char3 == other.char3 && char4 == other.char4
                && lvl1 == other.lvl1 && lvl2 == other.lvl2 && lvl3 == other.lvl3 && lvl4 == other.lvl4;
        }

        public int GetCharId(int index)
        {
            switch (index)
            {
                case 0: return char1;
                case 1: return char2;
                case 2: return char3;
                case 3: return char4;
                default: return 0;
            }
        }

        public int GetCharLevel(int index)
        {
            int raw = index switch
            {
                0 => lvl1,
                1 => lvl2,
                2 => lvl3,
                3 => lvl4,
                _ => 1
            };
            return Mathf.Max(1, raw);
        }
    }

    // Owner 권한으로 작성하여, 클라이언트가 자신의 MatchToken을 기반으로 직접 세팅하도록 합니다.
    private NetworkVariable<CharacterDeckData> _netSquadCharIds = new NetworkVariable<CharacterDeckData>(
        new CharacterDeckData { char1 = 1, char2 = 2, char3 = 3, char4 = 4, lvl1 = 1, lvl2 = 1, lvl3 = 1, lvl4 = 1 }, 
        NetworkVariableReadPermission.Everyone, 
        NetworkVariableWritePermission.Server);

        public CharacterDeckData GetLocalDeck()
    {
        return _netSquadCharIds.Value;
    }

    public void ServerInitializeDeck(CharacterDeckData deckData)
    {
        if (IsServer)
        {
            _netSquadCharIds.Value = deckData;
            Debug.Log($"[PlayerController] 서버 주도 덱 초기화 완료: {deckData.char1}(Lv.{deckData.GetCharLevel(0)}), {deckData.char2}(Lv.{deckData.GetCharLevel(1)}), {deckData.char3}(Lv.{deckData.GetCharLevel(2)}), {deckData.char4}(Lv.{deckData.GetCharLevel(3)})");
        }
    }

    private static float ResolveCharacterMaxHealth(int charId, int level)
    {
        var charLvl = DataManager.Instance != null ? DataManager.Instance.GetCharLvlData(charId, level) : null;
        return charLvl != null && charLvl.hp > 0 ? charLvl.hp : 100f;
    }

    public int GetCharacterLevel(int charId)
    {
        if (charId <= 0) return 1;
        var deck = _netSquadCharIds.Value;
        for (int i = 0; i < 4; i++)
        {
            if (deck.GetCharId(i) == charId)
            {
                return deck.GetCharLevel(i);
            }
        }
        return 1;
    }

    public float GetCharacterAttackMultiplier(int charId)
    {
        if (charId <= 0 || DataManager.Instance == null) return 1f;
        int lvl = GetCharacterLevel(charId);
        var lv1 = DataManager.Instance.GetCharLvlData(charId, 1);
        var cur = DataManager.Instance.GetCharLvlData(charId, lvl);
        if (lv1 != null && lv1.atk > 0 && cur != null && cur.atk > 0)
        {
            return (float)cur.atk / lv1.atk;
        }
        return 1f;
    }

    public float GetActiveAttackMultiplier()
    {
        return GetCharacterAttackMultiplier(_netSquadCharIds.Value.GetCharId(ActiveSlotIndex));
    }

    public static PlayerController LocalInstance { get; private set; }
    private bool _spawnPositionReady;
    private bool _cameraAndUIReady;
    public bool IsLoadingReady => IsSpawned && IsOwner && _spawnPositionReady && _cameraAndUIReady
        && _characterModels[ActiveSlotIndex] != null
        && (IsServer || _receivedStateSlot == ActiveSlotIndex);
    public bool HasAssignedSpawnPosition { get; private set; }
    public Vector3 AssignedSpawnPosition { get; private set; }

    private readonly NetworkVariable<Scavenger.Network.MatchStartSyncData> _netMatchStart =
        new NetworkVariable<Scavenger.Network.MatchStartSyncData>(
            new Scavenger.Network.MatchStartSyncData
            {
                IsBarrierActive = false,
                IsMatchStarted = true,
                ReadyCount = 0,
                ExpectedCount = 1
            },
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
    private bool _reportedLoadingReady;
    public bool IsMatchReadyForGameplay => !IsSpawned || !_netMatchStart.Value.IsBarrierActive || _netMatchStart.Value.IsMatchStarted;
    public Scavenger.Network.MatchStartSyncData MatchStartStatus => _netMatchStart.Value;

    public void ServerSetMatchStartSync(Scavenger.Network.MatchStartSyncData data)
    {
        if (!IsServer) return;
        _netMatchStart.Value = data;
        ApplyMatchStartProtection(data);
    }

    private void OnMatchStartSyncChanged(Scavenger.Network.MatchStartSyncData previousValue, Scavenger.Network.MatchStartSyncData newValue)
    {
        ApplyMatchStartProtection(newValue);
        if (newValue.IsBarrierActive && !newValue.IsMatchStarted)
        {
            ClearGameplayInput();
        }
    }

    private void ApplyMatchStartProtection(Scavenger.Network.MatchStartSyncData data)
    {
        if (_health == null) _health = GetComponent<Health>();
        if (_health != null)
        {
            _health.SetMatchStartProtected(data.IsBarrierActive && !data.IsMatchStarted);
        }
    }

    /// <summary>로컬 로딩 완료를 서버의 동시 시작 배리어에 1회 보고합니다.</summary>
    public void NotifyLocalLoadingComplete()
    {
        if (!IsOwner || !IsSpawned || _reportedLoadingReady) return;
        _reportedLoadingReady = true;
        if (IsServer)
        {
            Scavenger.Network.MatchStartCoordinator.MarkClientReady(OwnerClientId);
        }
        else
        {
            ReportClientLoadingReadyServerRpc();
        }
    }

    [ServerRpc]
    private void ReportClientLoadingReadyServerRpc()
    {
        Scavenger.Network.MatchStartCoordinator.MarkClientReady(OwnerClientId);
    }

    public void SetCinematicInputLocked(UnityEngine.Object source, bool locked)
    {
        if (ReferenceEquals(source, null)) return;

        if (locked)
        {
            ResolveItemUseController()?.CancelItemUse();
            if (source != null && _cinematicInputLocks.Add(source))
            {
                ClearGameplayInput();
            }
        }
        else
        {
            _cinematicInputLocks.Remove(source);
        }
    }

    private void ClearGameplayInput()
    {
        _keyboardInput = Vector2.zero;
        _joystickInput = Vector2.zero;
        _joystickRotationInput = Vector2.zero;
        _isShooting = false;
        if (shooter == null) shooter = GetComponent<Shooter>();
        if (shooter != null) shooter.SetTrigger(false);
        if (IsOwner && IsSpawned) _netAnimInput.Value = Vector2.zero;
        GetAnimationPresenter()?.SetMovement(Vector2.zero);
        if (_rb != null && !_rb.isKinematic)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
        if (_sectorIndicator != null) _sectorIndicator.Hide();
    }

    public void StopWeaponForSkillAim()
    {
        _isShooting = false;
        if (shooter == null) shooter = GetComponent<Shooter>();
        if (shooter != null) shooter.SetTrigger(false);
        if (_sectorIndicator != null) _sectorIndicator.Hide();
    }

    public void DrawAimCircleIndicator(Vector3 worldPoint, float radius)
    {
        if (_sectorIndicator == null) return;
        _sectorIndicator.DrawCircle(radius, worldPoint);
    }

    private void CollectControlOverrides(List<ICharacterControlOverride> results)
    {
        results.Clear();
        GameObject activeModel = GetActiveCharacterModel();
        if (activeModel != null)
        {
            var modelOverrides = activeModel.GetComponents<ICharacterControlOverride>();
            for (int i = 0; i < modelOverrides.Length; i++)
            {
                if (modelOverrides[i] != null) results.Add(modelOverrides[i]);
            }
        }
        var rootOverrides = GetComponents<ICharacterControlOverride>();
        for (int i = 0; i < rootOverrides.Length; i++)
        {
            if (rootOverrides[i] != null) results.Add(rootOverrides[i]);
        }
    }

    private bool IsControlOverrideBlockingCharacterSwitch()
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive && ov.BlocksCharacterSwitch) return true;
        }
        return false;
    }

    private bool IsControlOverrideBlockingRoll()
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive && ov.BlocksRoll) return true;
        }
        return false;
    }

    private bool IsControlOverrideBlockingHitAnimation()
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive && ov.BlocksHitAnimation) return true;
        }
        return false;
    }

    private bool IsControlOverrideDeferringDeathAnimation()
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsDeferringDeathAnimation) return true;
        }
        return false;
    }

    private void NotifyControlOverridesBeforeRoll()
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            _controlOverrideBuffer[i].OnBeforeRoll(this);
        }
    }

    private bool TryBeginCustomDeathSequence(System.Action playDefaultDeath)
    {
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive && ov.TryHandleCustomDeathSequence(this, playDefaultDeath))
            {
                return true;
            }
        }
        return false;
    }

    private void Awake()
    {
        if (shooter == null) shooter = GetComponent<Shooter>();
        if (shooter != null) shooter.Target = BulletTarget.Enemy;
        _rb = GetComponent<Rigidbody>();
        if (_rb != null && !_rb.isKinematic)
        {
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }
        _collisionMover = new PlayerCollisionMover(transform, _rb, GetComponent<CapsuleCollider>());
        _health = GetComponent<Health>();
        _buffController = GetComponent<BuffController>();
        // Awake에서는 InputSystem을 미리 생성해둡니다.
        _inputActions = new PlayerInputActions();
    }

    private void OnEnable()
    {
        if (_health == null) _health = GetComponent<Health>();
        if (_health == null) return;
        _health.OnDeath += HandleDeath;
        _health.OnDamageTaken += HandleDamage;
        _health.OnHealthChanged += HandleCharacterHealthChanged;
    }

    private void OnDisable()
    {
        _knockbackDuration = 0f;
        _knockbackEndTime = 0f;
        IsWaitingForDeathAnimation = false;
        _collisionMover?.ResetSafePosition();
        if (_health != null)
        {
            _health.OnDeath -= HandleDeath;
            _health.OnDamageTaken -= HandleDamage;
            _health.OnHealthChanged -= HandleCharacterHealthChanged;
        }
        CancelGameplayActions();
        InterruptPresentation();
    }

    private void HandleDamage(DamageInfo damage)
    {
        if (_health != null)
        {
            Vector3 hitPos = damage.hitPoint != Vector3.zero ? damage.hitPoint : transform.position;
            SoundManager.PlayAt(SoundKey.CharacterHit, hitPos);
        }
        var presenter = GetAnimationPresenter();
        if (presenter == null || !presenter.HandlesDamageAnimations || IsInputLocked || IsRolling) return;
        if (_health != null && (_health.IsDead || _health.CurrentHealth <= 0f)) return;
        if (IsControlOverrideBlockingHitAnimation()) return;
        var ultimate = GetActiveUltimateSkill();
        if (ultimate != null && ultimate.IsPresentationPlaying) return;
        var skills = GetComponent<PlayerSkillController>();
        bool reloading = (shooter != null && shooter.IsReloading) || (skills != null && skills.IsReloading());
        presenter.PlayHit(reloading);
    }

    private void HandleDeath(DamageInfo damage)
    {
        if (_deathHandled) return;
        _deathHandled = true;
        SoundManager.PlayAt(SoundKey.CharacterDeath, transform.position);
        IsWaitingForDeathAnimation = true;
        CancelGameplayActions();
        if (!TryBeginCustomDeathSequence(() =>
            {
                SetCinematicInputLocked(this, true);
                GetAnimationPresenter()?.PlayDeath();
            }))
        {
            SetCinematicInputLocked(this, true);
            InterruptPresentation();
            GetAnimationPresenter()?.PlayDeath();
        }
        RefreshLocalParty();
        SendCharacterStates();
    }

    private void UpdateDeathAnimation()
    {
        if (!IsWaitingForDeathAnimation
            || IsControlOverrideDeferringDeathAnimation()
            || GetAnimationPresenter()?.IsDeathAnimationPlaying == true) return;
        if (IsServer)
        {
            if (IsAutoSwitchOnDeathEnabled)
            {
                TrySwitchToLivingCharacter();
            }
            else
            {
                FinalizeManualReviveWaitOnServer();
            }
        }
        IsWaitingForDeathAnimation = false;
        RefreshServerEliminatedState();
    }

    private void FinalizeManualReviveWaitOnServer()
    {
        if (!IsServer || _health.CurrentHealth > 0f) return;
        if (_characterStates[ActiveSlotIndex] != null)
        {
            _characterStates[ActiveSlotIndex].currentHealth = 0f;
        }
        RefreshLocalParty();
        SendCharacterStates();
    }

    public bool HasLivingReserveCharacter()
    {
        for (int i = 0; i < _characterStates.Length; i++)
        {
            if (i == ActiveSlotIndex) continue;
            if (_characterStates[i] != null && _characterStates[i].currentHealth > 0f)
                return true;
        }
        return false;
    }

    private bool HasNonSelfCinematicLock()
    {
        foreach (var lockOwner in _cinematicInputLocks)
        {
            if (!ReferenceEquals(lockOwner, this)) return true;
        }
        return false;
    }

    public bool IsAwaitingManualRevive =>
        _deathHandled
        && !IsWaitingForDeathAnimation
        && !HasCleared
        && !_isCinematicPlaying
        && !HasNonSelfCinematicLock()
        && (!IsSpawned || IsMatchReadyForGameplay)
        && (!IsOwner || !IsSpawned || IsLoadingReady)
        && (!IsOwner || !IsSpawned || IsServer || _receivedStateSlot == ActiveSlotIndex)
        && (Scavenger.Manager.GameFlowManager.Instance == null
            || Scavenger.Manager.GameFlowManager.Instance.CurrentState == Scavenger.Manager.GameResultState.None)
        && (_health == null || _health.IsDead || _health.CurrentHealth <= 0f)
        && HasLivingReserveCharacter();

    private void CancelGameplayActions()
    {
        ResolveItemUseController()?.CancelItemUse();
        if (shooter == null) shooter = GetComponent<Shooter>();
        if (shooter != null)
        {
            shooter.SetTrigger(false);
            shooter.CancelReload();
        }
        GetComponent<PlayerSkillController>()?.CancelActiveActions();
        StopRoll();
    }

    private void StopRoll()
    {
        bool wasOwnerRolling = _isRolling;
        if (_rollRoutine != null) StopCoroutine(_rollRoutine);
        _rollRoutine = null;
        if (_health != null) _health.SetInvincible(this, false);
        PlayerCollisionMover.ZeroHorizontalVelocity(_rb);
        SetRolling(false);
        StopRemoteRoll();
        if (wasOwnerRolling && IsOwner && IsSpawned) BroadcastRollCancelServerRpc();
    }

    private void StopRemoteRoll()
    {
        if (_remoteRollRoutine != null) StopCoroutine(_remoteRollRoutine);
        _remoteRollRoutine = null;
        if (_remoteRollPlayback != 0)
        {
            GetAnimationPresenter()?.CancelFullBody(_remoteRollPlayback);
            _remoteRollPlayback = 0;
        }
    }

    private void SetRolling(bool rolling)
    {
        _isRolling = rolling;
        if (IsSpawned && IsOwner) _netIsRolling.Value = rolling;
    }

    private CharacterAnimationPresenter GetAnimationPresenter()
    {
        if (_animationPresenter != null) return _animationPresenter;
        GameObject model = GetActiveCharacterModel();
        if (model == null && _animator != null) model = _animator.gameObject;
        BindAnimationPresenter(CharacterAnimationPresenter.GetOrCreate(model));
        return _animationPresenter;
    }

    public GameObject GetActiveCharacterModel()
    {
        int slot = ActiveSlotIndex;
        return slot >= 0 && slot < _characterModels.Length ? _characterModels[slot] : null;
    }

    private void BindAnimationPresenter(CharacterAnimationPresenter presenter)
    {
        if (_animationPresenter == presenter) return;
        if (_animationPresenter != null) _animationPresenter.PresentationDisabled -= HandlePresentationDisabled;
        _animationPresenter = presenter;
        if (_animationPresenter != null) _animationPresenter.PresentationDisabled += HandlePresentationDisabled;
    }

    private void HandlePresentationDisabled(CharacterAnimationPresenter presenter)
    {
        if (presenter != _animationPresenter) return;
        // Ordinary slot changes unbind first; an unexpected model removal must cancel pending gameplay too.
        CancelGameplayActions();
        InterruptPresentation();
    }

    // 접속 승인 시 임시로 덱 데이터를 저장하는 딕셔너리
    public static System.Collections.Generic.Dictionary<ulong, CharacterDeckData> PendingClientDecks = new System.Collections.Generic.Dictionary<ulong, CharacterDeckData>();

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        _spawnPositionReady = false;
        _nextFallRescueTime = 0f;
        _cameraAndUIReady = false;
        _reportedLoadingReady = false;
        _collisionMover?.ResetSafePosition();
        if (IsOwner) SetRolling(false);
        _deathHandled = false;
        IsWaitingForDeathAnimation = false;
        _footstepNoiseMultiplier = 1f;
        _cinematicInputLocks.Clear();
        System.Array.Clear(_characterStates, 0, _characterStates.Length);
        _receivedStateSlot = -1;
        if (!s_activePlayers.Contains(this)) s_activePlayers.Add(this);
        if (IsServer)
        {
            _activeSlotIndex.Value = 0;
            _netIsEliminated.Value = false;
        }
        if (IsOwner) LocalInstance = this;
        if (IsOwner && _rb != null && !_rb.isKinematic)
        {
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }
        
        Debug.Log($"[PlayerController] OnNetworkSpawn 호출됨! (OwnerClientId: {OwnerClientId}, IsServer: {IsServer}, IsOwner: {IsOwner})");

        if (IsOwner || IsServer)
        {
            StartCoroutine(WaitAndTeleportRoutine());
        }

        if (IsServer)
        {
            Debug.Log($"[DEBUG-TRACE] [PlayerController] 서버 스폰 중... PendingClientDecks 조회 시도 (OwnerClientId: {OwnerClientId})");
            if (PendingClientDecks.TryGetValue(OwnerClientId, out var deck))
            {
                Debug.Log($"[DEBUG-TRACE] [PlayerController] 딕셔너리에서 덱 데이터 발견! 주입합니다: {deck.char1}, {deck.char2}, {deck.char3}, {deck.char4}");
                ServerInitializeDeck(deck);
                PendingClientDecks.Remove(OwnerClientId);
            }
            else
            {
                Debug.LogWarning($"[DEBUG-TRACE] [PlayerController] Client {OwnerClientId}의 Pending 덱 데이터가 딕셔너리에 없습니다!!! (초기값 1,2,3,4 유지)");
            }

            Scavenger.Network.MatchStartCoordinator.RegisterPlayer(this);
        }

        _activeSlotIndex.OnValueChanged += OnActiveSlotChanged;
        _netSquadCharIds.OnValueChanged += OnSquadCharIdsChanged;
        _netMatchStart.OnValueChanged += OnMatchStartSyncChanged;
        ApplyMatchStartProtection(_netMatchStart.Value);



        // 스폰 시 최초 렌더링 동기화 시도 (이미 값이 세팅되어 있을 경우 대비)
        LoadCharacterModels(_netSquadCharIds.Value);
        if (IsOwner && !IsServer) RequestCharacterStatesServerRpc();
        // -----------------------------------------------------------
        
        // 내 캐릭터일 때만 입력을 활성화합니다.
        if (IsOwner)
        {
            SyncAutoSwitchOnDeathSetting();
            Scavenger.Manager.SettingManager.OnSettingsChanged -= SyncAutoSwitchOnDeathSetting;
            Scavenger.Manager.SettingManager.OnSettingsChanged += SyncAutoSwitchOnDeathSetting;

            _inputActions.Player.Enable();
            _inputActions.Player.Move.performed += OnMove;
            _inputActions.Player.Move.canceled += OnMove;
            
            // 내 캐릭터일 때만 인디케이터 생성
            GameObject indicatorObj = new GameObject("SectorIndicator");
            indicatorObj.transform.SetParent(transform);
            indicatorObj.transform.localPosition = Vector3.zero;
            _sectorIndicator = indicatorObj.AddComponent<SectorIndicator>();

            // UI 및 카메라 연동은 맵/씬이 로드될 때까지 대기한 후 진행합니다.
            StartCoroutine(WaitAndLinkUIRoutine());
        }
    }

    public override void OnNetworkDespawn()
    {
        _knockbackDuration = 0f;
        _knockbackEndTime = 0f;
        _spawnPositionReady = false;
        _nextFallRescueTime = 0f;
        _cameraAndUIReady = false;
        _reportedLoadingReady = false;
        IsWaitingForDeathAnimation = false;
        _collisionMover?.ResetSafePosition();
        CancelGameplayActions();
        InterruptPresentation();
        if (IsServer)
        {
            Scavenger.Network.MatchStartCoordinator.UnregisterPlayer(this);
        }
        base.OnNetworkDespawn();
        _cinematicInputLocks.Clear();
        if (IsOwner) LocalInstance = null;
        s_activePlayers.Remove(this);
        
        _activeSlotIndex.OnValueChanged -= OnActiveSlotChanged;
        _netSquadCharIds.OnValueChanged -= OnSquadCharIdsChanged;
        _netMatchStart.OnValueChanged -= OnMatchStartSyncChanged;
        Scavenger.Manager.SettingManager.OnSettingsChanged -= SyncAutoSwitchOnDeathSetting;

        if (IsOwner)
        {
            _inputActions.Player.Move.performed -= OnMove;
            _inputActions.Player.Move.canceled -= OnMove;
            _inputActions.Player.Disable();
        }
    }


    private void SyncAutoSwitchOnDeathSetting()
    {
        if (!IsOwner || !IsSpawned) return;
        _netAutoSwitchOnDeath.Value = Scavenger.Manager.SettingManager.AutoSwitchOnDeath;
    }

    private void OnSquadCharIdsChanged(CharacterDeckData previousValue, CharacterDeckData newValue)
    {
        LoadCharacterModels(newValue);
    }

    private void LoadCharacterModels(CharacterDeckData deckData)
    {
        InitializeCharacterStates(deckData);
        if (IsOwner)
        {
            int[] deckIds = new int[] { deckData.char1, deckData.char2, deckData.char3, deckData.char4 };
            if (CharacterStateManager.Instance != null)
            {
                CharacterStateManager.Instance.BindCharacterStates(_characterStates);
                CharacterStateManager.Instance.InitializeDeckStates(deckIds);
            }
        }

        if (_animationPresenter != null)
        {
            CancelGameplayActions();
            InterruptPresentation();
            BindAnimationPresenter(null);
        }
        // 기존 모델 파괴
        for (int i = 0; i < 4; i++)
        {
            if (_characterModels[i] != null)
            {
                Destroy(_characterModels[i]);
                _characterModels[i] = null;
            }
        }

        // 새로운 모델 생성
        for (int i = 0; i < 4; i++)
        {
            int charId = deckData.GetCharId(i);
            if (charId <= 0) continue;

            GameObject prefab = Resources.Load<GameObject>($"Prefabs/Characters/char{charId:D3}");
            if (prefab != null)
            {
                // 인스펙터에 할당되어 있지 않다면 자식 중에 이름으로 찾고, 그래도 없으면 자기 자신(Player)을 부모로 사용합니다.
                Transform parentTransform = _prefabsPosition != null ? _prefabsPosition : transform.Find("PrefabsPosition");
                if (parentTransform == null) parentTransform = transform;

                _characterModels[i] = Instantiate(prefab, parentTransform);
                ApplyPlayerVisualHierarchy(_characterModels[i]);
                _characterModels[i].SetActive(false); // 일단 모두 끄기
            }
            else
            {
                Debug.LogWarning($"[PlayerController] 캐릭터 프리팹을 찾을 수 없습니다: Resources/Prefabs/Characters/char{charId:D3}");
            }
        }

        // 새 모델이 생성되었으므로 현재 활성 슬롯에 맞게 다시 활성화
        OnActiveSlotChanged(-1, ActiveSlotIndex);
    }

    private static readonly List<Transform> s_VisualHierarchyTransforms = new List<Transform>(64);

    /// <summary>
    /// 캐릭터 외형 계층 전체에 Player 레이어(투시 실루엣)와 바닥 인디케이터 제외 마스크를 적용합니다.
    /// </summary>
    public static void ApplyPlayerVisualHierarchy(GameObject root)
    {
        if (root == null) return;

        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer >= 0)
        {
            s_VisualHierarchyTransforms.Clear();
            root.GetComponentsInChildren(true, s_VisualHierarchyTransforms);
            for (int i = 0; i < s_VisualHierarchyTransforms.Count; i++)
            {
                Transform t = s_VisualHierarchyTransforms[i];
                if (t == null || t.GetComponent<SectorIndicator>() != null)
                {
                    continue;
                }
                t.gameObject.layer = playerLayer;
            }
            s_VisualHierarchyTransforms.Clear();
        }

        GroundIndicatorMaskFeature.MarkExcludedHierarchy(root);
    }

    private void OnActiveSlotChanged(int previousValue, int newValue)
    {
        GetComponent<PlayerSkillController>()?.RefreshRemoteCharacterData();
        if (previousValue >= 0 && previousValue != newValue && (!IsSpawned || IsOwner))
        {
            SoundManager.Play(SoundKey.CharacterSwap);
        }
        if (previousValue >= 0 && previousValue != newValue)
        {
            bool wasPresenting = _isCinematicPlaying
                || (_animationPresenter != null && _animationPresenter.IsFullBodyPlaying);
            CancelGameplayActions();
            ClearGameplayInput();
            InterruptPresentation(wasPresenting);
            BindAnimationPresenter(null);
            _deathHandled = false;
            IsWaitingForDeathAnimation = false;
            SetCinematicInputLocked(this, false);
        }
        for (int i = 0; i < 4; i++)
        {
            if (_characterModels[i] != null)
            {
                bool isActive = (i == newValue);
                _characterModels[i].SetActive(isActive);
                
                if (isActive)
                {
                    _animator = _characterModels[i].GetComponentInChildren<Animator>();
                    BindAnimationPresenter(CharacterAnimationPresenter.GetOrCreate(_characterModels[i]));
                    // 서버는 살아 있는 캐릭터로만 교대를 허용합니다. 부활 후 남은 사망 자세를 해제합니다.
                    if (previousValue >= 0 && previousValue != newValue)
                        _animationPresenter?.ResetDeathPresentation();
                    _animationPresenter?.SetMovement(_netAnimInput.Value);
                    if (_deathHandled) _animationPresenter?.PlayDeath();
                }
            }
        }
        RefreshLocalParty();
    }

    [ServerRpc]
    private void ChangeCharacterSlotServerRpc(int slotIndex)
    {
        Scavenger.Network.ServerMatchWatchdog.NotifyClientActivity(OwnerClientId);
        TryChangeCharacterSlot(slotIndex);
    }

    private void InitializeCharacterStates(CharacterDeckData deck)
    {
        for (int slot = 0; slot < 4; slot++)
        {
            int id = deck.GetCharId(slot);
            int lvl = deck.GetCharLevel(slot);
            if (id <= 0) { _characterStates[slot] = null; continue; }
            if (_characterStates[slot]?.charId == id && _characterStates[slot].level == lvl) continue;
            float charHp = ResolveCharacterMaxHealth(id, lvl);
            _characterStates[slot] = new CharacterState(new CharData { id = id })
                { level = lvl, currentHealth = charHp, currentMaxHealth = charHp, maxHealth = charHp };
        }
        if (IsServer && _characterStates[ActiveSlotIndex] == null)
            for (int slot = 0; slot < 4; slot++)
                if (_characterStates[slot] != null) { _activeSlotIndex.Value = slot; break; }

        if (IsServer && _health != null && ActiveSlotIndex >= 0 && ActiveSlotIndex < 4 && _characterStates[ActiveSlotIndex] != null)
        {
            var active = _characterStates[ActiveSlotIndex];
            _health.SetHealth(active.currentHealth, active.maxHealth);
            SendCharacterStates();
        }
    }

    public CharacterState GetCharacterState(int charId)
        => System.Array.Find(_characterStates, state => state != null && state.charId == charId);

    public bool IsCharacterAlive(int charId) => GetCharacterState(charId)?.currentHealth > 0f;

    public bool TryChangeCharacter(int charId)
    {
        if ((!IsOwner && !IsServer) || !CanChangeCharacter || !IsCharacterAlive(charId)) return false;
        int slot = System.Array.FindIndex(_characterStates, state => state != null && state.charId == charId);
        if (IsServer) return TryChangeCharacterSlot(slot);
        if (!IsSpawned) return false;
        ChangeCharacterSlotServerRpc(slot);
        return true;
    }

    private bool TryChangeCharacterSlot(int slot)
    {
        if (!IsServer || !CanChangeCharacter || slot < 0 || slot >= 4
            || _characterStates[slot] == null || _characterStates[slot].currentHealth <= 0f) return false;
        if (slot != ActiveSlotIndex) SwitchCharacterSlot(slot);
        return true;
    }

    public bool TrySwitchToLivingCharacter()
    {
        if (!IsServer || _health.CurrentHealth > 0f || _characterStates[ActiveSlotIndex] == null
            || IsControlOverrideDeferringDeathAnimation()
            || GetAnimationPresenter()?.IsDeathAnimationPlaying == true) return false;
        _characterStates[ActiveSlotIndex].currentHealth = 0f;
        for (int offset = 1; offset < 4; offset++)
        {
            int slot = (ActiveSlotIndex + offset) % 4;
            if (_characterStates[slot] == null || _characterStates[slot].currentHealth <= 0f) continue;
            SwitchCharacterSlot(slot);
            return true;
        }
        RefreshLocalParty();
        SendCharacterStates();
        return false;
    }

    private const float ReviveInvincibilityDuration = 3f;

    private void SwitchCharacterSlot(int slot)
    {
        bool wasDead = _health != null && (_health.IsDead || _health.CurrentHealth <= 0f);
        HandleCharacterHealthChanged(_health.CurrentHealth, _health.MaxHealth);
        CancelGameplayActions();
        InterruptPresentation();
        _health?.ClearServerInvincibilityWindow();
        _activeSlotIndex.Value = slot;
        var state = _characterStates[slot];
        _health.SetHealth(state.currentHealth, state.maxHealth);
        if (wasDead && state.currentHealth > 0f)
        {
            _health.GrantTimedInvincibility(ReviveInvincibilityDuration);
        }
        SendCharacterStates();
    }

    private void HandleCharacterHealthChanged(float hp, float maxHp)
    {
        var state = _characterStates[ActiveSlotIndex];
        if (!IsServer || state == null) return;
        float clampedHp = Mathf.Max(0f, hp);
        if (clampedHp < state.currentHealth - 0.001f)
        {
            state.NotifyDamaged();
        }
        state.maxHealth = maxHp;
        state.currentMaxHealth = Mathf.Clamp(state.currentMaxHealth, 0f, maxHp);
        state.currentHealth = Mathf.Clamp(clampedHp, 0f, maxHp);
    }

    private void UpdateCharacterStates(float deltaTime)
    {
        if (!IsServer || _health == null || _health.IsDead || HasCleared) return;
        // Resolve all reserves before selecting a replacement for a starving character.
        int activeSlot = ActiveSlotIndex;
        CharacterState activeBefore = (activeSlot >= 0 && activeSlot < _characterStates.Length)
            ? _characterStates[activeSlot]
            : null;
        float minActiveHp = activeBefore != null ? activeBefore.currentHealth : 0f;
        if (IsMatchReadyForGameplay)
        {
            BuffController buffs = ResolveBuffController();
            for (int slot = 0; slot < _characterStates.Length; slot++)
            {
                float thirstMult = buffs != null ? buffs.GetThirstDrainMultiplier(slot) : 1f;
                _characterStates[slot]?.UpdateSurvivalStats(deltaTime, thirstMult, slot == activeSlot);
            }
        }
        var active = _characterStates[ActiveSlotIndex];
        if (active == null) return;
        if (_health.IsInvincible && active.currentHealth < minActiveHp)
        {
            active.currentHealth = minActiveHp;
        }
        _health.SetHealth(active.currentHealth, active.maxHealth);
        RefreshLocalParty();
        if (Time.unscaledTime >= _nextStateSync)
        {
            _nextStateSync = Time.unscaledTime + .1f;
            SendCharacterStates();
        }
    }

    public void RefreshLocalParty()
    {
        if (IsOwner && (IsServer || _receivedStateSlot == ActiveSlotIndex))
            CharacterStateManager.Instance.RefreshCharacterStates(GetLocalDeck().GetCharId(ActiveSlotIndex));
    }

    [ServerRpc]
    private void RequestCharacterStatesServerRpc() => SendCharacterStates();

    private void SendCharacterStates()
    {
        if (!IsServer || !IsSpawned || IsOwner) return;
        SyncCharacterStatesClientRpc(ActiveSlotIndex, System.Array.FindAll(_characterStates, state => state != null),
            new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } });
    }

    [ClientRpc]
    private void SyncCharacterStatesClientRpc(int activeSlot, CharacterState[] states, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner || IsServer) return;
        foreach (var state in states) GetCharacterState(state.charId)?.CopyVitalsFrom(state);
        _receivedStateSlot = activeSlot;
        RefreshLocalParty(); // Wait for both the slot and its stats, whichever arrives first.
    }

    /// <summary>서버에서 대기 캐릭터까지 회복합니다. 전투 불능 캐릭터는 지정 체력으로 부활합니다.</summary>
    public void RestoreParty(float healthAmount, float unusedHungerAmount, float thirstAmount, float revivedHealth)
    {
        if (!IsServer || !IsSpawned) return;
        HandleCharacterHealthChanged(_health.CurrentHealth, _health.MaxHealth);
        var buffs = GetComponent<BuffController>();
        for (int slot = 0; slot < _characterStates.Length; slot++)
        {
            var state = _characterStates[slot];
            if (state == null) continue;
            if (state.currentHealth <= 0f)
            {
                state.currentMaxHealth = Mathf.Clamp(Mathf.Max(state.currentMaxHealth, revivedHealth), 0f, state.maxHealth);
                state.currentHealth = Mathf.Clamp(revivedHealth, 0f, state.currentMaxHealth);
            }
            else
            {
                float healCap = state.currentMaxHealth > 0f ? state.currentMaxHealth : state.maxHealth;
                float hp = state.currentHealth + healthAmount * (buffs != null ? buffs.GetTotalHealMultiplier(slot) : 1f);
                state.currentHealth = Mathf.Clamp(hp, 0f, healCap);
            }
            state.RestoreThirst(thirstAmount);
        }
        var active = _characterStates[ActiveSlotIndex];
        _health.SetHealth(active.currentHealth, active.maxHealth);
        RefreshLocalParty();
        SendCharacterStates();
    }

    public void ModifyCharacterSurvivalStats(int charId, float foodHealDelta, float thirstDelta)
    {
        if (!IsServer)
        {
            if (IsOwner && IsSpawned) ModifySurvivalStatsServerRpc(charId, foodHealDelta, thirstDelta);
            return;
        }
        int slot = System.Array.FindIndex(_characterStates, s => s != null && s.charId == charId);
        var state = slot >= 0 ? _characterStates[slot] : null;
        if (state == null || state.currentHealth <= 0f || HasCleared
            || float.IsNaN(foodHealDelta) || float.IsInfinity(foodHealDelta)
            || float.IsNaN(thirstDelta) || float.IsInfinity(thirstDelta)) return;
        if (foodHealDelta > 0f)
        {
            state.RestoreHealthFromFood(foodHealDelta);
            if (slot == ActiveSlotIndex && _health != null)
            {
                _health.SetHealth(state.currentHealth, state.maxHealth);
            }
        }
        if (thirstDelta < 0f)
        {
            BuffController buffs = ResolveBuffController();
            if (buffs != null) thirstDelta *= buffs.GetThirstDrainMultiplier(slot);
            state.ConsumeThirstForSkill(-thirstDelta);
        }
        else if (thirstDelta > 0f)
        {
            state.RestoreThirst(thirstDelta);
        }
        RefreshLocalParty();
        SendCharacterStates();
    }

    [ServerRpc]
    private void ModifySurvivalStatsServerRpc(int charId, float foodHealDelta, float thirstDelta)
        => ModifyCharacterSurvivalStats(charId, foodHealDelta, thirstDelta);

    private System.Collections.IEnumerator WaitAndLinkUIRoutine()
    {
        // 카메라나 UI 컴포넌트가 씬에 로드될 때까지 대기합니다 (InGameScene 로딩 대기)
        CameraFollow camFollow = null;
        WeaponUI weaponUI = null;
        while (camFollow == null || weaponUI == null)
        {
            camFollow = FindAnyObjectByType<CameraFollow>();
            weaponUI = FindAnyObjectByType<WeaponUI>(FindObjectsInactive.Include);
            yield return null;
        }

        camFollow.SetTarget(this.transform);

        foreach (var joystick in VirtualJoystick.AllJoysticks) 
        {
            if (joystick != null)
            {
                joystick.SetPlayer(this);
            }
        }
        
        weaponUI.SetShooter(shooter);
        _cameraAndUIReady = true;
    }

    private System.Collections.IEnumerator WaitAndTeleportRoutine()
    {
        // 맵이 로드되기 전까지 허공에서 떨어지지 않게 물리 고정
        if (_rb != null) _rb.isKinematic = true;

        GameObject spawnObj = null;
        float fallbackPointSeenAt = -1f;
        const float NetworkSpawnPointFallbackDelay = 10f;
        while (spawnObj == null
            && !(IsSpawned && _netMatchStart.Value.HasAssignedSpawn)
            && !(!IsSpawned && Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint != null))
        {
            spawnObj = GameObject.Find("PlayerSpawnPosition");
            if (spawnObj == null)
            {
                var spawnPointCandidate = Object.FindFirstObjectByType<Scavenger.Environment.PlayerSpawnPoint>();
                if (spawnPointCandidate != null)
                {
                    if (!IsSpawned) break;
                    if (fallbackPointSeenAt < 0f)
                    {
                        fallbackPointSeenAt = Time.realtimeSinceStartup;
                    }
                    else if ((Time.realtimeSinceStartup - fallbackPointSeenAt) >= NetworkSpawnPointFallbackDelay)
                    {
                        Debug.LogWarning("[PlayerController] 서버 스폰 슬롯(HasAssignedSpawn) 수신 지연으로 로컬 PlayerSpawnPoint 폴백을 사용합니다.");
                        break;
                    }
                }
            }
            yield return null;
        }

        // 클라이언트에서 서버 스폰 좌표를 먼저 수신했더라도, 애디티브 스테이지 씬 바닥이 로드될 때까지 잠시 대기
        if (IsSpawned && _netMatchStart.Value.HasAssignedSpawn && spawnObj == null)
        {
            Vector3 probeOrigin = _netMatchStart.Value.AssignedSpawnPosition + Vector3.up * 2.0f;
            float waitStart = Time.realtimeSinceStartup;
            while (Object.FindFirstObjectByType<Scavenger.Environment.PlayerSpawnPoint>() == null
                && !UnityEngine.Physics.Raycast(probeOrigin, Vector3.down, 10f)
                && (Time.realtimeSinceStartup - waitStart) < 5f)
            {
                yield return null;
            }
        }

        // 스폰 위치를 찾은 후(씬 로드 완료 및 프레임 경과 후)에 권한을 확인합니다.
        // OnNetworkSpawn 직후에는 NetworkTransform이 초기화되지 않아 CanCommitToTransform이 false로 반환될 수 있습니다.
        var nt = GetComponent<Unity.Netcode.Components.NetworkTransform>();
        while (IsOwner && nt != null && !nt.CanCommitToTransform)
            yield return null;
        bool hasAuthority = (nt != null) ? nt.CanCommitToTransform : IsServer;

        if (hasAuthority)
        {
            Vector3 spawnPos;
            Quaternion spawnRot = transform.rotation;

            if (IsSpawned && _netMatchStart.Value.HasAssignedSpawn)
            {
                spawnPos = _netMatchStart.Value.AssignedSpawnPosition;
                spawnRot = Quaternion.Euler(0f, _netMatchStart.Value.AssignedSpawnYaw, 0f);
            }
            else if (!IsSpawned && Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint != null)
            {
                spawnPos = Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint.GetSlotWorldPosition(0);
            }
            else if (spawnObj == null)
            {
                var fallbackPoint = Object.FindFirstObjectByType<Scavenger.Environment.PlayerSpawnPoint>();
                if (fallbackPoint != null)
                {
                    spawnPos = fallbackPoint.GetSlotWorldPosition((int)(OwnerClientId % 4));
                    spawnRot = Quaternion.Euler(0f, fallbackPoint.transform.eulerAngles.y, 0f);
                }
                else
                {
                    spawnPos = transform.position;
                }
            }
            else
            {
                spawnPos = spawnObj.transform.position;
                bool isMultiplayer = IsSpawned && NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsIds.Count > 1;
                if (isMultiplayer)
                {
                    int slot = (int)(OwnerClientId % 4);
                    spawnPos += new Vector3(slot % 2 == 0 ? -0.65f : 0.65f, 0f, slot < 2 ? 0.65f : -0.65f);
                }
            }

            AssignedSpawnPosition = spawnPos;
            HasAssignedSpawnPosition = true;

            if (nt != null) 
            {
                nt.Teleport(spawnPos, spawnRot, transform.localScale);
            }
            else 
            {
                transform.SetPositionAndRotation(spawnPos, spawnRot);
            }

            // NetworkTransform의 Teleport만 호출할 경우, 물리 엔진 업데이트 주기(FixedUpdate)와
            // 맞물려 Rigidbody의 position이 과거 위치로 인식되어 다시 원래 자리로 되돌아가는 현상(Snap-back)이 발생할 수 있습니다.
            // 이를 방지하기 위해 Rigidbody의 position과 velocity를 명시적으로 갱신합니다.
            if (_rb != null)
            {
                _rb.position = spawnPos;
                _rb.linearVelocity = Vector3.zero;
            }
            _collisionMover?.NotifyTeleported(spawnPos);
            _spawnPositionReady = true;
        }

        // 물리 복구
        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }

        while (IsSpawned && !IsMatchReadyForGameplay)
        {
            yield return null;
        }
        if (!IsSpawned || _deathHandled || HasCleared) yield break;

        // 씬 진입(스폰) 시네마틱 연출 재생 (카메라/UI 복구 O)
        PlayCinematic("Entering", true, null);
    }

    private void Update()
    {
        if (IsServer) Scavenger.Network.MatchStartCoordinator.TickServer();
        UpdateDeathAnimation();
        RefreshServerEliminatedState();
        UpdateCharacterStates(Time.deltaTime);
        if (IsOwner && (!IsInputLocked || IsAwaitingManualRevive))
        {
            // 테스트용 캐릭터 스왑 (숫자키 1~4)
            if (Keyboard.current != null)
            {
                bool ctrlHeld = Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed;
                if (ctrlHeld)
                {
                    if (!IsInputLocked)
                    {
                        if (Keyboard.current.digit1Key.wasPressedThisFrame) PlayerInventory.Instance?.UseItem(0);
                        if (Keyboard.current.digit2Key.wasPressedThisFrame) PlayerInventory.Instance?.UseItem(1);
                        if (Keyboard.current.digit3Key.wasPressedThisFrame) PlayerInventory.Instance?.UseItem(2);
                        if (Keyboard.current.digit4Key.wasPressedThisFrame) PlayerInventory.Instance?.UseItem(3);
                    }
                }
                else
                {
                    if (Keyboard.current.digit1Key.wasPressedThisFrame) CharacterStateManager.Instance.ChangeCharacter(_netSquadCharIds.Value.char1);
                    if (Keyboard.current.digit2Key.wasPressedThisFrame) CharacterStateManager.Instance.ChangeCharacter(_netSquadCharIds.Value.char2);
                    if (Keyboard.current.digit3Key.wasPressedThisFrame) CharacterStateManager.Instance.ChangeCharacter(_netSquadCharIds.Value.char3);
                    if (Keyboard.current.digit4Key.wasPressedThisFrame) CharacterStateManager.Instance.ChangeCharacter(_netSquadCharIds.Value.char4);
                }
            }
        }

        // 애니메이션은 모든 클라이언트에서 동일하게 재생되어야 하므로 IsOwner 체크 밖에서 처리
        GetAnimationPresenter()?.SetMovement(
            IsInputLocked ? Vector2.zero : _netAnimInput.Value,
            MovementAnimDampTime,
            Time.deltaTime);
    }

    private void OnMove(InputAction.CallbackContext ctx)
    {
        _keyboardInput = IsInputLocked ? Vector2.zero : ctx.ReadValue<Vector2>();
    }

    /// <summary>
    /// 안드로이드 가상 조이스틱 등 외부에서 입력값을 주입할 때 사용합니다.
    /// </summary>
    public void SetMoveInput(Vector2 input)
    {
        _joystickInput = IsInputLocked ? Vector2.zero : input;
    }

    /// <summary>
    /// 안드로이드 가상 회전 조이스틱 등 외부에서 회전값을 주입할 때 사용합니다.
    /// </summary>
    public void SetRotationInput(Vector2 input)
    {
        _joystickRotationInput = IsInputLocked ? Vector2.zero : input;
    }

    public event System.Action<Vector2> AimPointerReleased;

    public void NotifyAimPointerUp(Vector2 finalInput)
    {
        if (IsInputLocked) return;
        AimPointerReleased?.Invoke(finalInput);
    }

    private Transform FindClosestEnemyInSector(Vector3 forwardDir, float radius, float angle, out Vector3 targetAimPoint)
    {
        targetAimPoint = Vector3.zero;
        Transform closestEnemy = null;
        Transform closestObstacle = null;
        Collider closestEnemyCollider = null;
        Collider closestObstacleCollider = null;
        float minEnemyDistance = float.MaxValue;
        float minObstacleDistance = float.MaxValue;

        // 향후 최적화를 위해 Physics.OverlapSphereNonAlloc 또는 레이어 마스크를 사용할 수 있습니다.
        Collider[] colliders = Physics.OverlapSphere(_rb.position, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        
        // 레이캐스트 시작 위치 (바닥 충돌 방지 및 허리춤 높이)
        Vector3 rayOrigin = _rb.position + Vector3.up * 0.5f;

        foreach (Collider col in colliders)
        {
            if (col.CompareTag("Enemy") || col.CompareTag("Obstacle"))
            {
                if (col.CompareTag("Obstacle") && col.GetComponentInParent<ObstacleController>()?.PassThroughPlayerBullets == true)
                {
                    continue;
                }

                var targetHealth = col.GetComponentInParent<Health>();
                if (targetHealth != null && (targetHealth.IsDead || targetHealth.CurrentHealth <= 0f))
                {
                    continue;
                }

                Vector3 targetPos = col.bounds.center;
                Vector3 dirToTarget = targetPos - _rb.position;
                dirToTarget.y = 0f;
                float distance = dirToTarget.magnitude;

                if (distance > 0.001f)
                {
                    Vector3 dirNormalized = dirToTarget / distance;
                    float angleToTarget = Vector3.Angle(forwardDir, dirNormalized);

                    // angle은 전체 부채꼴 각도이므로 절반 각도와 비교합니다.
                    if (angleToTarget <= angle * 0.5f)
                    {
                        bool isBlocked = false;
                        
                        // 중심점을 향해 레이캐스트를 쏴서 시야(Line of Sight) 검사
                        Vector3 toTarget = targetPos - rayOrigin;
                        float rayDist = toTarget.magnitude;

                        if (rayDist > 0.001f)
                        {
                            Vector3 rayDir = toTarget / rayDist;
                            int waterLayer = LayerMask.NameToLayer("Water");
                            RaycastHit[] losHits = Physics.RaycastAll(rayOrigin, rayDir, rayDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                            for (int i = 0; i < losHits.Length; i++)
                            {
                                Collider hitCol = losHits[i].collider;
                                if (hitCol == null || hitCol == col || hitCol.transform.root == this.transform.root) continue;
                                if (waterLayer >= 0 && hitCol.gameObject.layer == waterLayer) continue;

                                // IDamageable(체력)이 있는 적/파괴 가능 엄폐물(사망 중인 개체 포함)은 시야를 가리지 않음
                                if (hitCol.GetComponentInParent<IDamageable>() != null) continue;

                                // 데미지를 입지 않는 무적 벽이나 지형에 가려진 경우
                                isBlocked = true;
                                break;
                            }
                        }

                        if (!isBlocked)
                        {
                            if (col.CompareTag("Enemy"))
                            {
                                if (distance < minEnemyDistance)
                                {
                                    minEnemyDistance = distance;
                                    closestEnemy = col.transform;
                                    closestEnemyCollider = col;
                                }
                            }
                            else if (col.CompareTag("Obstacle"))
                            {
                                if (distance < minObstacleDistance)
                                {
                                    minObstacleDistance = distance;
                                    closestObstacle = col.transform;
                                    closestObstacleCollider = col;
                                }
                            }
                        }
                    }
                }
            }
        }

        Debug.Log($"[PlayerController] 가장 가까운 적: {closestEnemy}");
        Debug.Log($"[PlayerController] 가장 가까운 장애물: {closestObstacle}");

        if (closestEnemy != null)
        {
            targetAimPoint = closestEnemyCollider.bounds.center;
            return closestEnemy;
        }

        if (closestObstacle != null)
        {
            targetAimPoint = closestObstacleCollider.bounds.center;
            return closestObstacle;
        }

        return null;
    }

    private PlayerItemUseController _itemUseController;

    private BuffController ResolveBuffController()
        => _buffController != null ? _buffController : (_buffController = GetComponent<BuffController>());

    private PlayerItemUseController ResolveItemUseController()
        => _itemUseController != null ? _itemUseController : (_itemUseController = GetComponent<PlayerItemUseController>());

    public bool IsUsingItem => ResolveItemUseController()?.IsUsingItem == true;

    private float GetEffectiveMoveSpeed()
    {
        BuffController buffs = ResolveBuffController();
        float multiplier = buffs != null
            ? Mathf.Max(0f, buffs.GetTotalMoveSpeedMultiplier(ActiveSlotIndex))
            : 1f;
        PlayerItemUseController itemUse = ResolveItemUseController();
        if (itemUse != null)
        {
            multiplier *= itemUse.MoveSpeedMultiplier;
        }
        return moveSpeed * multiplier;
    }

    public bool MoveWithCollision(Vector3 horizontalDisplacement)
        => MoveWithCollision(horizontalDisplacement, out _);

    public bool MoveWithCollision(Vector3 horizontalDisplacement, out RaycastHit wallHit)
    {
        if (_collisionMover != null)
        {
            return _collisionMover.MoveWithCollision(horizontalDisplacement, out wallHit);
        }

        wallHit = default;
        if (_rb != null)
        {
            horizontalDisplacement.y = 0f;
            Vector3 startPos = _rb.position;
            PlayerCollisionMover.ApplyHorizontalDisplacement(_rb, startPos, startPos + horizontalDisplacement);
        }
        return false;
    }

    public void NotifyTeleported(Vector3 worldPosition)
    {
        _collisionMover?.NotifyTeleported(worldPosition);
    }

    private float GetFallRescueThresholdY()
    {
        return HasAssignedSpawnPosition
            ? Mathf.Min(fallRescueMinY, AssignedSpawnPosition.y + fallRescueMinY)
            : fallRescueMinY;
    }

    private bool TryResolveSpawnDestination(out Vector3 destination)
    {
        if (HasAssignedSpawnPosition)
        {
            destination = AssignedSpawnPosition;
            return true;
        }
        if (Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint != null)
        {
            destination = Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint.GetSlotWorldPosition(0);
            return true;
        }
        GameObject spawnObj = GameObject.Find("PlayerSpawnPosition");
        if (spawnObj != null)
        {
            destination = spawnObj.transform.position;
            return true;
        }
        var fallbackPoint = FindFirstObjectByType<Scavenger.Environment.PlayerSpawnPoint>();
        if (fallbackPoint != null)
        {
            destination = fallbackPoint.GetSlotWorldPosition((int)(OwnerClientId % 4));
            return true;
        }
        destination = default;
        return false;
    }

    private void TryRescueFromOutOfBoundsFall()
    {
        float fallenY = _rb.position.y;
        float rescueY = GetFallRescueThresholdY();
        if (fallenY >= rescueY || Time.unscaledTime < _nextFallRescueTime) return;

        _nextFallRescueTime = Time.unscaledTime + fallRescueCooldown;
        if (!TryResolveSpawnDestination(out Vector3 destination))
        {
            Debug.LogWarning("[PlayerController] 낙하 이탈이 감지됐으나 복귀할 스폰 위치를 찾지 못했습니다.", this);
            return;
        }

        StopRoll();
        _knockbackDuration = 0f;
        _knockbackEndTime = 0f;

        if (TryGetComponent<Unity.Netcode.Components.NetworkTransform>(out var nt)
            && IsSpawned && nt.CanCommitToTransform)
        {
            nt.Teleport(destination, transform.rotation, transform.localScale);
        }
        else
        {
            transform.position = destination;
        }

        _rb.position = destination;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
        _collisionMover?.NotifyTeleported(destination);

        Debug.LogWarning($"[PlayerController] 낙하 이탈 감지 (y={fallenY:F2} < {rescueY:F2}) → 스폰 위치({destination})로 복귀합니다.", this);

        if (Application.isPlaying && !Scavenger.Network.DedicatedServerBootstrapper.IsDedicatedServer())
        {
            string msg = LocalizationManager.HasKey("UI_FALL_RESCUE_WARNING")
                ? LocalizationManager.Get("UI_FALL_RESCUE_WARNING")
                : "맵 밖으로 이탈하여 시작 위치로 복귀했습니다.";
            Scavenger.Network.NetworkRequestManager.Instance?.ShowToast(msg, 3f);
        }
    }

    private void FixedUpdate()
    {
        if (!IsOwner) return; // 위치 이동과 물리 연산, 입력 처리는 로컬 오너만 수행합니다.

        if (_spawnPositionReady && _rb != null && !_rb.isKinematic)
        {
            _collisionMover?.ValidateAndEnforceSafePosition();
            if (!HasCleared)
            {
                TryRescueFromOutOfBoundsFall();
            }
        }

        if (IsInputLocked)
        {
            ClearGameplayInput();
            return;
        }
        if (_spawnPositionReady && _rb != null && !_rb.isKinematic)
        {
            _collisionMover?.ApplyVerticalPhysics(
                Time.fixedDeltaTime,
                extraGravity,
                maxFallSpeed,
                groundStickDistance,
                groundStickSpeed);
        }
        if (_isRolling) return;
        if (Time.time < _knockbackEndTime)
        {
            float remaining = Mathf.Clamp01((_knockbackEndTime - Time.time) / Mathf.Max(0.01f, _knockbackDuration));
            float currentSpeed = _knockbackSpeed * (remaining * remaining * 2.4f);
            MoveWithCollision(_knockbackDirection * (currentSpeed * Time.fixedDeltaTime));
            _netAnimInput.Value = Vector2.zero;
            return;
        }

        // 1. 이동 처리
        // 키보드 입력과 조이스틱 입력을 합산한 후, 최대 크기가 1을 넘지 않도록 제한합니다.
        Vector2 combinedInput = _keyboardInput + _joystickInput;
        if (combinedInput.sqrMagnitude > 1f)
        {
            combinedInput.Normalize();
        }

        float effectiveMoveSpeed = GetEffectiveMoveSpeed();
        Vector3 moveDir;
        Vector2 animInput;
        bool movementOverridden = false;
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive
                && ov.TryOverrideMovement(this, _rb, combinedInput, effectiveMoveSpeed, Time.fixedDeltaTime, out moveDir, out animInput))
            {
                movementOverridden = true;
                _netAnimInput.Value = animInput;
                break;
            }
        }

        if (!movementOverridden)
        {
            moveDir = new Vector3(combinedInput.x, 0f, combinedInput.y);
            if (moveDir.sqrMagnitude < 1e-6f)
            {
                PlayerCollisionMover.ZeroHorizontalVelocity(_rb);
            }
            MoveWithCollision(moveDir * (effectiveMoveSpeed * Time.fixedDeltaTime));

            // 애니메이션 동기화 변수 업데이트 (물리 회전 기준 로컬 이동 방향)
            Vector3 localMoveDir = _rb != null
                ? Quaternion.Inverse(_rb.rotation) * moveDir
                : transform.InverseTransformDirection(moveDir);
            _netAnimInput.Value = new Vector2(localMoveDir.x, localMoveDir.z);
        }
        else
        {
            moveDir = new Vector3(combinedInput.x, 0f, combinedInput.y);
        }

        // 2. 회전 및 조준 처리
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive
                && ov.TryOverrideAimAndRotation(this, _rb, moveDir, _joystickRotationInput, rotationSpeed, Time.fixedDeltaTime))
            {
                return;
            }
        }

        Vector3 lookDir = Vector3.zero;

        bool isReloading = PlayerSkillController.Instance != null && PlayerSkillController.Instance.IsReloading();

        // 우측 회전 조이스틱 입력이 있는 경우 우선 처리 (발사 방향), 단 장전/아이템 사용 중이 아닐 때만
        if (_joystickRotationInput.sqrMagnitude > 0.001f && !isReloading && !IsUsingItem)
        {
            Vector3 inputDir = new Vector3(_joystickRotationInput.x, 0f, _joystickRotationInput.y).normalized;
            float inputMag = Mathf.Clamp01(_joystickRotationInput.magnitude);

            // AmmoData에서 탐색 범위와 각도를 가져옵니다. 총이 없으면 기본값을 사용합니다.
            float searchRadius = 15f;
            float searchAngle = 90f;
            int shotType = 1;
            float explosionRadius = 5f;
            if (shooter != null && shooter.CurrentAmmoData != null) {
                searchRadius = shooter.CurrentAmmoData.SearchRadius;
                searchAngle = shooter.CurrentAmmoData.SearchAngle;
                shotType = shooter.currentShotType;
                explosionRadius = shooter.CurrentAmmoData.ExplosionRadius;
            }

            if (shotType == 1 || shotType == 0) // 직사형 (기본값)
            {
                float scaledSearchRadius = searchRadius * inputMag;
                Transform targetEnemy = FindClosestEnemyInSector(inputDir, scaledSearchRadius, searchAngle, out Vector3 targetAimPoint);

                // 인디케이터 그리기
                if (_sectorIndicator != null)
                {
                    _sectorIndicator.DrawSector(scaledSearchRadius, searchAngle, inputDir, targetEnemy);
                }

                if (targetEnemy != null)
                {
                    // 부채꼴 내에 적이 있으면 콜라이더 중심을 향해 바라보고 사격
                    Vector3 dirToEnemy = targetAimPoint - _rb.position;

                    // 캐릭터의 회전(lookDir)은 상하로 꺾이지 않도록 수평만 적용
                    Vector3 flatDir = dirToEnemy;
                    flatDir.y = 0f;
                    lookDir = flatDir.sqrMagnitude > 0.0001f ? flatDir.normalized : inputDir;

                    // 실제 총알 발사 위치(FirePoint)에서 타겟 콜라이더 중심을 향하는 3D 방향 계산
                    Vector3 fireOrigin = (shooter != null && shooter.FirePoint != null)
                        ? shooter.FirePoint.position
                        : _rb.position;
                    Vector3 muzzleToTarget = targetAimPoint - fireOrigin;
                    Vector3 flatMuzzleToTarget = muzzleToTarget;
                    flatMuzzleToTarget.y = 0f;
                    if (Vector3.Dot(flatMuzzleToTarget, lookDir) <= 0.1f)
                    {
                        Vector3 bodyOrigin = new Vector3(_rb.position.x, fireOrigin.y, _rb.position.z);
                        muzzleToTarget = targetAimPoint - bodyOrigin;
                    }
                    Vector3 aimDir = muzzleToTarget.sqrMagnitude > 0.0001f ? muzzleToTarget.normalized : lookDir;

                    if (shooter != null)
                    {
                        if (!_isShooting)
                        {
                            _isShooting = true;
                            shooter.SetTrigger(true, aimDir);
                        }
                        else
                        {
                            shooter.UpdateAimDirection(aimDir);
                        }
                    }
                }
                else
                {
                    // 부채꼴 내에 적이 없으면 조이스틱 방향만 바라보고 사격 중지
                    lookDir = inputDir;

                    if (shooter != null && _isShooting)
                    {
                        _isShooting = false;
                        shooter.SetTrigger(false);
                    }
                }
            }
            else if (shotType == 2) // 포물선형
            {
                // 포물선 조준: 플레이어 중심에서 스틱 방향으로 (스틱 입력량 * 최대 사거리)만큼 떨어진 위치
                Vector3 targetPosition = _rb.position + (inputDir * searchRadius * inputMag);
                
                // 지형의 높낮이를 고려하여 천장(ObscurableCeiling)을 제외한 실제 바닥의 Y좌표를 찾습니다.
                if (ParabolicObstacleUtility.TrySampleGroundY(targetPosition, _rb.position.y, transform, Physics.DefaultRaycastLayers, out float groundY))
                {
                    targetPosition.y = groundY;
                }
                else
                {
                    // 바닥을 찾지 못했다면(예: 허공) 플레이어의 발밑 높이로 대체
                    targetPosition.y = _rb.position.y;
                }

                lookDir = inputDir; // 캐릭터는 입력 방향을 바라봄

                float fireProgress = -1f;
                float fireDuration = 0f;
                if (shooter != null)
                {
                    if (!_isShooting || !shooter.IsTriggerPulled)
                    {
                        _isShooting = true;
                        shooter.SetTrigger(true, lookDir, targetPosition);
                    }
                    else
                    {
                        shooter.UpdateAimDirection(lookDir, targetPosition);
                    }

                    fireProgress = shooter.GetParabolicFireProgress();
                    if (fireProgress >= 0f && shooter.CurrentAmmoData != null)
                    {
                        fireDuration = shooter.CurrentAmmoData.fireRate;
                    }
                }

                if (_sectorIndicator != null)
                {
                    _sectorIndicator.DrawCircle(explosionRadius, targetPosition, fireProgress, fireDuration);
                }
            }
        }
        else
        {
            // 우측 조이스틱 입력을 놓았을 때 인디케이터 숨기기
            if (_sectorIndicator != null)
            {
                _sectorIndicator.Hide();
            }

            // 우측 조이스틱 입력을 놓았을 때 총기 발사 중지
            if (shooter != null && _isShooting)
            {
                _isShooting = false;
                shooter.SetTrigger(false);
            }

            // 우측 조이스틱 입력은 없지만 이동 입력이 있는 경우 이동 방향으로 회전
            if (combinedInput.sqrMagnitude > 0.001f)
            {
                lookDir = new Vector3(combinedInput.x, 0f, combinedInput.y);
            }
        }

        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(lookDir, Vector3.up);
            _rb.MoveRotation(Quaternion.RotateTowards(_rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime));
        }
    }

    public void StartRoll(float duration, float distance, float invincibleTime)
    {
        if (_isRolling || !IsOwner || IsInputLocked || IsUsingItem || duration <= 0f) return;
        if (IsControlOverrideBlockingRoll()) return;
        NotifyControlOverridesBeforeRoll();
        _rollRoutine = StartCoroutine(RollRoutine(duration, distance, invincibleTime));
    }

    private void OnCollisionEnter(Collision collision) => ForwardCollisionToOverrides(collision);

    private void OnCollisionStay(Collision collision) => ForwardCollisionToOverrides(collision);

    private void ForwardCollisionToOverrides(Collision collision)
    {
        if (!IsOwner || IsInputLocked) return;
        CollectControlOverrides(_controlOverrideBuffer);
        for (int i = 0; i < _controlOverrideBuffer.Count; i++)
        {
            var ov = _controlOverrideBuffer[i];
            if (ov.IsControlOverrideActive)
            {
                ov.OnCharacterCollision(this, collision);
            }
        }
    }

    public void RequestRamHit(
        NetworkObject targetNetObj,
        float damage,
        Vector3 hitPoint,
        Vector3 hitNormal,
        long hitSourceKey,
        float hitCooldown,
        Vector3 knockbackDir,
        float knockbackSpeed,
        float knockbackDuration)
    {
        if (!IsOwner || !IsSpawned || damage <= 0f) return;
        NetworkObjectReference targetRef = targetNetObj != null ? new NetworkObjectReference(targetNetObj) : default;
        RequestRamHitServerRpc(
            targetRef,
            targetNetObj != null,
            damage,
            hitPoint,
            hitNormal,
            hitSourceKey,
            hitCooldown,
            knockbackDir,
            knockbackSpeed,
            knockbackDuration);
    }

    [ServerRpc]
    private void RequestRamHitServerRpc(
        NetworkObjectReference targetRef,
        bool hasTargetRef,
        float damage,
        Vector3 hitPoint,
        Vector3 hitNormal,
        long hitSourceKey,
        float hitCooldown,
        Vector3 knockbackDir,
        float knockbackSpeed,
        float knockbackDuration)
    {
        Scavenger.Network.ServerMatchWatchdog.NotifyClientActivity(OwnerClientId);
        if (_health == null || _health.IsDead || HasCleared || damage <= 0f) return;

        IDamageable damageable = null;
        EntityMovement movement = null;
        if (hasTargetRef && targetRef.TryGet(out NetworkObject netObj) && netObj != null)
        {
            damageable = netObj.GetComponentInParent<IDamageable>();
            movement = netObj.GetComponentInParent<EntityMovement>();
        }
        else
        {
            Collider[] cols = Physics.OverlapSphere(hitPoint, 0.75f);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i].transform.root == transform.root) continue;
                var candidate = cols[i].GetComponentInParent<IDamageable>();
                if (candidate != null)
                {
                    damageable = candidate;
                    movement = cols[i].GetComponentInParent<EntityMovement>();
                    break;
                }
            }
        }

        if (damageable != null)
        {
            float scaledDamage = damage * GetActiveAttackMultiplier();
            DamageInfo info = new DamageInfo(
                scaledDamage,
                gameObject,
                hitPoint,
                hitNormal,
                0,
                transform.position,
                hitSourceKey,
                hitCooldown);
            damageable.TakeDamage(info);
        }

        if (movement != null && knockbackSpeed > 0f && knockbackDuration > 0f)
        {
            movement.ApplyKnockback(knockbackDir, knockbackSpeed, knockbackDuration);
        }
    }

    /// <summary>외부 공격에 의한 수평 넉백을 오너 클라이언트 이동에 적용합니다.</summary>
    public void ApplyKnockback(Vector3 direction, float speed, float duration)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f || speed <= 0f || duration <= 0f) return;
        if (_health != null && (_health.IsDead || _health.IsInvincible || _health.IsClearProtected)) return;

        Vector3 normalizedDir = direction.normalized;
        if (IsOwner)
        {
            ApplyKnockbackLocal(normalizedDir, speed, duration);
        }
        else if (IsServer && IsSpawned)
        {
            ApplyKnockbackClientRpc(
                normalizedDir,
                speed,
                duration,
                new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } });
        }
    }

    [ClientRpc]
    private void ApplyKnockbackClientRpc(Vector3 direction, float speed, float duration, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        ApplyKnockbackLocal(direction, speed, duration);
    }

    private void ApplyKnockbackLocal(Vector3 normalizedDirection, float speed, float duration)
    {
        if (_isRolling || IsInputLocked) return;
        if (_health != null && (_health.IsDead || _health.IsInvincible || _health.IsClearProtected)) return;

        _knockbackDirection = normalizedDirection;
        _knockbackSpeed = speed;
        _knockbackDuration = Mathf.Max(0.01f, duration);
        _knockbackEndTime = Time.time + _knockbackDuration;
    }

    public void BroadcastCharacterFullBodyState(string stateName, bool returnToLocomotion = false)
    {
        if (!IsOwner || !IsSpawned) return;
        BroadcastCharacterFullBodyStateServerRpc(stateName, returnToLocomotion);
    }

    [ServerRpc]
    private void BroadcastCharacterFullBodyStateServerRpc(string stateName, bool returnToLocomotion)
    {
        Scavenger.Network.ServerMatchWatchdog.NotifyClientActivity(OwnerClientId);
        BroadcastCharacterFullBodyStateClientRpc(stateName, returnToLocomotion);
    }

    [ClientRpc]
    private void BroadcastCharacterFullBodyStateClientRpc(string stateName, bool returnToLocomotion)
    {
        if (IsOwner) return;
        var presenter = GetAnimationPresenter();
        if (presenter == null) return;
        if (returnToLocomotion)
        {
            presenter.StopPlayback();
        }
        else if (!string.IsNullOrEmpty(stateName))
        {
            presenter.PlayFullBody(stateName);
        }
    }

    private System.Collections.IEnumerator RollRoutine(float duration, float distance, float invincibleTime)
    {
        int interruptionVersion = _presentationInterruptionVersion;
        var rollPresenter = GetAnimationPresenter();
        int rollPlayback = rollPresenter != null ? rollPresenter.PlayRoll(duration) : 0;
        SetRolling(true);
        SoundManager.PlayAt(SoundKey.Roll, transform.position);
        if (IsSpawned) BroadcastRollStartServerRpc(duration);
        if (_health != null && invincibleTime > 0f) _health.SetInvincible(this, true, invincibleTime + 0.5f);

        Vector2 combinedInput = _keyboardInput + _joystickInput;
        Vector3 rollDir = transform.forward;
        if (combinedInput.sqrMagnitude > 0.001f)
        {
            combinedInput.Normalize();
            rollDir = new Vector3(combinedInput.x, 0f, combinedInput.y);
        }

        if (shooter != null && _isShooting)
        {
            _isShooting = false;
            shooter.SetTrigger(false);
        }

        float elapsedTime = 0f;
        bool invincibilityEnded = false;
        float speed = distance / duration;

        Vector3 localMoveDir = transform.InverseTransformDirection(rollDir);
        _netAnimInput.Value = new Vector2(localMoveDir.x, localMoveDir.z);

        while (elapsedTime < duration)
        {
            yield return new WaitForFixedUpdate();

            if (IsInputLocked || interruptionVersion != _presentationInterruptionVersion)
            {
                break;
            }

            elapsedTime += Time.fixedDeltaTime;

            if (!invincibilityEnded && elapsedTime >= invincibleTime)
            {
                invincibilityEnded = true;
                if (_health != null) _health.SetInvincible(this, false);
            }

            MoveWithCollision(rollDir * (speed * Time.fixedDeltaTime));

            if (rollDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(rollDir, Vector3.up);
                _rb.MoveRotation(Quaternion.RotateTowards(_rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime));
            }
        }

        if (rollPresenter != null && interruptionVersion == _presentationInterruptionVersion)
            rollPresenter.FinishFullBody(rollPlayback, true);

        if (_health != null) _health.SetInvincible(this, false);
        PlayerCollisionMover.ZeroHorizontalVelocity(_rb);
        SetRolling(false);
        _rollRoutine = null;
    }

    [ServerRpc]
    private void BroadcastRollStartServerRpc(float duration)
    {
        Scavenger.Network.ServerMatchWatchdog.NotifyClientActivity(OwnerClientId);
        if (duration <= 0f || _deathHandled) return;
        BroadcastRollStartClientRpc(duration);
    }

    [ClientRpc]
    public void NotifyAfkWarningClientRpc(int remainingSeconds, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        string msg = LocalizationManager.HasKey("UI_MP_AFK_WARNING")
            ? LocalizationManager.Get("UI_MP_AFK_WARNING", remainingSeconds)
            : $"조작이 감지되지 않습니다. {remainingSeconds}초 후 로비로 이동합니다.";
        Scavenger.Network.NetworkRequestManager.Instance.ShowToast(msg);
    }

    [ClientRpc]
    private void BroadcastRollStartClientRpc(float duration)
    {
        if (IsOwner || _deathHandled || duration <= 0f) return;
        StopRemoteRoll();
        _remoteRollRoutine = StartCoroutine(RemoteRollRoutine(duration));
    }

    [ServerRpc]
    private void BroadcastRollCancelServerRpc()
    {
        BroadcastRollCancelClientRpc();
    }

    [ClientRpc]
    private void BroadcastRollCancelClientRpc()
    {
        if (IsOwner) return;
        StopRemoteRoll();
    }

    private System.Collections.IEnumerator RemoteRollRoutine(float duration)
    {
        var presenter = GetAnimationPresenter();
        int token = presenter != null ? presenter.PlayRoll(duration) : 0;
        if (token == 0)
        {
            _remoteRollRoutine = null;
            yield break;
        }
        _remoteRollPlayback = token;
        SoundManager.PlayAt(SoundKey.Roll, transform.position);

        float elapsed = 0f;
        while (elapsed < duration && !_deathHandled && presenter != null && presenter.IsCurrentPlayback(token))
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (presenter != null && !_deathHandled && presenter.IsCurrentPlayback(token))
        {
            presenter.FinishFullBody(token, true);
        }

        if (_remoteRollPlayback == token) _remoteRollPlayback = 0;
        _remoteRollRoutine = null;
    }

    public BaseUltimateSkill GetActiveUltimateSkill()
    {
        int activeIndex = ActiveSlotIndex;
        if (activeIndex >= 0 && activeIndex < _characterModels.Length)
        {
            GameObject activeModel = _characterModels[activeIndex];
            if (activeModel != null)
            {
                return activeModel.GetComponent<BaseUltimateSkill>();
            }
        }
        return null;
    }

    public BaseCharacterSkill FindActiveCharacterSkill(SkillData data)
    {
        if (data == null) return null;
        GameObject activeModel = GetActiveCharacterModel();
        if (activeModel == null) return null;
        var skills = activeModel.GetComponents<BaseCharacterSkill>();
        for (int i = 0; i < skills.Length; i++)
        {
            if (skills[i] != null && skills[i].HandlesSkill(data))
                return skills[i];
        }
        return null;
    }

    public void CollectAllCharacterSkills(List<BaseCharacterSkill> results)
    {
        results.Clear();
        for (int i = 0; i < _characterModels.Length; i++)
        {
            if (_characterModels[i] == null) continue;
            var skills = _characterModels[i].GetComponents<BaseCharacterSkill>();
            for (int j = 0; j < skills.Length; j++)
            {
                if (skills[j] != null) results.Add(skills[j]);
            }
        }
    }

    public void PlayShootAnimation()
    {
        if (!IsInputLocked) GetAnimationPresenter()?.PlayShoot();
    }

    public void PlayReloadAnimation()
    {
        if (!IsInputLocked) GetAnimationPresenter()?.PlayReload();
    }

    public bool PlayReloadAnimation(float duration)
    {
        if (IsInputLocked) return false;
        var presenter = GetAnimationPresenter();
        return presenter == null || presenter.PlayReload(duration);
    }

    public bool PlayReloadAnimation(float duration, bool firstRound)
    {
        return !IsInputLocked && GetAnimationPresenter()?.PlayReload(duration, firstRound) == true;
    }

    public void FinishReloadAnimation() => GetAnimationPresenter()?.FinishReload();
    public void CancelReloadAnimation() => GetAnimationPresenter()?.CancelReload();
    public bool IsReloadPoseActive() => GetAnimationPresenter()?.IsReloadPoseActive() == true;

    public void PlayCinematic(string stateName, bool restoreState, System.Action onComplete,
        System.Action onCancelled = null)
    {
        if (!IsOwner) { onCancelled?.Invoke(); return; }
        if (!isActiveAndEnabled || _deathHandled)
        {
            Debug.LogError($"[PlayerController] {stateName} 연출을 시작할 수 없습니다. active={isActiveAndEnabled}, dead={_deathHandled}", this);
            onCancelled?.Invoke();
            return;
        }
        // GameFlowManager waits for a running ultimate before requesting Exit.
        var ultimate = GetActiveUltimateSkill();
        if (ultimate != null && ultimate.IsPresentationPlaying)
        {
            Debug.LogError($"[PlayerController] 궁극기 완료 전에 {stateName} 연출이 요청됐습니다.", this);
            onCancelled?.Invoke();
            return;
        }
        if (_cinematicRoutine != null) InterruptPresentation();
        if (!isActiveAndEnabled) { onCancelled?.Invoke(); return; }
        _cinematicOnComplete = onComplete;
        _cinematicOnCancelled = onCancelled;
        _cinematicRoutine = StartCoroutine(PlayCinematicRoutine(stateName, restoreState));
    }

    /// <summary>Abnormal interruption never invokes the successful-completion callback.</summary>
    public void InterruptPresentation() => InterruptPresentation(true);

    private void InterruptPresentation(bool clearGameplayInput)
    {
        if (_interruptingPresentation) return;
        _interruptingPresentation = true;
        try
        {
            ++_presentationInterruptionVersion;
            if (clearGameplayInput) ClearGameplayInput();
            StopRoll();
            CancelCinematic();
            GetActiveUltimateSkill()?.CancelPresentation();
            _animationPresenter?.StopPlayback();
            PresentationInterrupted?.Invoke();
        }
        finally { _interruptingPresentation = false; }
    }

    private void StopCinematicSound()
    {
        _cinematicSoundHandle?.Stop();
        _cinematicSoundHandle = null;
    }

    private void CancelCinematic()
    {
        bool wasPlaying = _isCinematicPlaying;
        StopCinematicSound();
        if (_cinematicRoutine != null) StopCoroutine(_cinematicRoutine);
        _cinematicRoutine = null;
        _activeCinematicController?.CancelCinematic();
        _activeCinematicController = null;
        _animationPresenter?.CancelFullBody(_cinematicAnimationToken);
        _cinematicAnimationToken = 0;
        _cinematicCameraToken = 0;
        _isCinematicPlaying = false;
        if (wasPlaying && IsOwner && MenuToggleController.Instance != null)
            MenuToggleController.Instance.SetUIVisibility(true);
        var cancelled = _cinematicOnCancelled;
        _cinematicOnComplete = null;
        _cinematicOnCancelled = null;
        cancelled?.Invoke();
    }

    private System.Collections.IEnumerator PlayCinematicRoutine(string stateName, bool restoreState)
    {
        _isCinematicPlaying = true;
        if (MenuToggleController.Instance != null) MenuToggleController.Instance.SetUIVisibility(false);
        ClearGameplayInput();
        // Ensure the coroutine handle is recorded before any cancellation path can run.
        yield return null;

        var presenter = GetAnimationPresenter();
        var model = GetActiveCharacterModel();
        if (model == null && presenter != null) model = presenter.gameObject;
        if (presenter == null || model == null)
        {
            FailCinematic(stateName, "활성 캐릭터 모델 또는 Animator/CharacterAnimationPresenter가 없습니다.");
            yield break;
        }
        _cinematicAnimationToken = presenter.PlayFullBody(stateName);
        if (_cinematicAnimationToken == 0)
        {
            FailCinematic(stateName, $"Animator 상태가 없거나 재생할 수 없습니다. model={model.name}");
            yield break;
        }
        int playback = _cinematicAnimationToken;

        transform.rotation = Quaternion.LookRotation(Vector3.back);
        if (_rb != null) _rb.rotation = transform.rotation;
        _activeCinematicController = model.GetComponent<CharacterCinematicController>();
        if (_activeCinematicController == null || _activeCinematicController.CinematicCamera == null)
        {
            FailCinematic(stateName, $"CharacterCinematicController 또는 시네마틱 카메라가 없습니다. model={model.name}");
            yield break;
        }
        _cinematicCameraToken = _activeCinematicController.BeginCinematic(stateName, IsOwner);
        if (_cinematicCameraToken == 0)
        {
            FailCinematic(stateName, $"시네마틱 카메라를 시작하지 못했습니다. model={model.name}");
            yield break;
        }
        StopCinematicSound();
        if (stateName == "Entering")
            _cinematicSoundHandle = SoundManager.PlayLoop(SoundKey.DroneEntry);
        else if (stateName == "Exit")
            _cinematicSoundHandle = SoundManager.PlayLoop(SoundKey.DroneExit);
        float waitTime = 2f;
        bool durationResolved = false;
        float returnLead = _activeCinematicController.CameraReturnLeadSeconds;
        yield return presenter.WaitForDuration(playback, duration => { waitTime = duration; durationResolved = true; });
        if (!presenter.IsCurrentPlayback(playback))
        {
            FailCinematic(stateName, "길이 확인 중 애니메이션 재생이 중단됐습니다.");
            yield break;
        }
        if (!durationResolved)
            Debug.LogError($"[PlayerController] {stateName} 애니메이션 길이를 확인하지 못해 임시로 2초를 사용합니다. model={model.name}", this);

        returnLead = Mathf.Clamp(returnLead, 0f, waitTime);
        yield return new WaitForSeconds(Mathf.Max(0f, waitTime - returnLead));
        if (!presenter.IsCurrentPlayback(playback))
        {
            FailCinematic(stateName, "정상 완료 전에 애니메이션 재생이 중단됐습니다.");
            yield break;
        }
        if (restoreState) _activeCinematicController?.EndCinematic(_cinematicCameraToken);
        if (returnLead > 0f) yield return new WaitForSeconds(returnLead);
        if (!presenter.IsCurrentPlayback(playback))
        {
            FailCinematic(stateName, "카메라 복귀 중 애니메이션 재생이 중단됐습니다.");
            yield break;
        }

        presenter.FinishFullBody(playback, restoreState);
        if (!restoreState) _activeCinematicController?.EndCinematic(_cinematicCameraToken, false);
        StopCinematicSound();
        _isCinematicPlaying = false;
        _cinematicRoutine = null;
        _cinematicAnimationToken = 0;
        _cinematicCameraToken = 0;
        // Keep the controller reference so abnormal teardown can release a held Exit view.
        var completed = _cinematicOnComplete;
        _cinematicOnComplete = null;
        _cinematicOnCancelled = null;
        if (restoreState && MenuToggleController.Instance != null)
            MenuToggleController.Instance.SetUIVisibility(true);
        completed?.Invoke();
    }

    private void FailCinematic(string stateName, string reason)
    {
        Debug.LogError($"[PlayerController] {stateName} 연출 오류: {reason}", this);
        CancelCinematic();
    }

    [ClientRpc]
    public void NotifyGameFailedClientRpc()
    {
        if (Scavenger.Manager.GameFlowManager.Instance != null)
        {
            Scavenger.Manager.GameFlowManager.Instance.OnGameFailed();
        }
    }

    public override void OnDestroy()
    {
        s_activePlayers.Remove(this);
        base.OnDestroy();
    }
}
