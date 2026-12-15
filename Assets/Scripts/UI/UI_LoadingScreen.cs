using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Scavenger.Audio;
using Scavenger.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace Scavenger.UI
{
    public class UI_LoadingScreen : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private Image loadingImage;
        [SerializeField, Min(1f)] private float initializationTimeout = 120f;

        [Header("Concept C Visual UI")]
        [SerializeField] private LoadingLoreCatalog loreCatalog;
        [SerializeField] private TextMeshProUGUI loreTitleText;
        [SerializeField] private TextMeshProUGUI loreDescText;
        [SerializeField] private TextMeshProUGUI percentText;
        [SerializeField] private TextMeshProUGUI noticeText;
        [SerializeField] private RectTransform progressFillRect;
        [SerializeField] private Image progressFillImage;
        [SerializeField] private GameObject progressFillTip;
        [SerializeField] private Image accentBarImage;
        [SerializeField] private RectTransform spinnerRect;
        [SerializeField] private Image spinnerImage;

        private static readonly Color NormalAccentColor = new Color(0.498f, 0.620f, 0.529f, 1f);   // #7F9E87
        private static readonly Color NormalSpinnerColor = new Color(0.663f, 0.878f, 0.420f, 1f);  // #A9E06B
        private static readonly Color NormalNoticeColor = new Color(0.922f, 0.827f, 0.600f, 1f);   // #EBD399
        private static readonly Color ErrorColor = new Color(0.878f, 0.424f, 0.424f, 1f);          // #E06C6C
        private static readonly Color ErrorTextColor = new Color(0.961f, 0.710f, 0.710f, 1f);      // #F5B5B5
        private static readonly Color NormalPercentColor = new Color(0.980f, 0.965f, 0.933f, 1f);  // #FAF6EE

        private static readonly string[] LoadingImagePaths =
        {
            "Illustration/lobby_image_char001",
            "Illustration/lobby_image_char002",
            "Illustration/lobby_image_char003",
            "Illustration/lobby_image_char004"
        };
        private static int _lastLoreIndex = -1;

        private bool loadingFinished;
        private bool returning;
        private PlayerController loadingPlayer;
        private CancellationTokenSource _flowCts;
        private float targetProgress;
        private float displayedProgress;
        private bool hasError;
        private DefaultConfirmPopup _failConfirmPopup;
        private TaskCompletionSource<bool> _pendingFailConfirmation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _lastLoreIndex = -1;
        }

        private void Awake()
        {
            ApplyRandomLoreAndImage();

            targetProgress = 0.05f;
            displayedProgress = 0f;
            hasError = false;
            SetNotice(string.Empty);
            ApplyVisuals();

            // 로딩 씬을 직접 실행한 경우에도 월드 리스너를 차단합니다.
            SoundManager.BeginSceneTransition();
            if (transform.root != null)
            {
                DontDestroyOnLoad(transform.root.gameObject);
            }
        }

        private void Start()
        {
            CancelAndDisposeCts(ref _flowCts);
            _flowCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunLoadingFlowAsync(_flowCts.Token);
        }

        private void Update()
        {
            if (targetProgress < displayedProgress)
                displayedProgress = targetProgress;
            else
                displayedProgress = Mathf.MoveTowards(displayedProgress, targetProgress, Time.unscaledDeltaTime * 1.4f);

            if (spinnerRect != null)
                spinnerRect.Rotate(0f, 0f, -110f * Time.unscaledDeltaTime);

            ApplyProgressBarVisuals();
        }

        private static string Loc(string key, string fallback, params object[] args)
        {
            if (LocalizationManager.HasKey(key))
                return LocalizationManager.Get(key, args);
            return args != null && args.Length > 0 ? string.Format(fallback, args) : fallback;
        }

        private void ApplyRandomLoreAndImage()
        {
            if (loreCatalog == null)
                loreCatalog = Resources.Load<LoadingLoreCatalog>(LoadingLoreCatalog.DefaultResourcePath);

            LoadingLoreCatalog.Entry entry = loreCatalog != null ? loreCatalog.PickEntry(ref _lastLoreIndex) : null;

            if (loreTitleText != null)
            {
                LocalizedText.ApplyFont(loreTitleText);
                loreTitleText.text = entry != null
                    ? entry.GetDisplayTitle()
                    : Loc("UI_LOADING_DEFAULT_LORE_TITLE", "벙커학원");
            }
            if (loreDescText != null)
            {
                LocalizedText.ApplyFont(loreDescText);
                loreDescText.text = entry != null
                    ? entry.GetDisplayDescription()
                    : Loc("UI_LOADING_DEFAULT_LORE_DESC", "재난 상황에도 학업에 매진할 수 있는 환경을 제공하는 시설. 수험생들에게 없어서는 안 될 중요한 장소다.");
            }

            if (loadingImage == null) return;

            string path = entry != null && !string.IsNullOrWhiteSpace(entry.illustrationResourcePath)
                ? entry.illustrationResourcePath
                : LoadingImagePaths[UnityEngine.Random.Range(0, LoadingImagePaths.Length)];

            var sprite = SpriteManager.Instance.LoadSprite(path);
            if (sprite == null)
            {
                Debug.LogWarning($"[LoadingScreen] Loading image not found: {path}");
                return;
            }

            loadingImage.sprite = sprite;
            var aspectRatioFitter = loadingImage.GetComponent<AspectRatioFitter>();
            if (aspectRatioFitter != null && sprite.rect.height > 0f)
                aspectRatioFitter.aspectRatio = sprite.rect.width / sprite.rect.height;
        }

        private void SetProgress(float value)
        {
            targetProgress = Mathf.Clamp01(value);
        }

        private void SetNotice(string message)
        {
            if (noticeText != null)
            {
                LocalizedText.ApplyFont(noticeText);
                noticeText.text = message ?? string.Empty;
            }
            if (statusText != null && statusText != noticeText)
            {
                LocalizedText.ApplyFont(statusText);
                statusText.text = message ?? string.Empty;
            }
        }

        private void ApplyVisuals()
        {
            if (accentBarImage != null)
                accentBarImage.color = hasError ? ErrorColor : NormalAccentColor;
            if (spinnerImage != null)
                spinnerImage.color = hasError ? ErrorTextColor : NormalSpinnerColor;
            if (noticeText != null)
                noticeText.color = hasError ? ErrorTextColor : NormalNoticeColor;
            if (percentText != null)
                percentText.color = hasError ? ErrorTextColor : NormalPercentColor;
            if (progressFillImage != null)
                progressFillImage.color = hasError ? ErrorColor : Color.white;

            ApplyProgressBarVisuals();
        }

        private void ApplyProgressBarVisuals()
        {
            float clamped = Mathf.Clamp01(displayedProgress);
            if (progressFillRect != null)
                progressFillRect.anchorMax = new Vector2(clamped, 1f);
            if (percentText != null)
                percentText.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
            if (progressFillTip != null)
                progressFillTip.SetActive(!hasError && clamped > 0.02f);
        }

        private void OnDisable()
        {
            _pendingFailConfirmation?.TrySetCanceled();
        }

        private void OnDestroy()
        {
            _pendingFailConfirmation?.TrySetCanceled();
            _pendingFailConfirmation = null;
            if (_failConfirmPopup != null) Destroy(_failConfirmPopup.gameObject);
            CancelAndDisposeCts(ref _flowCts);
            ReleasePlayerInput();
        }

        private void FinishLoading()
        {
            if (loadingFinished || returning) return;
            loadingFinished = true;
            SetProgress(1f);
            ReleasePlayerInput();
            SoundManager.CompleteSceneTransition();
            Destroy(transform.root.gameObject);
        }

        private void ReleasePlayerInput()
        {
            if (loadingPlayer != null) loadingPlayer.SetCinematicInputLocked(this, false);
            loadingPlayer = null;
        }

        private async void RunLoadingFlowAsync(CancellationToken ct)
        {
            try
            {
                await ExecuteLoadingFlowAsync(ct);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (this != null && !returning && !loadingFinished)
                {
                    try
                    {
                        await FailLoadingAsync($"Unexpected loading error: {ex.Message}", ct);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception failEx)
                    {
                        Debug.LogException(failEx);
                    }
                }
            }
        }

        private async Awaitable ExecuteLoadingFlowAsync(CancellationToken ct)
        {
            // 이전 씬의 비활성 패널까지 파괴된 뒤 조회 캐시의 참조를 놓습니다.
            // 현재 로딩 이미지나 공용 UI가 참조하는 에셋은 Unity가 계속 유지합니다.
            SetProgress(0.06f);
            SpriteManager.Instance.ClearSceneCache();
            GC.Collect();
            await WaitForOperationAsync(Resources.UnloadUnusedAssets(), ct);
            SetProgress(0.14f);

            var intent = SceneTransitionManager.CurrentIntent;
            if (intent == LoadingIntent.EnterInGame || intent == LoadingIntent.StartSingleplayerHost)
            {
                SetProgress(0.16f);
                float deadline = Time.realtimeSinceStartup + initializationTimeout;
                while (DataManager.Instance == null || !DataManager.Instance.IsDataLoaded)
                {
                    if (Time.realtimeSinceStartup >= deadline)
                    {
                        SceneTransitionManager.ConsumeIntent();
                        await FailLoadingAsync("Game data initialization timed out.", ct);
                        return;
                    }
                    await Awaitable.NextFrameAsync(ct);
                }
            }

            SceneTransitionManager.ConsumeIntent();
            Debug.Log($"[LoadingScreen] 인텐트 실행: {intent}");

            switch (intent)
            {
                case LoadingIntent.EnterInGame:
                    await ConnectToDedicatedServerAsync(ct);
                    break;
                case LoadingIntent.ReturnToLobby:
                    SceneTransitionManager.MarkReturnToStageInfoIfAvailable();
                    await CleanupAndLoadSceneAsync("OutgameScene", ct);
                    break;
                case LoadingIntent.StartSingleplayerHost:
                    await StartSingleplayerHostAsync(ct);
                    break;
                case LoadingIntent.ReturnToIngameTest:
                    await CleanupAndLoadSceneAsync("IngameTestScene", ct);
                    break;
                case LoadingIntent.ReturnToLogin:
                    SceneTransitionManager.ClearReturnToStageInfo(clearLastPlayedStage: true);
                    Scavenger.Network.NetworkAuthManager.Instance?.ClearSessionForRelogin();
                    await CleanupAndLoadSceneAsync("LoginScene", ct);
                    break;
                default:
                    Debug.LogWarning("정의되지 않거나 None인 인텐트입니다. 기본적으로 로비로 돌려보냅니다.");
                    await CleanupAndLoadSceneAsync("OutgameScene", ct);
                    break;
            }
        }

        private async Awaitable ConnectToDedicatedServerAsync(CancellationToken ct)
        {
            if (NetworkManager.Singleton == null)
            {
                await FailLoadingAsync("NetworkManager is missing.", ct);
                return;
            }

            string ip = PlayerPrefs.GetString("TargetServerIP", "127.0.0.1");
            int port = PlayerPrefs.GetInt("TargetServerPort", 7777);

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.SetConnectionData(ip, (ushort)port);
            }

            int attempts = 0;
            const int maxAttempts = 4; // 시도당 10초, 최대 약 40초

            while (attempts < maxAttempts)
            {
                ct.ThrowIfCancellationRequested();
                attempts++;
                SetProgress(Mathf.Lerp(0.18f, 0.36f, attempts / (float)maxAttempts));
                SetNotice(Loc("UI_LOADING_WAIT_SERVER_FORMAT", "서버 연결 대기 중... ({0}/{1})", attempts, maxAttempts));
                Debug.Log($"[NGO] 서버 접속 시도 ({attempts}/{maxAttempts}). 대상: {ip}:{port}");

                // 혹시 이전 시도로 켜져있다면 끄기
                if (NetworkManager.Singleton.IsClient)
                {
                    NetworkManager.Singleton.Shutdown();
                    await WaitForSecondsRealtimeAsync(0.5f, ct);
                }

                string matchToken = PlayerPrefs.GetString("MatchToken", "{\"selectedCharIds\":[1,2,3,4]}");

                // 멀티플레이어 배열 형태의 matchToken인 경우 내 정보만 추출
                if (matchToken.Trim().StartsWith("["))
                {
                    string normalizedToken = matchToken
                        .Replace("\"SelectedCharIds\"", "\"selectedCharIds\"")
                        .Replace("\"SelectedCharLevels\"", "\"selectedCharLevels\"")
                        .Replace("\"Username\"", "\"username\"");
                    string wrapped = $"{{\"items\":{normalizedToken}}}";
                    var wrapper = JsonUtility.FromJson<Scavenger.Network.UserInfoListWrapper>(wrapped);
                    if (wrapper != null && wrapper.items != null)
                    {
                        var myUsername = Scavenger.Network.NetworkAuthManager.Instance?.Username;
                        var myInfo = wrapper.items.Find(x => x.username == myUsername);
                        if (myInfo == null && wrapper.items.Count > 0) myInfo = wrapper.items[0]; // fallback
                        if (myInfo != null) matchToken = JsonUtility.ToJson(myInfo);
                    }
                }

                Debug.Log($"[DEBUG-TRACE] [UI_LoadingScreen Client] 서버로 전송할 내 MatchToken: {matchToken}");

                NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
                NetworkManager.Singleton.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(matchToken);
                Debug.Log($"[NGO] ConnectionData 세팅 완료: {matchToken}");

                NetworkManager.Singleton.StartClient();

                // 클라이언트 연결 대기 (NGO의 후발 접속자는 최초 씬 동기화 시 OnLoadEventCompleted를 호출하지 않으므로 직접 로드)
                if (NetworkManager.Singleton.SceneManager != null)
                {
                    NetworkManager.Singleton.SceneManager.VerifySceneBeforeLoading = (sceneIndex, sceneName, loadSceneMode) =>
                    {
                        string expectedMap = PlayerPrefs.GetString("SelectedMap", "Stage001");
                        if (sceneName.Contains(expectedMap)) return false;
                        return true;
                    };
                }
                else
                {
                    Debug.Log("[NGO] NetworkManager.Singleton.SceneManager is null!");
                }

                // 접속 결과 대기
                float waitTime = 10f; // 인터넷 환경에서는 씬 동기화에 수 초가 걸릴 수 있으므로 10초 대기
                while (waitTime > 0f)
                {
                    if (NetworkManager.Singleton.IsConnectedClient)
                    {
                        SetNotice(string.Empty);
                        SetProgress(0.38f);
                        string mapToLoad = PlayerPrefs.GetString("SelectedMap", "Stage001");
                        Debug.Log($"[NGO] 서버 접속 및 IngameScene 동기화 완료! Addressables로 {mapToLoad} 로드 시작...");

                        // 접속이 완료되었다는 것은 IngameScene 로드가 끝났음을 의미하므로 바로 맵을 로드합니다.
                        await LoadMapAndFinishAsync(mapToLoad, false, ct);
                        return;
                    }
                    waitTime -= Time.unscaledDeltaTime;
                    await Awaitable.NextFrameAsync(ct);
                }

                Debug.LogWarning("[NGO] 접속 실패. 서버가 아직 안 켜진 것 같으니 재시도합니다...");
            }

            await FailLoadingAsync("Connection timed out.", ct);
        }

        private async Awaitable StartSingleplayerHostAsync(CancellationToken ct)
        {
            SetProgress(0.22f);

            if (NetworkManager.Singleton == null)
            {
                await FailLoadingAsync("NetworkManager is missing.", ct);
                return;
            }

            // 싱글플레이어는 외부 접속을 허용할 필요가 없으므로 로컬 루프백(127.0.0.1)으로 포트를 바인딩합니다.
            // 안드로이드 등에서 불명확한 IP로 Bind()가 실패하는 현상(Address unreachable)을 방지합니다.
            // 포트 0으로 OS가 빈 포트를 배정하게 하여 다른 세션과의 포트 충돌을 피합니다.
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
            }

            // 싱글플레이어는 자신이 호스트(서버+클라이언트)가 됩니다.
            string matchToken = PlayerPrefs.GetString("MatchToken", "{\"selectedCharIds\":[1,2,3,4]}");
            Debug.Log($"[DEBUG-TRACE] [UI_LoadingScreen Host] PlayerPrefs에서 읽어온 MatchToken: {matchToken}");

            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            NetworkManager.Singleton.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(matchToken);

            // Host는 ConnectionApproval 로직을 타지 않으므로 직접 서버용 딕셔너리에 꽂아줍니다.
            try
            {
                Scavenger.Network.UserInfo myInfo = null;

                // 백엔드 파스칼케이스(PascalCase) 이슈 우회
                matchToken = matchToken
                    .Replace("\"SelectedCharIds\"", "\"selectedCharIds\"")
                    .Replace("\"SelectedCharLevels\"", "\"selectedCharLevels\"")
                    .Replace("\"Username\"", "\"username\"");

                if (matchToken.Trim().StartsWith("["))
                {
                    string wrapped = $"{{\"items\":{matchToken}}}";
                    var wrapper = JsonUtility.FromJson<Scavenger.Network.UserInfoListWrapper>(wrapped);
                    if (wrapper != null && wrapper.items != null)
                    {
                        var myUsername = Scavenger.Network.NetworkAuthManager.Instance?.Username;
                        myInfo = wrapper.items.Find(x => x.username == myUsername);
                        if (myInfo == null && wrapper.items.Count > 0) myInfo = wrapper.items[0];
                    }
                }
                else
                {
                    myInfo = JsonUtility.FromJson<Scavenger.Network.UserInfo>(matchToken);
                }

                if (myInfo != null && myInfo.selectedCharIds != null && myInfo.selectedCharIds.Count >= 4)
                {
                    int GetLevel(int idx) =>
                        myInfo.selectedCharLevels != null && idx < myInfo.selectedCharLevels.Count && myInfo.selectedCharLevels[idx] > 0
                            ? myInfo.selectedCharLevels[idx]
                            : 1;

                    var deck = new PlayerController.CharacterDeckData
                    {
                        char1 = myInfo.selectedCharIds[0],
                        char2 = myInfo.selectedCharIds[1],
                        char3 = myInfo.selectedCharIds[2],
                        char4 = myInfo.selectedCharIds[3],
                        lvl1 = GetLevel(0),
                        lvl2 = GetLevel(1),
                        lvl3 = GetLevel(2),
                        lvl4 = GetLevel(3)
                    };
                    PlayerController.PendingClientDecks[NetworkManager.ServerClientId] = deck;
                    Debug.Log($"[NGO] Host 덱 데이터를 서버용 딕셔너리에 직접 등록했습니다: {deck.char1}(Lv.{deck.lvl1}),{deck.char2}(Lv.{deck.lvl2}),{deck.char3}(Lv.{deck.lvl3}),{deck.char4}(Lv.{deck.lvl4})");
                }
                else
                {
                    Debug.LogWarning($"[NGO] 파싱된 Host MatchToken에 캐릭터 데이터가 부족합니다: {matchToken}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NGO] Host MatchToken 파싱 중 에러: {ex.Message} \nToken: {matchToken}");
            }

            Debug.Log($"[NGO] Host ConnectionData 세팅 완료: {matchToken}");

            Scavenger.Network.MatchStartCoordinator.ConfigureServerBarrier(1, true);

            if (!NetworkManager.Singleton.StartHost())
            {
                Scavenger.Network.MatchStartCoordinator.Reset();
                await FailLoadingAsync("Failed to start Host.", ct);
                return;
            }

            Debug.Log("[NGO] 호스트 모드(싱글플레이어) 구동 성공. InGameScene으로 동기화합니다.");

            string mapToLoad = PlayerPrefs.GetString("SelectedMap", "Stage001");
            var hostSceneManager = NetworkManager.Singleton.SceneManager;
            if (hostSceneManager == null)
            {
                await FailLoadingAsync("Network scene management is unavailable.", ct);
                return;
            }

            hostSceneManager.VerifySceneBeforeLoading = (sceneIndex, sceneName, loadSceneMode) =>
                sceneName == null || !sceneName.Contains(mapToLoad);

            bool hostSceneLoaded = false;
            void OnHostSceneLoaded(string sceneName, LoadSceneMode mode,
                List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
            {
                if (string.Equals(sceneName, "IngameScene", StringComparison.OrdinalIgnoreCase))
                    hostSceneLoaded = true;
            }

            hostSceneManager.OnLoadEventCompleted += OnHostSceneLoaded;
            try
            {
                var loadStatus = hostSceneManager.LoadScene("IngameScene", LoadSceneMode.Single);
                if (loadStatus != SceneEventProgressStatus.Started)
                {
                    await FailLoadingAsync($"Failed to load IngameScene: {loadStatus}", ct);
                    return;
                }

                float deadline = Time.realtimeSinceStartup + initializationTimeout;
                while (!hostSceneLoaded)
                {
                    if (!IsGameConnected() || Time.realtimeSinceStartup >= deadline)
                    {
                        await FailLoadingAsync("IngameScene initialization failed or timed out.", ct);
                        return;
                    }
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            finally
            {
                hostSceneManager.OnLoadEventCompleted -= OnHostSceneLoaded;
            }

            SetProgress(0.38f);
            await LoadMapAndFinishAsync(mapToLoad, true, ct);
        }

        private static bool IsGameConnected()
        {
            var network = NetworkManager.Singleton;
            return network != null && network.IsListening && network.IsConnectedClient
                && !network.ShutdownInProgress;
        }

        private async Awaitable LoadMapAndFinishAsync(string mapToLoad, bool spawnMapObjects, CancellationToken ct)
        {
            var handle = Addressables.LoadSceneAsync(mapToLoad, LoadSceneMode.Additive);
            try
            {
                await WaitForSceneHandleAsync(handle, ct, 0.38f, 0.75f);
            }
            catch (OperationCanceledException)
            {
                if (!handle.IsDone && handle.IsValid())
                {
                    Addressables.Release(handle);
                }
                throw;
            }

            if (handle.Status != AsyncOperationStatus.Succeeded)
            {
                string reason = handle.OperationException?.Message ?? "Unknown error";
                if (handle.IsValid()) Addressables.Release(handle);
                await FailLoadingAsync($"Failed to load {mapToLoad}: {reason}", ct);
                return;
            }

            if (!IsGameConnected())
            {
                await FailLoadingAsync("Disconnected while loading the map.", ct);
                return;
            }

            // sceneLoaded만으로는 Start 및 플레이어의 초기화 완료를 보장할 수 없습니다.
            if (spawnMapObjects)
            {
                try
                {
                    MapSpawner.SpawnMapObjects();
                    Scavenger.Network.MatchStartCoordinator.MarkServerMapReady();
                }
                catch (Exception ex)
                {
                    Scavenger.Network.MatchStartCoordinator.MarkServerMapReady();
                    await FailLoadingAsync($"Failed to initialize map objects: {ex.Message}", ct);
                    return;
                }
            }

            SetProgress(0.84f);
            float deadline = Time.realtimeSinceStartup + initializationTimeout;
            while (true)
            {
                if (!IsGameConnected())
                {
                    await FailLoadingAsync("Disconnected while preparing the player.", ct);
                    return;
                }

                var player = PlayerController.LocalInstance;
                if (loadingPlayer != player)
                {
                    ReleasePlayerInput();
                    loadingPlayer = player;
                    if (loadingPlayer != null) loadingPlayer.SetCinematicInputLocked(this, true);
                }

                if (player != null && player.IsLoadingReady) break;
                if (Time.realtimeSinceStartup >= deadline)
                {
                    await FailLoadingAsync("Player initialization timed out.", ct);
                    return;
                }
                await Awaitable.NextFrameAsync(ct);
            }

            if (loadingPlayer != null)
            {
                loadingPlayer.NotifyLocalLoadingComplete();

                float matchWaitDeadline = Time.realtimeSinceStartup
                    + Scavenger.Network.MatchStartCoordinator.ReadyTimeoutSeconds + 15f;
                while (loadingPlayer != null && loadingPlayer.IsSpawned && !loadingPlayer.IsMatchReadyForGameplay)
                {
                    if (!IsGameConnected())
                    {
                        await FailLoadingAsync("Disconnected while waiting for other players.", ct);
                        return;
                    }

                    if (Time.realtimeSinceStartup >= matchWaitDeadline)
                    {
                        Debug.LogWarning("[LoadingScreen] Match start wait safety timeout reached. Proceeding locally.");
                        break;
                    }

                    var sync = loadingPlayer.MatchStartStatus;
                    int ready = Mathf.Max(1, sync.ReadyCount);
                    int total = Mathf.Max(ready, sync.ExpectedCount);
                    SetProgress(Mathf.Lerp(0.88f, 0.98f, ready / (float)total));
                    SetNotice(Loc("UI_LOADING_WAIT_PARTY_FORMAT", "다른 대원 대기 중... ({0}/{1})", ready, total));

                    await Awaitable.NextFrameAsync(ct);
                }
                SetNotice(string.Empty);
            }

            FinishLoading();
        }

        private async Awaitable FailLoadingAsync(string message, CancellationToken ct)
        {
            if (returning || loadingFinished) return;
            returning = true;
            hasError = true;
            ApplyVisuals();
            SetNotice(Loc("UI_LOADING_CONNECT_FAIL_NOTICE", "연결에 실패했습니다 · 이전 화면으로 복귀합니다"));
            Debug.LogError($"[LoadingScreen] {message}");

            if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }

            Scavenger.Network.NetworkPartyManager.Instance?.ClearCurrentMatchId();

            bool showedPopup = await WaitForFailConfirmPopupAsync(ct);
            if (!showedPopup)
            {
                await WaitForSecondsRealtimeAsync(3f, ct);
            }

            SceneTransitionManager.MarkReturnToStageInfoIfAvailable();
            await CleanupAndLoadSceneAsync("OutgameScene", ct);
        }

        private async Task<bool> WaitForFailConfirmPopupAsync(CancellationToken ct)
        {
            var rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
            var prefab = Resources.Load<GameObject>("UIPrefabs/Popups/DefaultConfirmPopup");
            var template = prefab != null ? prefab.GetComponent<DefaultConfirmPopup>() : null;
            if (rootCanvas == null || template == null)
            {
                return false;
            }

            if (_failConfirmPopup == null)
            {
                _failConfirmPopup = Instantiate(template, rootCanvas.transform, false);
                if (_failConfirmPopup.transform is RectTransform rect)
                {
                    rect.anchoredPosition = Vector2.zero;
                    rect.localScale = Vector3.one;
                }
                _failConfirmPopup.SetStandaloneMode(true);
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingFailConfirmation = tcs;

            string title = LocalizationManager.HasKey("UI_LOADING_CONNECT_FAIL_TITLE")
                ? LocalizationManager.Get("UI_LOADING_CONNECT_FAIL_TITLE")
                : "연결 실패";
            string desc = LocalizationManager.HasKey("UI_LOADING_CONNECT_FAIL_DESC")
                ? LocalizationManager.Get("UI_LOADING_CONNECT_FAIL_DESC")
                : "게임 서버에 연결할 수 없습니다.\n이전 화면으로 복귀합니다.";

            _failConfirmPopup.transform.SetAsLastSibling();
            _failConfirmPopup.Open(
                desc,
                () => tcs.TrySetResult(true),
                description: title,
                showCancelButton: false);

            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                try
                {
                    await tcs.Task;
                }
                finally
                {
                    if (ReferenceEquals(_pendingFailConfirmation, tcs))
                    {
                        _pendingFailConfirmation = null;
                    }
                }
            }

            return true;
        }

        private async Awaitable CleanupAndLoadSceneAsync(string targetSceneName, CancellationToken ct)
        {
            returning = true;
            if (!hasError)
            {
                SetNotice(string.Empty);
                SetProgress(0.18f);
            }

            // 네트워크 셧다운
            if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }

            Scavenger.Network.MatchStartCoordinator.Reset();

            // 셧다운이 처리될 약간의 시간을 줌
            await WaitForSecondsRealtimeAsync(0.1f, ct);

            // DontDestroyOnLoad로 남아서 다음 게임에 영향을 주거나 중복을 유발하는 매니저들을 강제 파괴
            if (NetworkManager.Singleton != null)
            {
                Destroy(NetworkManager.Singleton.gameObject);
            }

            if (CharacterStateManager.Instance != null)
            {
                Destroy(CharacterStateManager.Instance.gameObject);
            }

            if (Scavenger.Manager.GameFlowManager.Instance != null)
            {
                Destroy(Scavenger.Manager.GameFlowManager.Instance.gameObject);
            }

            // Destroy가 처리된 뒤 씬 범위 캐시와 미사용 에셋을 정리합니다.
            await Awaitable.NextFrameAsync(ct);
            SpriteManager.Instance.ClearSceneCache();
            GC.Collect();
            await WaitForOperationAsync(Resources.UnloadUnusedAssets(), ct);
            if (!hasError) SetProgress(0.38f);

            await WaitForSecondsRealtimeAsync(0.4f, ct);

            // 목표 씬 로드
            await WaitForOperationAsync(SceneManager.LoadSceneAsync(targetSceneName), ct, 0.38f, 1.0f);
            ReleasePlayerInput();
            SoundManager.CompleteSceneTransition();

            // 로딩 화면 자기 자신도 파괴 (Test 씬 등에 이미 배치되어 있을 경우 중복 방지)
            Destroy(transform.root.gameObject);
        }

        private static async Awaitable WaitForSecondsRealtimeAsync(float seconds, CancellationToken ct)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                await Awaitable.NextFrameAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
        }

        private async Awaitable WaitForOperationAsync(AsyncOperation op, CancellationToken ct, float minProgress = -1f, float maxProgress = -1f)
        {
            while (op != null && !op.isDone)
            {
                if (minProgress >= 0f && maxProgress >= minProgress && !hasError)
                    SetProgress(Mathf.Lerp(minProgress, maxProgress, Mathf.Clamp01(op.progress / 0.9f)));
                await Awaitable.NextFrameAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
            if (minProgress >= 0f && maxProgress >= minProgress && !hasError)
                SetProgress(maxProgress);
        }

        private async Awaitable WaitForSceneHandleAsync(AsyncOperationHandle<SceneInstance> handle, CancellationToken ct, float minProgress = -1f, float maxProgress = -1f)
        {
            while (!handle.IsDone)
            {
                if (minProgress >= 0f && maxProgress >= minProgress && !hasError)
                    SetProgress(Mathf.Lerp(minProgress, maxProgress, Mathf.Clamp01(handle.PercentComplete)));
                await Awaitable.NextFrameAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
            if (minProgress >= 0f && maxProgress >= minProgress && !hasError)
                SetProgress(maxProgress);
        }

        private static void CancelAndDisposeCts(ref CancellationTokenSource cts)
        {
            var old = cts;
            cts = null;
            if (old == null) return;
            old.Cancel();
            old.Dispose();
        }
    }
}
