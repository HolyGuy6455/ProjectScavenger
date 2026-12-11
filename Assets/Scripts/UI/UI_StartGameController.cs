using Scavenger.Network;
using Scavenger.Network.DTOs;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class UI_StartGameController : MonoBehaviour
    {
        [SerializeField] private Button startGameButton;

        private void Awake()
        {
            if (startGameButton != null)
            {
                startGameButton.onClick.AddListener(OnStartGameClicked);
            }
        }

        private void OnEnable()
        {
            if (NetworkPartyManager.Instance != null)
            {
                NetworkPartyManager.Instance.OnGameStartBroadcasted += HandleGameStart;
                NetworkPartyManager.Instance.OnHostGameStartBroadcasted += HandleHostGameStart;
                NetworkPartyManager.Instance.OnMatchStartRejected += HandleMatchStartRejected;
            }

            _isReady = false;
            if (NetworkPartyManager.Instance != null &&
                NetworkPartyManager.Instance.IsMultiplay &&
                NetworkPartyManager.Instance.PartyMembers != null)
            {
                var myInfo = NetworkPartyManager.Instance.PartyMembers.Find(NetworkPartyManager.IsLocalUser);
                if (myInfo != null) _isReady = myInfo.isReady;
            }

            GetComponentInParent<StageInfoPanel>()?.SetMyReadyState(_isReady);

            LocalizationManager.OnLanguageChanged += RefreshButtonText;
            RefreshButtonText();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshButtonText;

            if (NetworkPartyManager.Instance != null)
            {
                NetworkPartyManager.Instance.OnGameStartBroadcasted -= HandleGameStart;
                NetworkPartyManager.Instance.OnHostGameStartBroadcasted -= HandleHostGameStart;
                NetworkPartyManager.Instance.OnMatchStartRejected -= HandleMatchStartRejected;
            }
        }

        private bool _isReady = false;

        private static int GetCurrentStageId()
        {
            return OutGameUIManager.Instance != null && OutGameUIManager.Instance.SelectedStageId > 0
                ? OutGameUIManager.Instance.SelectedStageId
                : 1;
        }

        private static int GetCurrentStageStaminaCost()
        {
            int stageId = GetCurrentStageId();
            if (DataManager.Instance != null)
            {
                StageData stageData = DataManager.Instance.GetData<StageData>("Stage", stageId);
                if (stageData != null)
                {
                    return Mathf.Max(0, stageData.staminaCost);
                }
            }
            return 10;
        }

        private void OnStartGameClicked()
        {
            if (NetworkPartyManager.Instance != null)
            {
                int stageId = GetCurrentStageId();
                if (!_isReady)
                {
                    int cost = GetCurrentStageStaminaCost();
                    if (cost > 0 && UserDataManager.Instance != null && UserDataManager.Instance.GetCurrentStamina() < cost)
                    {
                        string msg = LocalizationManager.HasKey("UI_STAGEINFO_STAMINA_INSUFFICIENT")
                            ? string.Format(LocalizationManager.Get("UI_STAGEINFO_STAMINA_INSUFFICIENT"), cost)
                            : $"피로도가 부족합니다. (필요: {cost})";
                        NetworkRequestManager.Instance?.ShowToast(msg);
                        return;
                    }
                }

                _isReady = !_isReady;
                GetComponentInParent<StageInfoPanel>()?.SetMyReadyState(_isReady);
                NetworkPartyManager.Instance.SendReadyState(_isReady, stageId);
                RefreshButtonText();
                Debug.Log($"[Match] 레디 상태 변경됨: {_isReady}");
            }
        }

        private void RefreshButtonText()
        {
            if (startGameButton == null) return;

            string key = _isReady ? "UI_STAGEINFO_BTN_CANCEL_READY" : "UI_STAGEINFO_BTN_DEPLOY";
            var textComponent = startGameButton.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
            if (textComponent != null)
            {
                var loc = textComponent.GetComponent<LocalizedText>();
                if (loc != null)
                {
                    loc.SetKey(key);
                }
                else
                {
                    LocalizedText.ApplyFont(textComponent);
                    textComponent.text = LocalizationManager.Get(key);
                }
            }
            else
            {
                var textMesh = startGameButton.GetComponentInChildren<UnityEngine.UI.Text>(true);
                if (textMesh != null)
                {
                    textMesh.text = LocalizationManager.Get(key);
                }
            }
        }

        private async void HandleMatchStartRejected(MatchStartRejectedDto dto)
        {
            _isReady = false;
            GetComponentInParent<StageInfoPanel>()?.SetMyReadyState(false);
            RefreshButtonText();

            if (dto == null) return;

            if (dto.canAbandonSingle && OutGameUIManager.Instance != null)
            {
                string title = LocalizationManager.HasKey("UI_MATCH_DUPLICATE_SINGLE_TITLE")
                    ? LocalizationManager.Get("UI_MATCH_DUPLICATE_SINGLE_TITLE")
                    : "진행 중인 미션 확인";
                string desc = LocalizationManager.HasKey("UI_MATCH_DUPLICATE_SINGLE_DESC")
                    ? LocalizationManager.Get("UI_MATCH_DUPLICATE_SINGLE_DESC")
                    : dto.message;

                OutGameUIManager.Instance.ShowDefaultConfirmPopup(
                    desc,
                    async () =>
                    {
                        if (this == null || !isActiveAndEnabled || NetworkPartyManager.Instance == null) return;
                        bool abandoned = await NetworkPartyManager.Instance.AbandonActiveSingleMatchAsync();
                        if (this == null || !isActiveAndEnabled) return;
                        if (abandoned)
                        {
                            _isReady = true;
                            GetComponentInParent<StageInfoPanel>()?.SetMyReadyState(true);
                            NetworkPartyManager.Instance.SendReadyState(true, GetCurrentStageId());
                            RefreshButtonText();
                        }
                        else
                        {
                            NetworkRequestManager.Instance.ShowToast(dto.message);
                        }
                    },
                    description: title);
                return;
            }

            if (dto.code == "InsufficientStamina")
            {
                UserDataManager.Instance?.FetchItemList(false, false);
            }

            string msg = dto.code == "AlreadyInMultiplayer" && LocalizationManager.HasKey("UI_MATCH_DUPLICATE_MULTI_DESC")
                ? LocalizationManager.Get("UI_MATCH_DUPLICATE_MULTI_DESC")
                : dto.message;
            NetworkRequestManager.Instance.ShowToast(msg);
        }

        private void HandleGameStart(string ip, int port, string matchToken, string mapSceneName)
        {
            string resolvedMap = !string.IsNullOrWhiteSpace(mapSceneName) ? mapSceneName.Trim() : GetSelectedMapSceneName();
            Debug.Log($"[DEBUG-TRACE] [UI_StartGameController] 서버로부터 HandleGameStart 수신! ip:{ip} port:{port} map:{resolvedMap} matchToken: {matchToken}");
            
            // TODO: ip와 port 정보를 저장해두고 인게임 씬에서 Netcode(NGO)로 접속 시도해야 함
            PlayerPrefs.SetString("TargetServerIP", ip);
            PlayerPrefs.SetInt("TargetServerPort", port);
            PlayerPrefs.SetString("MatchToken", matchToken);
            PlayerPrefs.SetString("SelectedMap", resolvedMap);
            PlayerPrefs.SetInt("IsTestMode", 0);
            PlayerPrefs.Save();

            RecordPlayedStage(resolvedMap);

            // 로딩 씬으로 넘어감 (인텐트 지정)
            Scavenger.Core.SceneTransitionManager.LoadSceneWithIntent(Scavenger.Core.LoadingIntent.EnterInGame);
        }

        private void HandleHostGameStart(string matchToken)
        {
            Debug.Log($"[DEBUG-TRACE] [UI_StartGameController] 서버로부터 HandleHostGameStart 수신! matchToken: {matchToken}");

            string selectedMap = GetSelectedMapSceneName();
            PlayerPrefs.SetString("MatchToken", matchToken);
            PlayerPrefs.SetString("SelectedMap", selectedMap);
            PlayerPrefs.SetInt("IsTestMode", 0);
            PlayerPrefs.Save();

            RecordPlayedStage(selectedMap);

            // 로컬 호스트 모드로 로딩 씬 진입
            Scavenger.Core.SceneTransitionManager.LoadSceneWithIntent(Scavenger.Core.LoadingIntent.StartSingleplayerHost);
        }

        private void RecordPlayedStage(string mapSceneName)
        {
            int stageId = OutGameUIManager.Instance != null && OutGameUIManager.Instance.SelectedStageId > 0
                ? OutGameUIManager.Instance.SelectedStageId
                : 1;
            StageType stageType = OutGameUIManager.Instance != null
                ? OutGameUIManager.Instance.SelectedStageType
                : StageType.Normal;

            if (DataManager.Instance != null)
            {
                StageData currentData = DataManager.Instance.GetData<StageData>("Stage", stageId);
                string targetMap = string.IsNullOrWhiteSpace(mapSceneName) ? null : mapSceneName.Trim();

                if (targetMap != null && (currentData == null ||
                    !string.Equals(currentData.sceneName?.Trim(), targetMap, System.StringComparison.OrdinalIgnoreCase)))
                {
                    var allStages = DataManager.Instance.GetAllData<StageData>("Stage");
                    if (allStages != null)
                    {
                        foreach (var stage in allStages)
                        {
                            if (stage != null &&
                                string.Equals(stage.sceneName?.Trim(), targetMap, System.StringComparison.OrdinalIgnoreCase))
                            {
                                currentData = stage;
                                stageId = stage.id;
                                break;
                            }
                        }
                    }
                }

                if (currentData != null && currentData.stageType != StageType.None)
                {
                    stageType = currentData.stageType;
                }
            }

            Scavenger.Core.SceneTransitionManager.RecordLastPlayedStage(stageId, stageType);
        }

        private string GetSelectedMapSceneName()
        {
            int stageId = OutGameUIManager.Instance != null ? OutGameUIManager.Instance.SelectedStageId : 1;
            if (DataManager.Instance != null)
            {
                StageData stageData = DataManager.Instance.GetData<StageData>("Stage", stageId);
                if (stageData != null && !string.IsNullOrWhiteSpace(stageData.sceneName))
                {
                    return stageData.sceneName.Trim();
                }
            }
            return "Stage001";
        }
    }
}
