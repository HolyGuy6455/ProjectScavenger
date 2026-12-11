using System;
using System.Threading.Tasks;
using Scavenger.Core;
using Scavenger.Manager;
using Scavenger.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Scavenger.Network
{
    public enum SessionContext
    {
        Inactive,
        Outgame,
        Singleplayer,
        Multiplayer
    }

    public enum SessionExpiryReason
    {
        None,
        IdleTimeout,
        DailyReset,
        Unauthorized,
        ConnectionLost
    }

    /// <summary>
    /// Outgame, 싱글플레이, 멀티플레이 컨텍스트별 세션 만료·백그라운드 복귀·연결 끊김 정책을 조율합니다.
    /// </summary>
    public sealed class SessionLifecycleManager : MonoBehaviour
    {
        public static SessionLifecycleManager Instance { get; private set; }

        public const float DefaultOutgameSoftResumeSeconds = 5f;
        public const float DefaultOutgameExpireSeconds = 1800f;
        public const float DefaultMultiplayerExpireToTitleSeconds = 1800f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Header("Debug / Test Overrides")]
        [SerializeField] private bool overrideTimeoutsForTesting = false;
        [Min(1f)] [SerializeField] private float testOutgameSoftResumeSeconds = 5f;
        [Min(5f)] [SerializeField] private float testOutgameExpireSeconds = 30f;
        [Min(5f)] [SerializeField] private float testMultiplayerExpireToTitleSeconds = 30f;
#endif

        private float OutgameSoftResumeSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideTimeoutsForTesting) return Mathf.Max(1f, testOutgameSoftResumeSeconds);
#endif
                return DefaultOutgameSoftResumeSeconds;
            }
        }

        private float OutgameExpireSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideTimeoutsForTesting) return Mathf.Max(5f, testOutgameExpireSeconds);
