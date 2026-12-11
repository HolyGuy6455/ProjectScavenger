using System;
using System.Collections.Generic;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Environment
{
    public class ExtractionZone : NetworkBehaviour
    {
        private static readonly List<ExtractionZone> ActiveZones = new List<ExtractionZone>();

        public static IReadOnlyList<ExtractionZone> Zones => ActiveZones;
        public static event Action OnActiveZonesChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveZones.Clear();
            OnActiveZonesChanged = null;
        }

        [Header("Extraction Settings")]
        public float extractionTime = 5.0f;
        
        // 서버에서만 관리: 현재 진입한 플레이어 목록
        private HashSet<ulong> playersInZone = new HashSet<ulong>();
        
        // 모든 클라이언트가 공유하는 탈출 타이머 및 진행 상태
        public NetworkVariable<float> currentExtractionTimer = new NetworkVariable<float>(0f);
        public NetworkVariable<bool> isExtracting = new NetworkVariable<bool>(false);
        private NetworkVariable<float> syncedExtractionTime = new NetworkVariable<float>(5f);
        private NetworkVariable<int> syncedPlayersInZone = new NetworkVariable<int>(0);
        private NetworkVariable<int> syncedRequiredPlayers = new NetworkVariable<int>(1);

        private bool _hasExtracted = false;
        private readonly List<ulong> _pruneBuffer = new List<ulong>();

        private static bool IsOfflineMode => NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
        private bool CanProcessServerOrOfflineLogic => IsOfflineMode || (IsServer && IsSpawned);

        private void Start()
        {
            // Addressables 스테이지 씬에 직접 배치된 미스폰 복사본은 클라이언트에서 제거하여
            // 서버가 동적 스폰한 ExtractionZone만 남깁니다. (Awake 시점에는 동적 스폰도 !IsSpawned이므로 Start 사용)
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
                && !NetworkManager.Singleton.IsServer && !IsSpawned)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            if (IsOfflineMode)
            {
                RegisterActiveZone();
            }
        }

        private void OnDisable()
        {
            UnregisterActiveZone();
        }

        private void RegisterActiveZone()
        {
            if (!ActiveZones.Contains(this))
            {
                ActiveZones.Add(this);
                OnActiveZonesChanged?.Invoke();
            }
        }

        private void UnregisterActiveZone()
        {
            if (ActiveZones.Remove(this))
            {
                OnActiveZonesChanged?.Invoke();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!CanProcessServerOrOfflineLogic || _hasExtracted) return;

            var networkObject = other.GetComponentInParent<NetworkObject>();
            if (networkObject != null && other.gameObject != networkObject.gameObject) return;

            bool isOffline = IsOfflineMode;
            bool isPlayer = isOffline
                ? other.CompareTag("Player")
                : (networkObject != null && networkObject.IsPlayerObject);

            if (!isPlayer) return;

            var health = other.GetComponentInParent<Health>();
            if (health != null && health.IsDead) return;

            ulong clientId = (!isOffline && networkObject != null) ? networkObject.OwnerClientId : 0;
            playersInZone.Add(clientId);
            CheckExtractionState();
        }

        private void OnTriggerExit(Collider other)
        {
            if (!CanProcessServerOrOfflineLogic || _hasExtracted) return;

            var networkObject = other.GetComponentInParent<NetworkObject>();
            if (networkObject != null && other.gameObject != networkObject.gameObject) return;

            bool isOffline = IsOfflineMode;
            bool isPlayer = isOffline
                ? other.CompareTag("Player")
                : (networkObject != null && networkObject.IsPlayerObject);

            if (!isPlayer) return;

            ulong clientId = (!isOffline && networkObject != null) ? networkObject.OwnerClientId : 0;
            playersInZone.Remove(clientId);
            CheckExtractionState();
        }

        private void PruneInvalidPlayersInZone(bool isOffline)
        {
            if (playersInZone.Count == 0) return;

            if (isOffline)
            {
                if (PlayerController.LocalInstance != null
                    && PlayerController.LocalInstance.TryGetComponent<Health>(out var localHealth)
                    && localHealth.IsDead)
                {
                    playersInZone.Clear();
                }
                return;
            }

            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

            _pruneBuffer.Clear();
            foreach (ulong id in playersInZone)
            {
                if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(id, out var client)
                    || client.PlayerObject == null
                    || !client.PlayerObject.TryGetComponent<Health>(out var h)
                    || h.IsDead)
                {
                    _pruneBuffer.Add(id);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                playersInZone.Remove(_pruneBuffer[i]);
            }
            _pruneBuffer.Clear();
        }

        private void CheckExtractionState()
        {
            if (!CanProcessServerOrOfflineLogic || _hasExtracted) return;

            bool isOffline = IsOfflineMode;
            PruneInvalidPlayersInZone(isOffline);

            // 요구 플레이어 수를 생존자 기준으로 가져옵니다. 0명 이하일 경우 1로 고정하여 예외 처리
            int requiredPlayers = GetRequiredPlayersCount();
            if (isOffline)
            {
                localPlayersInZone = playersInZone.Count;
                localRequiredPlayers = requiredPlayers;
            }
            else
            {
                syncedPlayersInZone.Value = playersInZone.Count;
                syncedRequiredPlayers.Value = requiredPlayers;
            }

            if (playersInZone.Count > 0 && playersInZone.Count >= requiredPlayers)
            {
                if (isOffline)
                {
                    if (!isExtractingLocal)
                    {
                        Debug.Log("[ExtractionZone] 플레이어 진입. 탈출 카운트다운을 시작합니다. (오프라인 모드)");
                        isExtractingLocal = true;
                        SoundManager.Play(SoundKey.ExtractionStart);
                        if (Scavenger.Manager.GameFlowManager.Instance != null)
                            Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, true);
                    }
                }
                else
                {
                    if (!isExtracting.Value)
                    {
                        Debug.Log("[ExtractionZone] 모든 플레이어가 모였습니다. 탈출 카운트다운을 시작합니다.");
                        isExtracting.Value = true;
                    }
                }
            }
            else
            {
                if (isOffline)
                {
                    if (isExtractingLocal)
                    {
                        Debug.Log("[ExtractionZone] 플레이어가 구역을 이탈하여 탈출이 취소되었습니다.");
                        isExtractingLocal = false;
                        if (Scavenger.Manager.GameFlowManager.Instance != null)
                            Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, false);
                    }
                    localExtractionTimer = 0f;
                }
                else
                {
                    if (isExtracting.Value)
                    {
                        Debug.Log("[ExtractionZone] 플레이어가 구역을 이탈하여 탈출이 취소되었습니다.");
                    }
                    isExtracting.Value = false;
                    currentExtractionTimer.Value = 0f;
                }
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _hasExtracted = false;
            playersInZone.Clear();
            RegisterActiveZone();

            if (IsServer)
            {
                syncedExtractionTime.Value = extractionTime;
                syncedPlayersInZone.Value = 0;
                syncedRequiredPlayers.Value = GetRequiredPlayersCount();
            }
            else
            {
                extractionTime = syncedExtractionTime.Value;
            }

            syncedExtractionTime.OnValueChanged += HandleExtractionTimeChanged;
            isExtracting.OnValueChanged += HandleExtractionStateChanged;
            if (isExtracting.Value && Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, true);
            }

            if (Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Scavenger.Manager.GameFlowManager.Instance.OnAlivePlayersChanged += HandleAlivePlayersChanged;
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            UnregisterActiveZone();
            syncedExtractionTime.OnValueChanged -= HandleExtractionTimeChanged;
            isExtracting.OnValueChanged -= HandleExtractionStateChanged;
            if (Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, false);
                Scavenger.Manager.GameFlowManager.Instance.OnAlivePlayersChanged -= HandleAlivePlayersChanged;
            }
        }

        private void HandleExtractionTimeChanged(float previousValue, float newValue)
        {
            extractionTime = newValue;
        }

        private void HandleAlivePlayersChanged(int aliveCount)
        {
            // 누군가 죽거나 나가서 생존자 수가 변하면 탈출 조건을 다시 평가합니다.
            if (CanProcessServerOrOfflineLogic && !_hasExtracted)
            {
                CheckExtractionState();
            }
        }

        private void HandleExtractionStateChanged(bool previousValue, bool newValue)
        {
            if (!previousValue && newValue) SoundManager.Play(SoundKey.ExtractionStart);
            if (Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, newValue);
            }
        }

        private static int GetRequiredPlayersCount()
        {
            return Scavenger.Manager.GameFlowManager.Instance != null
                ? Mathf.Max(1, Scavenger.Manager.GameFlowManager.Instance.GetAlivePlayersCount())
                : 1;
        }

        private bool isExtractingLocal = false;
        private float localExtractionTimer = 0f;
        private int localPlayersInZone = 0;
        private int localRequiredPlayers = 1;

        public bool IsExtracting => (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned) ? isExtracting.Value : isExtractingLocal;
        public float CurrentExtractionTimer => (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned) ? currentExtractionTimer.Value : localExtractionTimer;
        public int PlayersInZoneCount => (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned) ? syncedPlayersInZone.Value : localPlayersInZone;
        public int RequiredPlayersCount => (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && IsSpawned) ? syncedRequiredPlayers.Value : localRequiredPlayers;
        public bool IsWaitingForPlayers => !IsExtracting && PlayersInZoneCount > 0 && PlayersInZoneCount < RequiredPlayersCount;

        private void Update()
        {
            if (!CanProcessServerOrOfflineLogic || _hasExtracted) return;
            if (Scavenger.Network.MatchStartCoordinator.IsWaitingForMatchStart) return;

            if (IsOfflineMode)
            {
                if (isExtractingLocal)
                {
                    localExtractionTimer += Time.deltaTime;
                    if (localExtractionTimer >= extractionTime)
                    {
                        _hasExtracted = true;
                        isExtractingLocal = false;
                        localPlayersInZone = 0;
                        if (Scavenger.Manager.GameFlowManager.Instance != null)
                        {
                            Scavenger.Manager.GameFlowManager.Instance.NotifyExtractionState(this, false);
                        }
                        DoExtract();
                    }
                }
            }
            else
            {
                if (isExtracting.Value)
                {
                    currentExtractionTimer.Value += Time.deltaTime;
                    if (currentExtractionTimer.Value >= extractionTime)
                    {
                        _hasExtracted = true;
                        isExtracting.Value = false;
                        syncedPlayersInZone.Value = 0;
                        // 클라이언트 연출 통지보다 먼저 서버의 피해 판정을 차단합니다.
                        foreach (var client in NetworkManager.ConnectedClientsList)
                        {
                            if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<Health>(out var health))
                            {
                                health.GrantClearProtection();
                            }
                            else
                            {
                                Debug.LogWarning($"[ExtractionZone] 클리어 보호 대상 Player/Health를 찾을 수 없습니다. ClientId={client.ClientId}", this);
                            }
                        }
                        if (Scavenger.Network.SessionLootLedgerUploader.IsConfigured)
                        {
                            StartCoroutine(FlushLootLedgerThenExtractRoutine());
                        }
                        else
                        {
                            ExtractAllPlayersClientRpc();
                        }
                    }
                }
            }
        }

        private System.Collections.IEnumerator FlushLootLedgerThenExtractRoutine()
        {
            yield return Scavenger.Network.SessionLootLedgerUploader.UploadSnapshotRoutine(2f);
            ExtractAllPlayersClientRpc();
        }

        [ClientRpc]
        private void ExtractAllPlayersClientRpc()
        {
            DoExtract();
        }

        private void DoExtract()
        {
            Debug.Log("[ExtractionZone] 탈출 성공!");
            SoundManager.Play(SoundKey.ExtractionComplete);
            if (Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Scavenger.Manager.GameFlowManager.Instance.OnGameCleared();
            }
        }
    }
}
