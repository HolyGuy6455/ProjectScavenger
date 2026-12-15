using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Scavenger.Audio;
using Scavenger.Network;
using Scavenger.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Scavenger.UI
{
    public class UI_LoginPanel : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private Button startButton;

        [Header("Visual Progress UI")]
        [SerializeField] private CanvasGroup loadingGroup;
        [SerializeField] private CanvasGroup touchPromptGroup;
        [SerializeField] private TextMeshProUGUI progressDetailText;
        [SerializeField] private RectTransform progressFillRect;
        [SerializeField] private Image progressFillImage;
        [SerializeField] private GameObject progressFillTip;
        [SerializeField] private TextMeshProUGUI touchPromptText;
        [SerializeField] private TextMeshProUGUI versionText;

        [Header("Content Patch")]
        [Tooltip("Optional additional catalog URL. Leave empty to use the built-in Addressables catalog.")]
        [SerializeField] private string additionalCatalogUrl;
        [Tooltip("Addressables labels or addresses to download before entering the lobby.")]
        [SerializeField] private string[] startupDownloadKeys = System.Array.Empty<string>();

        private static readonly Color NormalFillColor = new Color(0.922f, 0.827f, 0.600f, 1f);
        private static readonly Color NormalTextColor = new Color(0.980f, 0.965f, 0.933f, 1f);
        private static readonly Color ErrorFillColor = new Color(0.878f, 0.424f, 0.424f, 1f);
        private static readonly Color ErrorTextColor = new Color(0.961f, 0.710f, 0.710f, 1f);

        private bool loginSucceeded;
        private bool loginFinished;
        private bool soundInitializationFinished;
        private bool sceneTransitionStarted;
        private NetworkAuthManager authManager;
        private bool contentReady;
        private bool patchFailed;
        private bool startupManagerMissing;
        private DefaultConfirmPopup patchPopup;
        private TaskCompletionSource<bool> pendingConfirmation;
        private CancellationTokenSource _startupPollCts;
        private float displayedProgress;
        private float transitionDotTimer;
        private bool showingTouchPrompt;
        public StartupContentPatcher ContentPatch { get; private set; }

        private bool IsReadyToEnterLobby => contentReady && loginSucceeded && soundInitializationFinished
            && DataManager.Instance != null && DataManager.Instance.IsDataLoaded
            && UserDataManager.Instance != null && UserDataManager.Instance.IsInitialDataLoaded;

        private static string Loc(string key, string fallback, params object[] args)
        {
            if (LocalizationManager.HasKey(key))
                return LocalizationManager.Get(key, args);
            return args != null && args.Length > 0 ? string.Format(fallback, args) : fallback;
        }

        private void RefreshLanguage() => RefreshStartState();

        private async void Start()
        {
            LocalizationManager.OnLanguageChanged += RefreshLanguage;
            if (versionText != null)
                versionText.text = $"v{Application.version}";

            displayedProgress = 0f;
            transitionDotTimer = 0f;
            showingTouchPrompt = false;
            if (loadingGroup != null) loadingGroup.alpha = 1f;
            if (touchPromptGroup != null) touchPromptGroup.alpha = 0f;
            if (touchPromptText != null)
            {
                LocalizedText.ApplyFont(touchPromptText);
                touchPromptText.text = Loc("UI_LOGIN_TOUCH_TO_START", "화면을 터치해 시작");
            }
            ApplyProgressVisuals(0f, false, false);

            if (statusText != null)
            {
                LocalizedText.ApplyFont(statusText);
                statusText.text = Loc("UI_LOGIN_CHECKING_UPDATE", "업데이트 확인 중...");
            }
            if (startButton != null)
            {
                startButton.interactable = false;
                // 로그인 씬의 준비가 끝난 후 버튼 클릭으로 로비 씬에 진입합니다.
                startButton.onClick.AddListener(OnClickStart);
            }

            authManager = NetworkAuthManager.Instance;
            if (authManager == null || DataManager.Instance == null || UserDataManager.Instance == null)
            {
                startupManagerMissing = true;
                if (statusText != null)
                {
                    LocalizedText.ApplyFont(statusText);
                    statusText.text = Loc("UI_LOGIN_MISSING_MANAGER", "필수 매니저를 찾을 수 없습니다.");
                }
                ApplyProgressVisuals(displayedProgress, true, false);
                Debug.LogError("[LoginScene] AuthManager, DataManager and UserDataManager are required.");
                return;
            }

            authManager.OnLoginComplete += HandleLoginComplete;
            if (!string.IsNullOrEmpty(authManager.AuthToken))
                HandleLoginComplete(true);
            else if (!authManager.IsLoginInProgress)
                authManager.StartGuestLogin();

            CancelAndDisposeCts(ref _startupPollCts);
            _startupPollCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            RunWaitForStartupDataAsync(_startupPollCts.Token);

            await PrepareContentAsync();
        }

        private async Task PrepareContentAsync()
        {
            patchFailed = false;
            contentReady = false;
            ContentPatch ??= new StartupContentPatcher();
            RefreshStartState();

            // 같은 실행 중 로그인 씬에 재진입하면 이미 사용 중인 에셋의 카탈로그를 바꾸지 않습니다.
            if (!DataManager.Instance.IsDataLoaded)
            {
                while (true)
                {
                    bool success = await ContentPatch.RunAsync(additionalCatalogUrl, startupDownloadKeys,
                        ConfirmDownloadAsync);
                    if (this == null || !isActiveAndEnabled) return;
                    if (success) break;

                    patchFailed = true;
                    RefreshStartState();
                    if (ContentPatch.WasCancelled) return;

                    bool retry = await ShowPatchConfirmationAsync(
                        Loc("UI_LOGIN_UPDATE_FAIL_DESC", "데이터 업데이트에 실패했습니다.\n네트워크 연결을 확인한 뒤 다시 시도해 주세요."),
                        Loc("UI_LOGIN_UPDATE_FAIL_TITLE", "데이터 업데이트"),
                        Loc("UI_COMMON_RETRY", "재시도"));
                    if (this == null || !isActiveAndEnabled || !retry) return;
                    patchFailed = false;
                    RefreshStartState();
                }
            }
            contentReady = true;
            DataManager.Instance.BeginInitialDataLoad();

            // 사운드도 카탈로그 갱신과 다운로드가 끝난 뒤 로드합니다.
            try
            {
                if (SoundManager.IsAudioEnabled)
                    await SoundManager.InitializeAsync();
                // 초기화 실패는 SoundManager가 기록하며, 로그인 자체는 무음으로 계속 진행합니다.
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }

            if (this == null)
                return;

            soundInitializationFinished = true;
            RefreshStartState();
        }

        private void OnDestroy()
        {
            LocalizationManager.OnLanguageChanged -= RefreshLanguage;
            CancelAndDisposeCts(ref _startupPollCts);
            CompleteConfirmation(false);
            if (patchPopup != null) Destroy(patchPopup.gameObject);
            if (startButton != null)
                startButton.onClick.RemoveListener(OnClickStart);
            if (authManager != null)
            {
                authManager.OnLoginComplete -= HandleLoginComplete;
            }
        }

        private void OnDisable()
        {
            CancelAndDisposeCts(ref _startupPollCts);
            CompleteConfirmation(false);
        }

        private void Update()
        {
            UpdateProgressVisuals();

            if (pendingConfirmation == null) return;
            // 외부에서 팝업을 닫거나 씬을 나가도 응답 대기가 남지 않게 합니다.
            if (patchPopup == null || !patchPopup.isActiveAndEnabled)
                CompleteConfirmation(false);
            else if (UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
                patchPopup.Cancel();
        }

        private Task<bool> ConfirmDownloadAsync(long bytes)
        {
            string size = FormatBytes(bytes);
            return ShowPatchConfirmationAsync(
                LocalizationManager.Get("UI_PATCH_CONFIRM_MSG", size),
                LocalizationManager.Get("UI_PATCH_CONFIRM_DESC"),
                LocalizationManager.Get("UI_PATCH_BTN_DOWNLOAD"));
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024d * 1024 * 1024):0.##} GB";
            if (bytes >= 1024L * 1024) return $"{bytes / (1024d * 1024):0.##} MB";
            if (bytes >= 1024L) return $"{bytes / 1024d:0.##} KB";
            return $"{bytes} B";
        }

        private Task<bool> ShowPatchConfirmationAsync(string message, string description, string confirmLabel)
        {
            if (this == null || !isActiveAndEnabled) return Task.FromResult(false);
            if (pendingConfirmation != null) return pendingConfirmation.Task;

            pendingConfirmation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var response = pendingConfirmation.Task;
            if (patchPopup == null)
            {
                var canvas = GetComponentInParent<Canvas>();
                var prefab = Resources.Load<GameObject>("UIPrefabs/Popups/DefaultConfirmPopup");
                var template = prefab == null ? null : prefab.GetComponent<DefaultConfirmPopup>();
                if (canvas != null && template != null)
                {
                    patchPopup = Instantiate(template, canvas.rootCanvas.transform, false);
                    if (patchPopup.transform is RectTransform rect)
                    {
                        rect.anchoredPosition = Vector2.zero;
                        rect.localScale = Vector3.one;
                    }
                }
                else
                {
                    Debug.LogError("[LoginScene] 확인 팝업 프리팹 또는 Canvas가 없습니다.");
                }
            }
            if (patchPopup != null)
            {
                patchPopup.Open(message, () => CompleteConfirmation(true), () => CompleteConfirmation(false),
                    description, confirmLabel, Loc("UI_COMMON_CANCEL", "취소"));
                patchPopup.transform.SetAsLastSibling();
            }
            if (patchPopup == null) CompleteConfirmation(false);
            RefreshStartState();
            return response;
        }

        private void CompleteConfirmation(bool confirmed)
        {
            var response = pendingConfirmation;
            pendingConfirmation = null;
            if (patchPopup != null) patchPopup.Close();
            response?.TrySetResult(confirmed);
        }

        private void HandleLoginComplete(bool success)
        {
            loginSucceeded = success;
            loginFinished = true;

            RefreshStartState();
        }

        private bool HasStartupError()
        {
            return startupManagerMissing
                || patchFailed
                || (loginFinished && !loginSucceeded)
                || (UserDataManager.Instance != null && !string.IsNullOrEmpty(UserDataManager.Instance.InitialDataError));
        }

        private float ComputeTargetProgress()
        {
            if (sceneTransitionStarted || IsReadyToEnterLobby)
                return 1f;
            if (!contentReady)
            {
                if (ContentPatch != null && ContentPatch.RequiredBytes > 0)
                    return 0.20f + 0.45f * Mathf.Clamp01(ContentPatch.DownloadProgress);
                if (ContentPatch != null && ContentPatch.UpdatedCatalogs > 0)
                    return 0.20f;
                return 0.12f;
            }

            float progress = 0.65f;
            if (loginFinished && loginSucceeded) progress += 0.10f;
            if (DataManager.Instance != null && DataManager.Instance.IsDataLoaded) progress += 0.10f;
            if (soundInitializationFinished) progress += 0.07f;
            if (UserDataManager.Instance != null && UserDataManager.Instance.IsInitialDataLoaded) progress += 0.08f;
            return Mathf.Clamp01(progress);
        }

        private void UpdateProgressVisuals()
        {
            if (sceneTransitionStarted)
            {
                transitionDotTimer += Time.unscaledDeltaTime;
                ApplyProgressVisuals(1f, false, true);
                return;
            }

            float target = ComputeTargetProgress();
            if (target < displayedProgress)
            {
                displayedProgress = target;
            }
            else
            {
                float speed = (IsReadyToEnterLobby || ContentPatch == null || ContentPatch.RequiredBytes == 0) ? 1.6f : 0.9f;
                displayedProgress = Mathf.MoveTowards(displayedProgress, target, Time.unscaledDeltaTime * speed);
            }

            bool hasError = HasStartupError();
            bool readyVisual = IsReadyToEnterLobby && !hasError && displayedProgress >= 0.995f;
            showingTouchPrompt = readyVisual;

            UpdateProgressDetailText(hasError);
            ApplyProgressVisuals(displayedProgress, hasError, readyVisual);
        }

        private void ApplyProgressVisuals(float progress, bool hasError, bool readyVisual)
        {
            float clamped = Mathf.Clamp01(progress);
            float fadeStep = Time.unscaledDeltaTime * 5f;

            if (sceneTransitionStarted)
            {
                if (loadingGroup != null) loadingGroup.alpha = 0f;
                if (touchPromptGroup != null)
                {
                    touchPromptGroup.alpha = 1f;
                    touchPromptGroup.transform.localScale = Vector3.one;
                }
                if (touchPromptText != null)
                {
                    LocalizedText.ApplyFont(touchPromptText);
                    int dots = ((int)(transitionDotTimer / 0.35f) + 2) % 3 + 1;
                    touchPromptText.text = Loc("UI_LOGIN_ENTERING_LOBBY", "로비 입장중") + new string('.', dots);
                }
                return;
            }

            if (loadingGroup != null)
            {
                float targetAlpha = readyVisual ? 0f : 1f;
                loadingGroup.alpha = Mathf.MoveTowards(loadingGroup.alpha, targetAlpha, fadeStep);
            }

            if (touchPromptGroup != null)
            {
                if (readyVisual)
                {
                    if (touchPromptText != null)
                    {
                        LocalizedText.ApplyFont(touchPromptText);
                        touchPromptText.text = Loc("UI_LOGIN_TOUCH_TO_START", "화면을 터치해 시작");
                    }

                    float pulse = Mathf.Sin(Time.unscaledTime * 2.8f);
                    float targetAlpha = 0.79f + 0.21f * pulse;
                    touchPromptGroup.alpha = Mathf.MoveTowards(touchPromptGroup.alpha, targetAlpha, Mathf.Max(fadeStep, 0.05f));
                    touchPromptGroup.transform.localScale = Vector3.one * (1f + 0.012f * pulse);
                }
                else
                {
                    touchPromptGroup.alpha = Mathf.MoveTowards(touchPromptGroup.alpha, 0f, fadeStep);
                    touchPromptGroup.transform.localScale = Vector3.one;
                }
            }

            if (progressFillRect != null)
                progressFillRect.anchorMax = new Vector2(clamped, 1f);

            if (progressFillImage != null)
                progressFillImage.color = hasError ? ErrorFillColor : NormalFillColor;

            if (statusText != null)
                statusText.color = hasError ? ErrorTextColor : NormalTextColor;

            if (progressDetailText != null)
                progressDetailText.color = hasError ? ErrorTextColor : NormalFillColor;

            if (progressFillTip != null)
                progressFillTip.SetActive(!hasError && clamped > 0.03f);
        }

        private void UpdateProgressDetailText(bool hasError)
        {
            if (progressDetailText == null) return;

            if (hasError)
            {
                LocalizedText.ApplyFont(progressDetailText);
                progressDetailText.text = patchFailed
                    ? Loc("UI_COMMON_RETRY", "재시도")
                    : Loc("UI_COMMON_ERROR", "오류");
                return;
            }

            int pct = Mathf.RoundToInt(displayedProgress * 100f);
            if (!contentReady && ContentPatch != null && ContentPatch.RequiredBytes > 0)
            {
                progressDetailText.text =
                    $"{FormatBytes(ContentPatch.DownloadedBytes)} / {FormatBytes(ContentPatch.RequiredBytes)} · {pct}%";
            }
            else
            {
                progressDetailText.text = $"{pct}%";
            }
        }

        private void RefreshStartState()
        {
            if (startButton != null)
            {
                startButton.interactable = pendingConfirmation == null && (patchFailed || IsReadyToEnterLobby)
                    && !sceneTransitionStarted;
            }

            if (statusText != null)
            {
                LocalizedText.ApplyFont(statusText);
                if (sceneTransitionStarted)
                    statusText.text = Loc("UI_LOGIN_ENTERING_LOBBY", "로비 입장중") + "...";
                else if (patchFailed)
                    statusText.text = ContentPatch?.WasCancelled == true
                        ? Loc("UI_LOGIN_DOWNLOAD_CANCELED", "다운로드가 취소되었습니다 · 탭하여 재시도")
                        : Loc("UI_LOGIN_UPDATE_FAILED_RETRY", "업데이트에 실패했습니다 · 탭하여 재시도");
                else if (!contentReady)
                {
                    if (ContentPatch != null && ContentPatch.RequiredBytes > 0)
                        statusText.text = Loc("UI_LOGIN_DOWNLOADING_CONTENT", "콘텐츠 다운로드 중...");
                    else if (ContentPatch?.Status?.Contains("catalog") == true)
                        statusText.text = Loc("UI_LOGIN_UPDATING_CATALOG", "콘텐츠 목록 갱신 중...");
                    else if (ContentPatch?.Status?.Contains("confirmation") == true)
                        statusText.text = Loc("UI_LOGIN_AWAITING_DOWNLOAD", "다운로드 확인 대기 중...");
                    else
                        statusText.text = Loc("UI_LOGIN_CHECKING_UPDATE", "업데이트 확인 중...");
                }
                else if (!loginFinished)
                    statusText.text = Loc("UI_LOGIN_LOGGING_IN", "계정 로그인 중...");
                else if (!loginSucceeded)
                    statusText.text = Loc("UI_LOGIN_LOGIN_FAILED", "로그인에 실패했습니다");
                else if (UserDataManager.Instance != null && !string.IsNullOrEmpty(UserDataManager.Instance.InitialDataError))
                    statusText.text = Loc("UI_LOGIN_USERDATA_FAILED", "유저 데이터를 불러오지 못했습니다");
                else
                    statusText.text = IsReadyToEnterLobby
                        ? Loc("UI_LOGIN_TOUCH_TO_START", "화면을 터치해 시작")
                        : Loc("UI_LOGIN_LOADING_GAMEDATA", "게임 데이터 불러오는 중...");
            }

            bool hasError = HasStartupError();
            UpdateProgressDetailText(hasError);
            ApplyProgressVisuals(displayedProgress, hasError, showingTouchPrompt);
        }

        private async void RunWaitForStartupDataAsync(CancellationToken ct)
        {
            try
            {
                await WaitForStartupDataAsync(ct);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private async Awaitable WaitForStartupDataAsync(CancellationToken ct)
        {
            while (!sceneTransitionStarted)
            {
                ct.ThrowIfCancellationRequested();
                RefreshStartState();
                if (IsReadyToEnterLobby) return;
                await Awaitable.NextFrameAsync(ct);
            }
        }

        private static void CancelAndDisposeCts(ref CancellationTokenSource cts)
        {
            var old = cts;
            cts = null;
            if (old == null) return;
            old.Cancel();
            old.Dispose();
        }

        private void OnClickStart()
        {
            if (pendingConfirmation != null) return;
            if (patchFailed)
            {
                displayedProgress = 0f;
                showingTouchPrompt = false;
                ApplyProgressVisuals(0f, false, false);
                _ = PrepareContentAsync();
                return;
            }
            if (!IsReadyToEnterLobby || sceneTransitionStarted)
                return;

            sceneTransitionStarted = true;
            transitionDotTimer = 0f;
            if (startButton != null)
                startButton.interactable = false;

            if (loadingGroup != null) loadingGroup.alpha = 0f;
            if (touchPromptGroup != null)
            {
                touchPromptGroup.alpha = 1f;
                touchPromptGroup.transform.localScale = Vector3.one;
            }
            if (touchPromptText != null)
            {
                LocalizedText.ApplyFont(touchPromptText);
                touchPromptText.text = Loc("UI_LOGIN_ENTERING_LOBBY", "로비 입장중") + "...";
            }
            if (statusText != null)
            {
                LocalizedText.ApplyFont(statusText);
                statusText.text = Loc("UI_LOGIN_ENTERING_LOBBY", "로비 입장중") + "...";
            }
            Canvas.ForceUpdateCanvases();

            LoadOutgameSceneNextFrameAsync();
        }

        private async void LoadOutgameSceneNextFrameAsync()
        {
            try
            {
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                if (this == null) return;
                Scavenger.Core.SceneTransitionManager.ClearReturnToStageInfo(clearLastPlayedStage: true);
                _ = SceneManager.LoadSceneAsync("OutgameScene");
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}