#endif
                return DefaultOutgameExpireSeconds;
            }
        }

        private float MultiplayerExpireToTitleSeconds
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (overrideTimeoutsForTesting) return Mathf.Max(5f, testMultiplayerExpireToTitleSeconds);
#endif
                return DefaultMultiplayerExpireToTitleSeconds;
            }
        }

        public SessionContext CurrentContext { get; private set; } = SessionContext.Inactive;

        private bool _isBackgrounded;
        private DateTime _backgroundedAtUtc;
        private DateTime _lastOutgameActivityUtc;
        private float _pollAccumulator;
        private SessionExpiryReason _pendingOutgameExpiryReason = SessionExpiryReason.None;
        private bool _isModalShowing;
        private bool _isTransitioning;
        private bool _intentionalMatchExit;
        private bool _isSoftResuming;

        private NetworkManager _subscribedNetworkManager;
        private NetworkPartyManager _subscribedPartyManager;
        private Canvas _overlayCanvas;
        private DefaultConfirmPopup _noticePopup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInitialized()
        {
            if (DedicatedServerBootstrapper.IsDedicatedServer()) return;
            if (Instance != null) return;

            var existing = FindFirstObjectByType<SessionLifecycleManager>();
            if (existing != null)
            {
                Instance = existing;
                return;
            }

            var go = new GameObject(nameof(SessionLifecycleManager));
            Instance = go.AddComponent<SessionLifecycleManager>();
        }

        private void Awake()
        {
            if (DedicatedServerBootstrapper.IsDedicatedServer())
            {
                Destroy(gameObject);
                return;
            }

            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            _lastOutgameActivityUtc = DateTime.UtcNow;
            RefreshContext();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            NetworkRequestManager.OnUnauthorizedResponse += HandleUnauthorizedResponse;
            SyncDynamicSubscriptions();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            NetworkRequestManager.OnUnauthorizedResponse -= HandleUnauthorizedResponse;
            UnsubscribeNetworkManager();
            UnsubscribePartyManager();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void MarkIntentionalMatchExit()
        {
            _intentionalMatchExit = true;
        }

        public void NotifyUnrecoverableAuthFailure()
        {
            if (CurrentContext == SessionContext.Inactive) return;

            if (CurrentContext == SessionContext.Singleplayer)
            {
                SetPendingOutgameExpiry(SessionExpiryReason.Unauthorized);
                return;
            }

            ExpireToTitle(SessionExpiryReason.Unauthorized);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;

            _intentionalMatchExit = false;
            _isTransitioning = false;
            if (_noticePopup != null && _noticePopup.gameObject.activeSelf)
            {
                _noticePopup.Close();
            }
            _isModalShowing = false;

            RefreshContext();
            SyncDynamicSubscriptions();

            if (CurrentContext == SessionContext.Outgame)
            {
                _lastOutgameActivityUtc = DateTime.UtcNow;

                if (_pendingOutgameExpiryReason != SessionExpiryReason.None)
                {
                    var pendingReason = _pendingOutgameExpiryReason;
                    _pendingOutgameExpiryReason = SessionExpiryReason.None;
                    ExpireToTitle(pendingReason);
                    return;
                }

                if (HasCrossedDailyReset())
                {
                    ExpireToTitle(SessionExpiryReason.DailyReset);
                    return;
                }

                _ = EnsureOutgameHubConnectedAsync();
            }
            else if (CurrentContext == SessionContext.Inactive)
            {
                _pendingOutgameExpiryReason = SessionExpiryReason.None;
            }
        }

        private void Update()
        {
            RefreshContext();
            SyncDynamicSubscriptions();

            if (_isModalShowing || _isTransitioning) return;

            if (CurrentContext == SessionContext.Outgame)
            {
                if (HasOutgameInputActivityThisFrame())
                {
                    _lastOutgameActivityUtc = DateTime.UtcNow;
                }
            }

            _pollAccumulator += Time.unscaledDeltaTime;
            if (_pollAccumulator < 1f) return;
            _pollAccumulator = 0f;

            if (CurrentContext == SessionContext.Outgame)
            {
                if (HasCrossedDailyReset())
                {
                    ExpireToTitle(SessionExpiryReason.DailyReset);
                    return;
                }

                double idleSeconds = (DateTime.UtcNow - _lastOutgameActivityUtc).TotalSeconds;
                if (idleSeconds >= OutgameExpireSeconds)
                {
                    ExpireToTitle(SessionExpiryReason.IdleTimeout);
                }
            }
            else if (CurrentContext == SessionContext.Singleplayer)
            {
                if (HasCrossedDailyReset())
                {
                    SetPendingOutgameExpiry(SessionExpiryReason.DailyReset);
                }
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) EnterBackground();
            else ResumeFromBackground();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) EnterBackground();
            else ResumeFromBackground();
        }

        private void EnterBackground()
        {
            if (_isBackgrounded) return;
            _isBackgrounded = true;
            _backgroundedAtUtc = DateTime.UtcNow;
        }

        private void ResumeFromBackground()
        {
            if (!_isBackgrounded) return;
            _isBackgrounded = false;

            RefreshContext();
            if (_isModalShowing || _isTransitioning) return;

            double elapsedSeconds = Math.Max(0d, (DateTime.UtcNow - _backgroundedAtUtc).TotalSeconds);

            switch (CurrentContext)
            {
                case SessionContext.Outgame:
                    HandleOutgameResume(elapsedSeconds);
                    break;
                case SessionContext.Singleplayer:
                    HandleSingleplayerResume(elapsedSeconds);
                    break;
                case SessionContext.Multiplayer:
                    HandleMultiplayerResume(elapsedSeconds);
                    break;
            }
        }

        private void HandleOutgameResume(double elapsedSeconds)
        {
            if (HasCrossedDailyReset())
            {
                ExpireToTitle(SessionExpiryReason.DailyReset);
                return;
            }

            double totalIdleSeconds = Math.Max(elapsedSeconds, (DateTime.UtcNow - _lastOutgameActivityUtc).TotalSeconds);
            if (elapsedSeconds >= OutgameExpireSeconds || totalIdleSeconds >= OutgameExpireSeconds)
            {
                ExpireToTitle(SessionExpiryReason.IdleTimeout);
                return;
            }

            if (elapsedSeconds >= OutgameSoftResumeSeconds)
            {
                _ = SoftResumeOutgameAsync();
            }
        }

        private void HandleSingleplayerResume(double elapsedSeconds)
        {
            // 싱글플레이에서는 시간을 멈추지 않으며, 전투 중 강제로 타이틀로 이동시키지 않습니다.
            if (HasCrossedDailyReset())
            {
                SetPendingOutgameExpiry(SessionExpiryReason.DailyReset);
            }
            else if (elapsedSeconds >= OutgameExpireSeconds)
            {
                SetPendingOutgameExpiry(SessionExpiryReason.IdleTimeout);
            }
        }

        private void HandleMultiplayerResume(double elapsedSeconds)
        {
            if (HasCrossedDailyReset())
            {
                ExpireToTitle(SessionExpiryReason.DailyReset);
                return;
            }

            if (elapsedSeconds >= MultiplayerExpireToTitleSeconds)
            {
                ExpireToTitle(SessionExpiryReason.IdleTimeout);
            }
        }

        private async Task SoftResumeOutgameAsync()
        {
            if (_isSoftResuming || _isModalShowing || _isTransitioning) return;
            if (CurrentContext != SessionContext.Outgame) return;

            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken)) return;

            _isSoftResuming = true;
            try
            {
                var partyManager = NetworkPartyManager.EnsureInstance();
                bool connected = await partyManager.ReconnectAsync();
                if (this == null || CurrentContext != SessionContext.Outgame || _isModalShowing || _isTransitioning)
                    return;

                if (!connected)
                {
                    ExpireToTitle(SessionExpiryReason.ConnectionLost);
                    return;
                }

                if (OutGameUIManager.Instance != null)
                {
                    OutGameUIManager.Instance.RefreshOutGameDataAndUI(showLoading: false, showErrorToast: false);
                }

                if (FriendManager.HasInstance)
                {
                    FriendManager.Instance.BindPartyHub();
                    FriendManager.Instance.RefreshOverview(showLoading: false, showErrorToast: false);
                }

                _lastOutgameActivityUtc = DateTime.UtcNow;
            }
            finally
            {
                _isSoftResuming = false;
            }
        }

        private async Task EnsureOutgameHubConnectedAsync()
        {
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken)) return;

            var partyManager = NetworkPartyManager.EnsureInstance();
            if (partyManager.IsConnected) return;

            await partyManager.ReconnectAsync();
        }

        private void HandleUnauthorizedResponse(NetworkError error)
        {
            if (CurrentContext == SessionContext.Inactive || _isModalShowing || _isTransitioning) return;

            if (CurrentContext == SessionContext.Singleplayer)
            {
                SetPendingOutgameExpiry(SessionExpiryReason.Unauthorized);
                return;
            }

            ExpireToTitle(SessionExpiryReason.Unauthorized);
        }

        private async void HandlePartyHubClosed(Exception exception)
        {
            if (this == null || CurrentContext != SessionContext.Outgame || _isModalShowing || _isTransitioning)
                return;

            var partyManager = NetworkPartyManager.Instance;
            if (partyManager != null && await partyManager.ReconnectAsync())
            {
                if (FriendManager.HasInstance)
                {
                    FriendManager.Instance.RefreshOverview(showLoading: false, showErrorToast: false);
                }
                return;
            }

            if (this != null && CurrentContext == SessionContext.Outgame)
            {
                ExpireToTitle(SessionExpiryReason.ConnectionLost);
            }
        }

        private void HandlePartyLostByDisconnect()
        {
            if (CurrentContext != SessionContext.Outgame) return;
            string msg = ResolveText("UI_SESSION_PARTY_DISCONNECTED", "네트워크 연결이 끊어져 파티에서 나갔습니다.");
            NetworkRequestManager.Instance.ShowToast(msg);
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || clientId != nm.LocalClientId) return;

            RefreshContext();
            if (CurrentContext != SessionContext.Multiplayer) return;
            if (_intentionalMatchExit || _isModalShowing || _isTransitioning) return;

            if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentState != GameResultState.None)
                return;

            string reason = nm.DisconnectReason ?? string.Empty;
            string title = ResolveText("UI_MP_DISCONNECTED_TITLE", "연결 끊김");
            string desc;

            if (string.Equals(reason, "afk_kick", StringComparison.OrdinalIgnoreCase))
            {
                desc = ResolveText("UI_MP_AFK_KICKED_DESC", "장시간 조작이 없어 로비로 이동합니다.");
            }
            else if (string.Equals(reason, "match_timeout", StringComparison.OrdinalIgnoreCase))
            {
                desc = ResolveText("UI_MP_MATCH_TIMEOUT_DESC", "최대 플레이 시간을 초과하여 게임이 종료되었습니다.");
            }
            else
            {
                desc = ResolveText("UI_MP_DISCONNECTED_DESC", "게임 서버와의 연결이 끊어져 이전 화면으로 이동합니다.");
            }

            ShowBlockingNoticePopup(title, desc, () =>
            {
                _isTransitioning = true;
                NetworkPartyManager.Instance?.ClearCurrentMatchId();
                SceneTransitionManager.LoadSceneWithIntent(LoadingIntent.ReturnToLobby);
            });
        }

        private void ExpireToTitle(SessionExpiryReason reason)
        {
            if (_isModalShowing || _isTransitioning || CurrentContext == SessionContext.Inactive)
                return;

            string title = ResolveText("UI_SESSION_EXPIRED_TITLE", "세션 만료");
            string desc;
            switch (reason)
            {
                case SessionExpiryReason.DailyReset:
                    desc = ResolveText("UI_SESSION_DAILY_RESET_DESC", "날짜가 변경되어 최신 데이터를 불러오기 위해 타이틀 화면으로 이동합니다.");
                    break;
                case SessionExpiryReason.Unauthorized:
                    desc = ResolveText("UI_SESSION_EXPIRED_AUTH_DESC", "로그인 세션이 만료되었습니다. 타이틀 화면으로 이동합니다.");
                    break;
                case SessionExpiryReason.ConnectionLost:
                    desc = ResolveText("UI_SESSION_CONNECTION_LOST_DESC", "서버와의 연결이 끊어졌습니다. 타이틀 화면으로 이동합니다.");
                    break;
                default:
                    desc = ResolveText("UI_SESSION_EXPIRED_IDLE_DESC", "장시간 활동이 없어 세션이 만료되었습니다. 타이틀 화면으로 이동합니다.");
                    break;
            }

            ShowBlockingNoticePopup(title, desc, () =>
            {
                _isTransitioning = true;
                _pendingOutgameExpiryReason = SessionExpiryReason.None;
                NetworkPartyManager.Instance?.ClearCurrentMatchId();
                SceneTransitionManager.LoadSceneWithIntent(LoadingIntent.ReturnToLogin);
            });
        }

        private void SetPendingOutgameExpiry(SessionExpiryReason reason)
        {
            if (reason == SessionExpiryReason.None) return;
            if (_pendingOutgameExpiryReason == SessionExpiryReason.None || reason == SessionExpiryReason.DailyReset)
            {
                _pendingOutgameExpiryReason = reason;
            }
        }

        private void ShowBlockingNoticePopup(string title, string message, Action onConfirm)
        {
            if (_isModalShowing) return;
            _isModalShowing = true;

            EnsureOverlayCanvas();
            if (_noticePopup == null)
            {
                var prefab = Resources.Load<GameObject>("UIPrefabs/Popups/DefaultConfirmPopup");
                if (prefab != null && _overlayCanvas != null)
                {
                    var go = Instantiate(prefab, _overlayCanvas.transform, false);
                    if (go.transform is RectTransform rect)
                    {
                        rect.anchoredPosition = Vector2.zero;
                        rect.localScale = Vector3.one;
                    }
                    _noticePopup = go.GetComponent<DefaultConfirmPopup>();
                    if (_noticePopup != null)
                    {
                        _noticePopup.SetStandaloneMode(true);
                    }
                }
            }

            if (_noticePopup == null)
            {
                Debug.LogWarning($"[SessionLifecycle] DefaultConfirmPopup 프리팹을 찾지 못해 즉시 전환합니다: {title}");
                _isModalShowing = false;
                onConfirm?.Invoke();
                return;
            }

            _noticePopup.transform.SetAsLastSibling();
            _noticePopup.Open(
                message,
                () =>
                {
                    _isModalShowing = false;
                    onConfirm?.Invoke();
                },
                description: title,
                showCancelButton: false);
        }

        private void EnsureOverlayCanvas()
        {
            if (_overlayCanvas != null) return;

            var go = new GameObject("SessionLifecycleOverlay",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);

            _overlayCanvas = go.GetComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = 32761;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        private void RefreshContext()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (string.Equals(sceneName, "OutgameScene", StringComparison.OrdinalIgnoreCase))
            {
                CurrentContext = SessionContext.Outgame;
            }
            else if (string.Equals(sceneName, "IngameScene", StringComparison.OrdinalIgnoreCase))
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.IsClient && !nm.IsServer)
                {
                    CurrentContext = SessionContext.Multiplayer;
                }
                else
                {
                    CurrentContext = SessionContext.Singleplayer;
                }
            }
            else
            {
                CurrentContext = SessionContext.Inactive;
            }
        }

        private void SyncDynamicSubscriptions()
        {
            var nm = NetworkManager.Singleton;
            if (!ReferenceEquals(_subscribedNetworkManager, nm))
            {
                UnsubscribeNetworkManager();
                if (nm != null)
                {
                    _subscribedNetworkManager = nm;
                    _subscribedNetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
                }
            }

            var partyManager = NetworkPartyManager.Instance;
            if (!ReferenceEquals(_subscribedPartyManager, partyManager))
            {
                UnsubscribePartyManager();
                if (partyManager != null)
                {
                    _subscribedPartyManager = partyManager;
                    _subscribedPartyManager.OnHubClosed += HandlePartyHubClosed;
                    _subscribedPartyManager.OnPartyLostByDisconnect += HandlePartyLostByDisconnect;
                }
            }
        }

        private void UnsubscribeNetworkManager()
        {
            if (_subscribedNetworkManager != null)
            {
                _subscribedNetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                _subscribedNetworkManager = null;
            }
        }

        private void UnsubscribePartyManager()
        {
            if (_subscribedPartyManager != null)
            {
                _subscribedPartyManager.OnHubClosed -= HandlePartyHubClosed;
                _subscribedPartyManager.OnPartyLostByDisconnect -= HandlePartyLostByDisconnect;
                _subscribedPartyManager = null;
            }
        }

        private static bool HasCrossedDailyReset()
        {
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken) || !auth.NextDailyResetUtc.HasValue)
                return false;

            return auth.EstimatedServerUtcNow >= auth.NextDailyResetUtc.Value;
        }

        private static bool HasOutgameInputActivityThisFrame()
        {
            if (Pointer.current != null &&
                (Pointer.current.press.wasPressedThisFrame ||
                 Pointer.current.delta.ReadValue().sqrMagnitude > 4f))
            {
                return true;
            }

            if (Mouse.current != null && Mouse.current.scroll.ReadValue().sqrMagnitude > 0.01f)
            {
                return true;
            }

            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
            {
                return true;
            }

            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                return true;
            }

            return false;
        }

        private static string ResolveText(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }
    }
}
