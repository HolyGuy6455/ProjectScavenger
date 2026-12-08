using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Network
{
    public struct MatchStartSyncData : INetworkSerializable, System.IEquatable<MatchStartSyncData>
    {
        public bool IsBarrierActive;
        public bool IsMatchStarted;
        public int ReadyCount;
        public int ExpectedCount;
        public bool HasAssignedSpawn;
        public Vector3 AssignedSpawnPosition;
        public float AssignedSpawnYaw;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref IsBarrierActive);
            serializer.SerializeValue(ref IsMatchStarted);
            serializer.SerializeValue(ref ReadyCount);
            serializer.SerializeValue(ref ExpectedCount);
            serializer.SerializeValue(ref HasAssignedSpawn);
            serializer.SerializeValue(ref AssignedSpawnPosition);
            serializer.SerializeValue(ref AssignedSpawnYaw);
        }

        public bool Equals(MatchStartSyncData other)
        {
            return IsBarrierActive == other.IsBarrierActive
                && IsMatchStarted == other.IsMatchStarted
                && ReadyCount == other.ReadyCount
                && ExpectedCount == other.ExpectedCount
                && HasAssignedSpawn == other.HasAssignedSpawn
                && AssignedSpawnPosition.Equals(other.AssignedSpawnPosition)
                && Mathf.Approximately(AssignedSpawnYaw, other.AssignedSpawnYaw);
        }
    }

    /// <summary>
    /// 서버 권한 기반의 동시 매치 시작 대기 배리어를 조율합니다.
    /// </summary>
    public static class MatchStartCoordinator
    {
        public const float ReadyTimeoutSeconds = 30f;

        private static bool _isBarrierActive;
        private static bool _isMatchStarted = true;
        private static bool _serverMapReady = true;
        private static int _expectedPlayers = 1;
        private static float _firstReadyRealtime = -1f;

        private static readonly HashSet<ulong> _connectedClientIds = new HashSet<ulong>();
        private static readonly HashSet<ulong> _disconnectedClientIds = new HashSet<ulong>();
        private static readonly HashSet<ulong> _readyClientIds = new HashSet<ulong>();
        private static readonly List<PlayerController> _registeredPlayers = new List<PlayerController>();

        private static bool _hasServerSpawnSlots;
        private static readonly Vector3[] _serverSpawnSlots = new Vector3[4];
        private static float _serverSpawnYaw;
        private static readonly Dictionary<ulong, int> _clientSlotIndices = new Dictionary<ulong, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitOnLoad() => Reset();

        /// <summary>매치 시작 배리어 상태를 비활성 기본값으로 초기화합니다.</summary>
        public static void Reset()
        {
            _isBarrierActive = false;
            _isMatchStarted = true;
            _serverMapReady = true;
            _expectedPlayers = 1;
            _firstReadyRealtime = -1f;
            _connectedClientIds.Clear();
            _disconnectedClientIds.Clear();
            _readyClientIds.Clear();
            _registeredPlayers.Clear();
            _hasServerSpawnSlots = false;
            _serverSpawnYaw = 0f;
            _clientSlotIndices.Clear();
        }

        /// <summary>네트워크 세션에서 매치 시작 전 대기 중인지 반환합니다.</summary>
        public static bool IsWaitingForMatchStart
        {
            get
            {
                var nm = NetworkManager.Singleton;
                if (nm == null || !nm.IsListening || nm.ShutdownInProgress) return false;
                if (nm.IsServer) return _isBarrierActive && !_isMatchStarted;
                if (nm.IsClient)
                {
                    return PlayerController.LocalInstance != null
                        && PlayerController.LocalInstance.IsSpawned
                        && !PlayerController.LocalInstance.IsMatchReadyForGameplay;
                }
                return false;
            }
        }

        /// <summary>서버 시작 전에 예상 인원과 맵 로드 대기 여부를 설정해 배리어를 켭니다.</summary>
        public static void ConfigureServerBarrier(int expectedPlayers, bool requireServerMapReady)
        {
            _connectedClientIds.Clear();
            _disconnectedClientIds.Clear();
            _readyClientIds.Clear();
            _registeredPlayers.Clear();

            _isBarrierActive = true;
            _isMatchStarted = false;
            _serverMapReady = !requireServerMapReady;
            _expectedPlayers = Mathf.Max(1, expectedPlayers);
            _firstReadyRealtime = -1f;

            Debug.Log($"[MatchStartCoordinator] 매치 시작 대기 배리어 활성화 (expectedPlayers={_expectedPlayers}, requireServerMapReady={requireServerMapReady})");
        }

        /// <summary>서버 측 맵/오브젝트 로드가 끝났음을 알리고 시작 조건을 재평가합니다.</summary>
        public static void MarkServerMapReady()
        {
            if (!_isBarrierActive || _serverMapReady) return;
            _serverMapReady = true;
            EvaluateAndBroadcast();
        }

        /// <summary>서버가 추첨한 스폰 포인트의 1P~4P 슬롯 좌표를 등록하고 동기화합니다.</summary>
        public static void SetServerSpawnSlots(Vector3[] worldSlots, float spawnYaw)
        {
            if (worldSlots == null || worldSlots.Length == 0) return;
            for (int i = 0; i < 4; i++)
            {
                _serverSpawnSlots[i] = i < worldSlots.Length ? worldSlots[i] : worldSlots[0];
            }
            _serverSpawnYaw = spawnYaw;
            _hasServerSpawnSlots = true;
            BroadcastSyncData();
        }

        private static int GetOrAssignSlotIndex(ulong clientId)
        {
            if (_clientSlotIndices.TryGetValue(clientId, out int idx))
            {
                return idx;
            }
            idx = _clientSlotIndices.Count % 4;
            _clientSlotIndices[clientId] = idx;
            return idx;
        }

        /// <summary>스폰된 플레이어를 등록하고 현재 배리어 동기화 값을 반영합니다.</summary>
        public static void RegisterPlayer(PlayerController player)
        {
            if (player == null) return;
            if (!_registeredPlayers.Contains(player)) _registeredPlayers.Add(player);
            _connectedClientIds.Add(player.OwnerClientId);
            player.ServerSetMatchStartSync(BuildSyncData(player.OwnerClientId));
        }

        /// <summary>디스폰된 플레이어를 해제하고 네트워크가 내려갔다면 상태를 초기화합니다.</summary>
        public static void UnregisterPlayer(PlayerController player)
        {
            if (player != null) _registeredPlayers.Remove(player);
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.ShutdownInProgress)
            {
                Reset();
            }
        }

        /// <summary>실제 접속이 성립한 클라이언트를 기록합니다.</summary>
        public static void HandleClientConnected(ulong clientId)
        {
            if (!_isBarrierActive) return;
            _connectedClientIds.Add(clientId);
        }

        /// <summary>매치 시작 전에 퇴장한 기접속 클라이언트만 예상 인원에서 차감합니다.</summary>
        public static void HandleClientDisconnected(ulong clientId)
        {
            if (!_isBarrierActive || _isMatchStarted) return;
            _readyClientIds.Remove(clientId);
            if (_connectedClientIds.Contains(clientId))
            {
                _disconnectedClientIds.Add(clientId);
            }
            EvaluateAndBroadcast();
        }

        /// <summary>클라이언트 로딩 완료 보고를 기록하고 최초 완료자 기준 유예 타이머를 시작합니다.</summary>
        public static void MarkClientReady(ulong clientId)
        {
            if (!_isBarrierActive) return;
            _connectedClientIds.Add(clientId);
            _disconnectedClientIds.Remove(clientId);
            if (_readyClientIds.Add(clientId))
            {
                if (_firstReadyRealtime < 0f)
                {
                    _firstReadyRealtime = Time.realtimeSinceStartup;
                }
                Debug.Log($"[MatchStartCoordinator] 클라이언트 로딩 완료 보고 수신 (clientId={clientId}, ready={_readyClientIds.Count}/{GetEffectiveExpectedCount()})");
            }
            EvaluateAndBroadcast();
        }

        /// <summary>서버에서 매 프레임 대기 타임아웃 만료 여부를 확인합니다.</summary>
        public static void TickServer()
        {
            if (!_isBarrierActive || _isMatchStarted || !_serverMapReady) return;
            if (_readyClientIds.Count > 0 && _firstReadyRealtime >= 0f
                && (Time.realtimeSinceStartup - _firstReadyRealtime) >= ReadyTimeoutSeconds)
            {
                _isMatchStarted = true;
                Debug.LogWarning($"[MatchStartCoordinator] 대기 타임아웃({ReadyTimeoutSeconds:0}초) 경과 — 준비된 인원({_readyClientIds.Count}/{GetEffectiveExpectedCount()})으로 매치를 시작합니다.");
                BroadcastSyncData();
            }
        }

        private static int GetEffectiveExpectedCount() => Mathf.Max(1, _expectedPlayers - _disconnectedClientIds.Count);

        private static MatchStartSyncData BuildSyncData(ulong clientId)
        {
            Vector3 spawnPos = Vector3.zero;
            if (_hasServerSpawnSlots)
            {
                spawnPos = _serverSpawnSlots[GetOrAssignSlotIndex(clientId)];
            }

            return new MatchStartSyncData
            {
                IsBarrierActive = _isBarrierActive,
                IsMatchStarted = !_isBarrierActive || _isMatchStarted,
                ReadyCount = _readyClientIds.Count,
                ExpectedCount = GetEffectiveExpectedCount(),
                HasAssignedSpawn = _hasServerSpawnSlots,
                AssignedSpawnPosition = spawnPos,
                AssignedSpawnYaw = _serverSpawnYaw
            };
        }

        private static void EvaluateAndBroadcast()
        {
            int effectiveExpected = GetEffectiveExpectedCount();
            if (_isBarrierActive && !_isMatchStarted && _serverMapReady && _readyClientIds.Count >= effectiveExpected)
            {
                _isMatchStarted = true;
                Debug.Log($"[MatchStartCoordinator] 모든 예상 인원 준비 완료 ({_readyClientIds.Count}/{effectiveExpected}) — 매치를 동시에 시작합니다!");
            }
            BroadcastSyncData();
        }

        private static void BroadcastSyncData()
        {
            for (int i = _registeredPlayers.Count - 1; i >= 0; i--)
            {
                var player = _registeredPlayers[i];
                if (player == null || !player.IsSpawned)
                {
                    _registeredPlayers.RemoveAt(i);
                    continue;
                }
                player.ServerSetMatchStartSync(BuildSyncData(player.OwnerClientId));
            }
        }
    }
}
