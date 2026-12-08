using System.Collections;
using System.Collections.Generic;
using Scavenger.Manager;
using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Network
{
    /// <summary>
    /// 데디케이티드 서버에서 개별 플레이어 AFK 킥과 매치 최대 수명을 감시합니다.
    /// </summary>
    public sealed class ServerMatchWatchdog : MonoBehaviour
    {
        public static ServerMatchWatchdog Instance { get; private set; }

        public const float DefaultMaxMatchDurationSeconds = 2700f; // 45분
        public const float DefaultAfkWarningSeconds = 240f; // 4분
        public const float DefaultAfkKickSeconds = 300f; // 5분
        private const float PollIntervalSeconds = 0.5f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private bool overrideDurationsForTesting = false;
        [Min(10f)] [SerializeField] private float testMaxMatchDurationSeconds = 120f;
        [Min(5f)] [SerializeField] private float testAfkWarningSeconds = 15f;
        [Min(10f)] [SerializeField] private float testAfkKickSeconds = 25f;
#endif

        private float MaxMatchDurationSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideDurationsForTesting) return Mathf.Max(10f, testMaxMatchDurationSeconds);
#endif
                return DefaultMaxMatchDurationSeconds;
            }
        }

        private float AfkWarningSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideDurationsForTesting) return Mathf.Max(5f, testAfkWarningSeconds);
#endif
                return DefaultAfkWarningSeconds;
            }
        }

        private float AfkKickSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideDurationsForTesting) return Mathf.Max(AfkWarningSeconds + 5f, testAfkKickSeconds);
#endif
                return DefaultAfkKickSeconds;
            }
        }

        private sealed class ClientActivityState
        {
            public float LastActivityRealtime;
            public bool WarningSent;
            public bool HasLastTransform;
            public Vector3 LastPosition;
            public Quaternion LastRotation;
        }

        private readonly Dictionary<ulong, ClientActivityState> _clients = new Dictionary<ulong, ClientActivityState>();
        private float _pollTimer;
        private float _matchStartRealtime = -1f;
        private bool _shutdownTriggered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (!DedicatedServerBootstrapper.IsDedicatedServer())
            {
                Destroy(this);
                return;
            }

            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void NotifyClientActivity(ulong clientId)
        {
            if (Instance == null) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;

            Instance.MarkClientActive(clientId);
        }

        public void RegisterClient(ulong clientId)
        {
            float now = Time.realtimeSinceStartup;
            if (_matchStartRealtime < 0f)
            {
                _matchStartRealtime = now;
            }

            if (!_clients.TryGetValue(clientId, out var state))
            {
                state = new ClientActivityState();
                _clients[clientId] = state;
            }

            state.LastActivityRealtime = now;
            state.WarningSent = false;
            state.HasLastTransform = false;
        }

        public void UnregisterClient(ulong clientId)
        {
            _clients.Remove(clientId);
        }

        private void MarkClientActive(ulong clientId)
        {
            if (!_clients.TryGetValue(clientId, out var state))
            {
                state = new ClientActivityState();
                _clients[clientId] = state;
            }

            state.LastActivityRealtime = Time.realtimeSinceStartup;
            state.WarningSent = false;
        }

        private void Update()
        {
            if (_shutdownTriggered || !DedicatedServerBootstrapper.IsDedicatedServer()) return;

            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;

            float now = Time.realtimeSinceStartup;

            if (_matchStartRealtime >= 0f && now - _matchStartRealtime >= MaxMatchDurationSeconds)
            {
                _shutdownTriggered = true;
                Debug.LogWarning($"[Watchdog] 매치 최대 시간({MaxMatchDurationSeconds:0}초)을 초과하여 서버를 종료합니다.");
                StartCoroutine(ForceShutdownAllClientsRoutine());
                return;
            }

            _pollTimer += Time.unscaledDeltaTime;
            if (_pollTimer < PollIntervalSeconds) return;
            _pollTimer = 0f;

            bool pauseAfk = MatchStartCoordinator.IsWaitingForMatchStart
                || (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentState != GameResultState.None);

            var connectedClients = new List<NetworkClient>(nm.ConnectedClientsList);
            foreach (var client in connectedClients)
            {
                ulong clientId = client.ClientId;
                if (!_clients.TryGetValue(clientId, out var state))
                {
                    state = new ClientActivityState { LastActivityRealtime = now };
                    _clients[clientId] = state;
                }

                if (pauseAfk)
                {
                    state.LastActivityRealtime = now;
                    state.WarningSent = false;
                    continue;
                }

                var playerObj = client.PlayerObject;
                if (playerObj != null)
                {
                    var health = playerObj.GetComponent<Health>();
                    if (health != null && health.IsDead)
                    {
                        state.LastActivityRealtime = now;
                        state.WarningSent = false;
                        continue;
                    }

                    Vector3 pos = playerObj.transform.position;
                    Quaternion rot = playerObj.transform.rotation;
                    if (!state.HasLastTransform)
                    {
                        state.HasLastTransform = true;
                        state.LastPosition = pos;
                        state.LastRotation = rot;
                    }
                    else if ((pos - state.LastPosition).sqrMagnitude > 0.01f
                        || Quaternion.Angle(state.LastRotation, rot) > 2f)
                    {
                        state.LastPosition = pos;
                        state.LastRotation = rot;
                        state.LastActivityRealtime = now;
                        state.WarningSent = false;
                        continue;
                    }
                }

                float idleSeconds = now - state.LastActivityRealtime;
                if (idleSeconds >= AfkKickSeconds)
                {
                    Debug.LogWarning($"[Watchdog] ClientID {clientId} AFK({idleSeconds:0.0}초)로 연결을 종료합니다.");
                    _clients.Remove(clientId);
                    nm.DisconnectClient(clientId, "afk_kick");
                }
                else if (idleSeconds >= AfkWarningSeconds && !state.WarningSent)
                {
                    state.WarningSent = true;
                    if (playerObj != null && playerObj.TryGetComponent<PlayerController>(out var player))
                    {
                        int remainingSeconds = Mathf.Max(1, Mathf.RoundToInt(AfkKickSeconds - AfkWarningSeconds));
                        player.NotifyAfkWarningClientRpc(remainingSeconds, new ClientRpcParams
                        {
                            Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
                        });
                    }
                }
            }
        }

        private IEnumerator ForceShutdownAllClientsRoutine()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer && nm.IsListening)
            {
                var ids = new List<ulong>(nm.ConnectedClientsIds);
                foreach (ulong clientId in ids)
                {
                    nm.DisconnectClient(clientId, "match_timeout");
                }
            }

            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }
    }
}
