using System;
using System.Collections.Generic;
using Scavenger.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scavenger.UI
{
    public enum OutGamePanelType
    {
        // 기존 씬과 프리팹에 저장된 패널 번호를 유지합니다.
        MainLobby = 1,
        ReadyToBattle = 2,
        CharacterDeck = 4,
        SelectOperation,
        SelectStage,
        TrainCharacter,
        StageInfo,
        Storage, // 계정 창고 패널 추가
        QuestBoard,
        Setting,
        StorySelect,
        Shop,
        Friend
    }

    public enum OutGamePopupType
    {
        CharacterSelect,
        CharacterLevelUpCelebration,
        SkillLevelUpCelebration,
        SkillLevelUp,
        SelectSkill,
        ItemInfo,
        DefaultConfirm,
        SelectCharacter,
        InviteFriend,
        Profile,
        DefaultInput,
        ProfileIcon,
        RewardClaim,
        StoryUnlock,
        PartyInvite,
        EnemyInfo,
        CharacterLevelUp
    }

    public class OutGameUIManager : MonoBehaviour
    {
        // =====================================================================
        // UI 전환 애니메이션 시간 상수 (빌드 시 이 상수 값들이 기본 사용됩니다)
        // =====================================================================
        public const float DEFAULT_PANEL_BG_FADE_IN_DURATION  = 0.20f;
        public const float DEFAULT_PANEL_UI_FADE_IN_DELAY     = 0.15f;
        public const float DEFAULT_PANEL_UI_FADE_IN_DURATION  = 0.20f;

        public const float DEFAULT_PANEL_UI_FADE_OUT_DURATION = 0.15f;
        public const float DEFAULT_PANEL_BG_FADE_OUT_DELAY    = 0.10f;
        public const float DEFAULT_PANEL_BG_FADE_OUT_DURATION = 0.20f;

        public const float DEFAULT_POPUP_FADE_IN_DURATION     = 0.15f;
        public const float DEFAULT_POPUP_FADE_OUT_DURATION    = 0.15f;

        public static OutGameUIManager Instance { get; private set; }

#if UNITY_EDITOR
        [Header("Transition Timing (Editor Only Override)")]
        [Tooltip("활성화하면 유니티 에디터 플레이 중 아래 인스펙터 수치로 상수 값을 실시간 오버라이드합니다.")]
        [SerializeField] private bool overrideTransitionTimingInEditor = true;
        [Min(0f)] [SerializeField] private float editorPanelBgFadeInDuration  = DEFAULT_PANEL_BG_FADE_IN_DURATION;
        [Min(0f)] [SerializeField] private float editorPanelUiFadeInDelay     = DEFAULT_PANEL_UI_FADE_IN_DELAY;
        [Min(0f)] [SerializeField] private float editorPanelUiFadeInDuration  = DEFAULT_PANEL_UI_FADE_IN_DURATION;
        [Min(0f)] [SerializeField] private float editorPanelUiFadeOutDuration = DEFAULT_PANEL_UI_FADE_OUT_DURATION;
        [Min(0f)] [SerializeField] private float editorPanelBgFadeOutDelay    = DEFAULT_PANEL_BG_FADE_OUT_DELAY;
        [Min(0f)] [SerializeField] private float editorPanelBgFadeOutDuration = DEFAULT_PANEL_BG_FADE_OUT_DURATION;
        [Min(0f)] [SerializeField] private float editorPopupFadeInDuration    = DEFAULT_POPUP_FADE_IN_DURATION;
        [Min(0f)] [SerializeField] private float editorPopupFadeOutDuration   = DEFAULT_POPUP_FADE_OUT_DURATION;
#endif

        public float PanelBgFadeInDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelBgFadeInDuration);
#endif
                return DEFAULT_PANEL_BG_FADE_IN_DURATION;
            }
        }

        public float PanelUiFadeInDelay
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelUiFadeInDelay);
#endif
                return DEFAULT_PANEL_UI_FADE_IN_DELAY;
            }
        }

        public float PanelUiFadeInDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelUiFadeInDuration);
#endif
                return DEFAULT_PANEL_UI_FADE_IN_DURATION;
            }
        }

        public float PanelUiFadeOutDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelUiFadeOutDuration);
#endif
                return DEFAULT_PANEL_UI_FADE_OUT_DURATION;
            }
        }

        public float PanelBgFadeOutDelay
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelBgFadeOutDelay);
#endif
                return DEFAULT_PANEL_BG_FADE_OUT_DELAY;
            }
        }

        public float PanelBgFadeOutDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPanelBgFadeOutDuration);
#endif
                return DEFAULT_PANEL_BG_FADE_OUT_DURATION;
            }
        }

        public float PopupFadeInDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPopupFadeInDuration);
#endif
                return DEFAULT_POPUP_FADE_IN_DURATION;
            }
        }

        public float PopupFadeOutDuration
        {
            get
            {
#if UNITY_EDITOR
                if (overrideTransitionTimingInEditor) return Mathf.Max(0f, editorPopupFadeOutDuration);
#endif
                return DEFAULT_POPUP_FADE_OUT_DURATION;
            }
        }

        [Header("Canvas Settings")]
        [SerializeField] private Transform canvasTransform;

        [Header("Panel Prefabs")]
        [SerializeField] private GameObject mainLobbyPanelPrefab;
        [SerializeField] private GameObject readyToBattlePanelPrefab;
        [SerializeField] private GameObject characterDeckPanelPrefab;
        [SerializeField] private GameObject selectOperationPanelPrefab;
        [SerializeField] private GameObject selectStagePanelPrefab;
        [SerializeField] private GameObject trainCharacterPanelPrefab;
        [SerializeField] private GameObject stageInfoPanelPrefab;
        [SerializeField] private GameObject storagePanelPrefab; // 계정 창고 프리팹
        [SerializeField] private GameObject questBoardPanelPrefab;
        [SerializeField] private GameObject settingPanelPrefab;
        [SerializeField] private GameObject storySelectPanelPrefab;
        [SerializeField] private GameObject shopPanelPrefab;
        [SerializeField] private GameObject friendPanelPrefab;

        [Header("Popup Prefabs")]
        [SerializeField] private GameObject characterSelectPopupPrefab;
        [SerializeField] private GameObject selectCharacterPopupPrefab;
        [SerializeField] private GameObject characterLevelUpPopupPrefab;
        [SerializeField] private GameObject characterLevelUpCelebrationPopupPrefab;
        [SerializeField] private GameObject skillLevelUpCelebrationPopupPrefab;
        [SerializeField] private GameObject skillLevelUpPopupPrefab;
        [SerializeField] private GameObject selectSkillPopupPrefab;
        [SerializeField] private GameObject itemInfoPopupPrefab;
        [SerializeField] private GameObject enemyInfoPopupPrefab;
        [SerializeField] private GameObject defaultConfirmPopupPrefab;
        [SerializeField] private GameObject inviteFriendPopupPrefab;
        [SerializeField] private GameObject profilePopupPrefab;
        [SerializeField] private GameObject defaultInputPopupPrefab;
        [SerializeField] private GameObject profileIconPopupPrefab;
        [SerializeField] private GameObject rewardClaimPopupPrefab;
        [SerializeField] private GameObject storyUnlockPopupPrefab;
        [SerializeField] private GameObject partyInvitePopupPrefab;

        // [Header("Persistent UI")]
        // [SerializeField] private GameObject persistentPartyListUI; // 파티 리스트 패널

        private struct PanelHistoryEntry
        {
            public OutGamePanelType panelType;
            public List<GameObject> openPopups; // 아래(먼저 열린 팝업) -> 위(나중에 열린 팝업) 순서
        }

        private Dictionary<OutGamePanelType, GameObject> _cachedPanels = new Dictionary<OutGamePanelType, GameObject>();
        private Stack<PanelHistoryEntry> _panelHistory = new Stack<PanelHistoryEntry>();
        private OutGamePanelType _currentPanelType = OutGamePanelType.MainLobby;
        private Dictionary<OutGamePopupType, GameObject> _cachedPopups = new Dictionary<OutGamePopupType, GameObject>();
        private Stack<GameObject> _activePopups = new Stack<GameObject>();
        private readonly Dictionary<GameObject, UI_Transition> _closingPopups = new Dictionary<GameObject, UI_Transition>();
        private Transform _inactiveUIRoot;
        private CanvasGroup _sceneLobbyBackgroundCanvasGroup;
        private Action _activePanelTransitionCleanup;
        private bool _hasClaimedLobbyPendingRewardsOnBoot;
        private Scavenger.Network.DTOs.ClaimPendingRewardsResponse _deferredRewardClaimResponse;
        private uint _panelMusicRequestVersion;

        public StageType SelectedStageType { get; private set; } = StageType.Normal;
        public int SelectedStageId { get; private set; } = 1;

        public event Action OnOutGameRefreshed;

        private bool IsPartyScope(OutGamePanelType type)
        {
            return type == OutGamePanelType.StageInfo || 
                   type == OutGamePanelType.CharacterDeck;
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else
            {
                Destroy(gameObject);
                return;
            }

            if (GetComponent<PartyInviteController>() == null)
            {
                gameObject.AddComponent<PartyInviteController>();
            }
        }

        private void OnDestroy()
        {
            if (PendingRewardManager.HasInstance)
                PendingRewardManager.Instance.OnRewardsClaimed -= HandlePendingRewardsClaimed;

            if (Instance == this) Instance = null;
            _activePanelTransitionCleanup = null;
            _deferredRewardClaimResponse = null;
            _cachedPanels.Clear();
            _cachedPopups.Clear();
            _activePopups.Clear();
            _closingPopups.Clear();
            _panelHistory.Clear();
        }

        private void Start()
        {
            PendingRewardManager.Instance.OnRewardsClaimed += HandlePendingRewardsClaimed;
            Scavenger.RedDot.RedDotManager.Instance.EnsureBound(this);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (GetComponent<OutGameCheatController>() == null)
            {
                gameObject.AddComponent<OutGameCheatController>();
            }
#endif
            if (Scavenger.Core.SceneTransitionManager.TryConsumeReturnToStageInfo(out int returnStageId, out StageType returnStageType))
            {
                RestoreStageInfoOnEntry(returnStageId, returnStageType);
            }
            else
            {
                ShowPanel(OutGamePanelType.MainLobby);
            }
        }

        private void RestoreStageInfoOnEntry(int stageId, StageType stageType)
        {
            if (stageId <= 0 || GetPanelPrefabByType(OutGamePanelType.StageInfo) == null)
            {
                ShowPanel(OutGamePanelType.MainLobby);
                return;
            }

            StageType resolvedType = stageType == StageType.None ? StageType.Normal : stageType;
            if (DataManager.Instance != null)
            {
                StageData stageData = DataManager.Instance.GetData<StageData>("Stage", stageId);
                if (stageData != null && stageData.stageType != StageType.None)
                {
                    resolvedType = stageData.stageType;
                }
            }

            SelectedStageId = stageId;
            SelectedStageType = resolvedType;

            _panelHistory.Clear();
            _panelHistory.Push(new PanelHistoryEntry { panelType = OutGamePanelType.MainLobby, openPopups = null });
            _panelHistory.Push(new PanelHistoryEntry { panelType = OutGamePanelType.SelectOperation, openPopups = null });
            _panelHistory.Push(new PanelHistoryEntry { panelType = OutGamePanelType.SelectStage, openPopups = null });

            ShowPanel(OutGamePanelType.StageInfo, panel =>
            {
                var infoPanel = panel.GetComponent<StageInfoPanel>();
                if (infoPanel != null)
                {
                    infoPanel.SetStageForNextOpen(SelectedStageId);
                }
            });
        }

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                GoBack();
            }
        }

        public void ShowPanel(OutGamePanelType panelType)
        {
            ShowPanel(panelType, null);
        }

        private void ShowPanel(OutGamePanelType panelType, Action<GameObject> beforeEnable)
        {
            if (_currentPanelType == OutGamePanelType.Setting
                && panelType != OutGamePanelType.Setting
                && TryInterceptLeaveSettingPanel(() => ShowPanel(panelType, beforeEnable)))
            {
                return;
            }

            CompleteActivePanelTransitionImmediate();

            if (!IsPartyScope(panelType)
                && Scavenger.Network.NetworkPartyManager.HasInstance
                && Scavenger.Network.NetworkPartyManager.Instance.IsMultiplay)
            {
                _ = Scavenger.Network.NetworkPartyManager.Instance.LeavePartyAsync();
            }

            bool hasActiveOutgoing = _cachedPanels.TryGetValue(_currentPanelType, out GameObject outgoingPanel)
                                     && outgoingPanel != null
                                     && outgoingPanel.activeSelf;

            // 이미 해당 패널이 활성화된 상태에서 동일 패널이 재호출된 경우
            if (hasActiveOutgoing && _currentPanelType == panelType)
            {
                beforeEnable?.Invoke(outgoingPanel);
                outgoingPanel.SetActive(true);
                GetOrAddTransition(outgoingPanel, UITransitionType.Panel, panelType).ShowImmediate(true);
                SyncPanelMusic();
                return;
            }

            GameObject targetPanel = GetOrCreatePanel(panelType, beforeEnable);
            if (targetPanel == null)
            {
                return;
            }

            OutGamePanelType previousPanelType = _currentPanelType;
            _currentPanelType = panelType;

            // 1) 최초 진입 (예: 게임 시작 시 MainLobby 오픈): 페이드인으로 등장
            if (!hasActiveOutgoing)
            {
                if (panelType == OutGamePanelType.MainLobby)
                {
                    ClearPanelHistoryAndPopups();
                }

                targetPanel.SetActive(true);
                targetPanel.transform.SetAsLastSibling();
                SyncPanelMusic();

                UI_Transition targetTrans = GetOrAddTransition(targetPanel, UITransitionType.Panel, panelType);
                _activePanelTransitionCleanup = () =>
                {
                    _activePanelTransitionCleanup = null;
                    if (targetTrans != null) targetTrans.ShowImmediate(true);
                    HandleMainLobbyReady(isReturnFromOtherPanel: false);
                };
                targetTrans.PlayFadeIn(() => _activePanelTransitionCleanup?.Invoke());
                return;
            }

            // 2) 예외 케이스: 다른 패널에서 MainLobby로 이동할 때는 히스토리를 비우고 현재 패널이 투명으로 벗겨지는 연출
            if (panelType == OutGamePanelType.MainLobby)
            {
                ClearPanelHistoryAndPopups();

                // 현재 패널에 떠 있던 팝업들도 함께 닫아줍니다.
                List<GameObject> outgoingPopups = CaptureAndClearCurrentActivePopups();
                for (int i = 0; i < outgoingPopups.Count; i++)
                {
                    ClosePopup(outgoingPopups[i]);
                }

                targetPanel.SetActive(true);
                targetPanel.transform.SetAsLastSibling();
                SyncPanelMusic();
                outgoingPanel.transform.SetAsLastSibling();
                for (int i = 0; i < outgoingPopups.Count; i++)
                {
                    if (outgoingPopups[i] != null)
                    {
                        outgoingPopups[i].transform.SetAsLastSibling();
                    }
                }

                UI_Transition targetTrans = GetOrAddTransition(targetPanel, UITransitionType.Panel, panelType);
                UI_Transition outgoingTrans = GetOrAddTransition(outgoingPanel, UITransitionType.Panel, previousPanelType);

                targetTrans.ShowImmediate(false);

                _activePanelTransitionCleanup = () =>
                {
                    _activePanelTransitionCleanup = null;
                    if (outgoingTrans != null) outgoingTrans.StopTransition();
                    if (outgoingPanel != null) outgoingPanel.SetActive(false);
                    for (int i = 0; i < outgoingPopups.Count; i++)
                    {
                        if (outgoingPopups[i] != null)
                        {
                            if (_closingPopups.TryGetValue(outgoingPopups[i], out UI_Transition pTrans) && pTrans != null)
                            {
                                pTrans.StopTransition();
                            }
                            _closingPopups.Remove(outgoingPopups[i]);
                            outgoingPopups[i].SetActive(false);
                        }
                    }
                    if (targetTrans != null) targetTrans.ShowImmediate(true);
                    HandleMainLobbyReady(isReturnFromOtherPanel: true);
                };

                outgoingTrans.PlayFadeOut(() => _activePanelTransitionCleanup?.Invoke());
                return;
            }

            // 3) 일반 패널 진입:
            // 기존 패널과 그 위에 떠 있던 팝업들을 세트로 히스토리에 저장하고,
            // 새 패널이 맨 위에서 투명 -> 불투명으로 덮은 뒤 기존 패널+팝업을 비활성화합니다.
            List<GameObject> savedPopups = CaptureAndClearCurrentActivePopups();
            PushOrUpdatePanelHistory(previousPanelType, savedPopups);

            UI_Transition prevTrans = GetOrAddTransition(outgoingPanel, UITransitionType.Panel, previousPanelType);
            prevTrans.ShowImmediate(false);
            for (int i = 0; i < savedPopups.Count; i++)
            {
                if (savedPopups[i] != null)
                {
                    GetOrAddTransition(savedPopups[i], UITransitionType.Popup).ShowImmediate(false);
                }
            }

            targetPanel.SetActive(true);
            targetPanel.transform.SetAsLastSibling();
            SyncPanelMusic();

            UI_Transition newTrans = GetOrAddTransition(targetPanel, UITransitionType.Panel, panelType);
            _activePanelTransitionCleanup = () =>
            {
                _activePanelTransitionCleanup = null;
                if (newTrans != null) newTrans.ShowImmediate(true);
                if (outgoingPanel != null) outgoingPanel.SetActive(false);
                for (int i = 0; i < savedPopups.Count; i++)
                {
                    if (savedPopups[i] != null && !_activePopups.Contains(savedPopups[i]))
                    {
                        savedPopups[i].SetActive(false);
                    }
                }
            };

            newTrans.PlayFadeIn(() => _activePanelTransitionCleanup?.Invoke());
        }

        private List<GameObject> CaptureAndClearCurrentActivePopups()
        {
            List<GameObject> list = new List<GameObject>(_activePopups.Count);
            if (_activePopups.Count > 0)
            {
                GameObject[] arr = _activePopups.ToArray();
                // Stack.ToArray()는 Top -> Bottom 순서이므로, 아래(먼저 열린 팝업) -> 위(나중에 열린 팝업) 순서로 뒤집어 저장합니다.
                for (int i = arr.Length - 1; i >= 0; i--)
                {
                    if (arr[i] != null && arr[i].activeSelf)
                    {
                        list.Add(arr[i]);
                    }
                }
                _activePopups.Clear();
            }
            return list;
        }

        private void PushOrUpdatePanelHistory(OutGamePanelType panelType, List<GameObject> openPopups)
        {
            if (_panelHistory.Count > 0 && _panelHistory.Peek().panelType == panelType)
            {
                _panelHistory.Pop();
            }

            _panelHistory.Push(new PanelHistoryEntry
            {
                panelType = panelType,
                openPopups = openPopups
            });
        }

        private void ClearPanelHistoryAndPopups()
        {
            while (_panelHistory.Count > 0)
            {
                PanelHistoryEntry entry = _panelHistory.Pop();
                if (entry.openPopups != null)
                {
                    for (int i = 0; i < entry.openPopups.Count; i++)
                    {
                        if (entry.openPopups[i] != null)
                        {
                            entry.openPopups[i].SetActive(false);
                        }
                    }
                }
            }
        }

        private GameObject GetOrCreatePanel(OutGamePanelType panelType, Action<GameObject> beforeEnable)
        {
            if (_cachedPanels.TryGetValue(panelType, out GameObject cachedPanel) && cachedPanel != null)
            {
                beforeEnable?.Invoke(cachedPanel);
                return cachedPanel;
            }

            GameObject prefabToLoad = GetPanelPrefabByType(panelType);
            if (prefabToLoad != null && canvasTransform != null)
            {
                GameObject newPanel = beforeEnable != null
                    ? InstantiateInactive(prefabToLoad)
                    : Instantiate(prefabToLoad, canvasTransform, false);
                RectTransform rect = newPanel.GetComponent<RectTransform>();
                if (rect != null)
                {
                    rect.anchoredPosition = Vector2.zero;
                    rect.localScale = Vector3.one;
                }
                _cachedPanels[panelType] = newPanel;
                beforeEnable?.Invoke(newPanel);
                return newPanel;
            }

            Debug.LogError($"[OutGameUIManager] 패널 프리팹 또는 캔버스 연결 누락! ({panelType})");
            return null;
        }

        private void CompleteActivePanelTransitionImmediate()
        {
            if (_activePanelTransitionCleanup != null)
            {
                Action cleanup = _activePanelTransitionCleanup;
                _activePanelTransitionCleanup = null;
                cleanup.Invoke();
            }
        }

        private UI_Transition GetOrAddTransition(GameObject obj, UITransitionType type, OutGamePanelType? panelType = null)
        {
            if (obj == null) return null;

            UI_Transition transition = obj.GetComponent<UI_Transition>();
            if (transition == null)
            {
                transition = obj.AddComponent<UI_Transition>();
            }

            transition.EnsureInitialized(type);

            if (type == UITransitionType.Panel && panelType == OutGamePanelType.MainLobby)
            {
                CanvasGroup lobbyBg = GetSceneLobbyBackgroundCanvasGroup();
                if (lobbyBg != null)
                {
                    transition.BindExternalBackground(lobbyBg);
                }
            }

            return transition;
        }

        private CanvasGroup GetSceneLobbyBackgroundCanvasGroup()
        {
            if (_sceneLobbyBackgroundCanvasGroup != null) return _sceneLobbyBackgroundCanvasGroup;
            if (canvasTransform == null) return null;

            Transform bgTransform = canvasTransform.Find("BackgroundImage");
            if (bgTransform != null)
            {
                _sceneLobbyBackgroundCanvasGroup = bgTransform.GetComponent<CanvasGroup>();
                if (_sceneLobbyBackgroundCanvasGroup == null)
                {
                    _sceneLobbyBackgroundCanvasGroup = bgTransform.gameObject.AddComponent<CanvasGroup>();
                }
            }

            return _sceneLobbyBackgroundCanvasGroup;
        }

        private GameObject InstantiateInactive(GameObject prefab)
        {
            if (_inactiveUIRoot == null)
            {
                var root = new GameObject("InactiveUIRoot");
                root.transform.SetParent(canvasTransform, false);
                root.SetActive(false);
                _inactiveUIRoot = root.transform;
            }

            // 활성 프리팹도 OnEnable이 실행되기 전에 초기값을 전달할 수 있게 합니다.
            GameObject instance = Instantiate(prefab, _inactiveUIRoot, false);
            instance.SetActive(false);
            instance.transform.SetParent(canvasTransform, false);
            return instance;
        }

        public void GoToQuestShortcut(string shortcut, string shortcutValue)
        {
            switch (shortcut)
            {
                case "STAGE_SELECT":
                    if (int.TryParse(shortcutValue, out int stageId) && stageId > 0)
                    {
                        OpenStageInfo(stageId);
                    }
                    else
                    {
                        OpenStageSelect(StageType.Normal);
                    }
                    break;

                case "TRAIN_CHARACTOR":
                    if (!int.TryParse(shortcutValue, out int charId) || charId < 0)
                    {
                        Debug.LogWarning($"[OutGameUIManager] 잘못된 캐릭터 바로가기 값: {shortcutValue}");
                        return;
                    }

                    ShowPanel(OutGamePanelType.TrainCharacter, panel =>
                    {
                        var trainPanel = panel.GetComponent<TrainCharacterPanel>();
                        if (trainPanel != null)
                        {
                            trainPanel.SetCharacterForNextOpen(charId);
                        }
                    });
                    break;

                case "SHOP":
                    if (_currentPanelType == OutGamePanelType.Shop)
                    {
                        List<GameObject> openPopups = CaptureAndClearCurrentActivePopups();
                        for (int i = 0; i < openPopups.Count; i++)
                        {
                            ClosePopup(openPopups[i]);
                        }
                    }

                    ShowPanel(OutGamePanelType.Shop, panel =>
                    {
                        var shopPanel = panel.GetComponent<ShopPanel>();
                        if (shopPanel != null && !string.IsNullOrWhiteSpace(shortcutValue))
                        {
                            shopPanel.SetShopTypeForNextOpen(shortcutValue);
                        }
                    });
                    break;

                default:
                    Debug.LogWarning($"[OutGameUIManager] 지원하지 않는 퀘스트 바로가기: {shortcut}");
                    break;
            }
        }

        public T ShowPopup<T>(OutGamePopupType popupType) where T : MonoBehaviour
        {
            return ShowPopup<T>(popupType, null);
        }

        // beforeEnable에서는 팝업을 직접 열지 않고 초기값만 설정합니다.
        public T ShowPopup<T>(OutGamePopupType popupType, Action<T> beforeEnable) where T : MonoBehaviour
        {
            GameObject popupObj = null;

            if (_cachedPopups.TryGetValue(popupType, out GameObject cachedPopup) && cachedPopup != null)
            {
                popupObj = cachedPopup;
            }
            else
            {
                GameObject prefabToLoad = GetPopupPrefabByType(popupType);
                if (prefabToLoad != null && canvasTransform != null)
                {
                    popupObj = beforeEnable != null
                        ? InstantiateInactive(prefabToLoad)
                        : Instantiate(prefabToLoad, canvasTransform, false);
                    RectTransform rect = popupObj.GetComponent<RectTransform>();
                    if (rect != null)
                    {
                        rect.anchoredPosition = Vector2.zero;
                        rect.localScale = Vector3.one;
                    }
                    _cachedPopups[popupType] = popupObj;
                }
                else
                {
                    Debug.LogError($"[OutGameUIManager] 윈도우 프리팹 또는 캔버스 연결 누락! ({popupType})");
                    return null;
                }
            }

            if (_closingPopups.TryGetValue(popupObj, out UI_Transition closingTrans))
            {
                _closingPopups.Remove(popupObj);
                if (closingTrans != null) closingTrans.StopTransition();
            }

            T popup = popupObj.GetComponent<T>();
            if (beforeEnable != null)
            {
                if (popup == null)
                {
                    Debug.LogError($"[OutGameUIManager] 팝업에 {typeof(T).Name} 컴포넌트가 없습니다. ({popupType})");
                    return null;
                }

                // 이미 열린 팝업을 재사용해도 새 인자로 OnEnable이 실행되게 합니다.
                popupObj.SetActive(false);
                beforeEnable(popup);
            }

            popupObj.SetActive(true);
            popupObj.transform.SetAsLastSibling();
            if (_activePopups.Count == 0 || _activePopups.Peek() != popupObj)
            {
                _activePopups.Push(popupObj);
            }

            UI_Transition popupTransition = GetOrAddTransition(popupObj, UITransitionType.Popup);
            popupTransition.PlayFadeIn();
            SoundManager.Play(SoundKey.UIPopupOpen);

            return popup;
        }

        public ItemInfoPopup ShowItemInfoPopup(int itemId)
        {
            if (itemId <= 0) return null;

            return ShowPopup<ItemInfoPopup>(OutGamePopupType.ItemInfo,
                popup => popup.SetItemForNextOpen(itemId));
        }

        public EnemyInfoPopup ShowEnemyInfoPopup(int enemyId)
        {
            if (enemyId <= 0) return null;

            return ShowPopup<EnemyInfoPopup>(OutGamePopupType.EnemyInfo,
                popup => popup.SetEnemyForNextOpen(enemyId));
        }

        public DefaultConfirmPopup ShowDefaultConfirmPopup(string message, Action onConfirm,
            Action onCancel = null, string description = null,
            string confirmLabel = "확인", string cancelLabel = "취소")
        {
            return ShowPopup<DefaultConfirmPopup>(OutGamePopupType.DefaultConfirm,
                popup => popup.Configure(message, onConfirm, onCancel, description, confirmLabel, cancelLabel));
        }

        public DefaultInputPopup ShowDefaultInputPopup(
            string title,
            Action<string> onConfirm,
            string initialText = "",
            string placeholder = "",
            int characterLimit = 20,
            string description = null,
            Func<string, string> validator = null,
            Action onCancel = null,
            string confirmLabel = "확인",
            string cancelLabel = "취소",
            InputCharacterFilter inputFilter = null,
            bool closeOnConfirm = true)
        {
            return ShowPopup<DefaultInputPopup>(OutGamePopupType.DefaultInput,
                popup => popup.Configure(title, onConfirm, initialText, placeholder, characterLimit, description, validator, onCancel, confirmLabel, cancelLabel, inputFilter, closeOnConfirm));
        }

        public RewardClaimPopup ShowRewardClaimPopup(Scavenger.Network.DTOs.ClaimPendingRewardsResponse response, Action onClose = null)
        {
            if (response == null || !response.hasClaimed) return null;

            bool hasGranted = response.grantedRewards != null && response.grantedRewards.Exists(r => r != null && r.id > 0 && r.count > 0);
            bool hasGrouped = !hasGranted && response.claimedGroups != null && response.claimedGroups.Exists(g =>
                g != null && g.rewards != null && g.rewards.Exists(r => r != null && r.id > 0 && r.count > 0));
            if (!hasGranted && !hasGrouped) return null;

            return ShowPopup<RewardClaimPopup>(OutGamePopupType.RewardClaim,
                popup => popup.Configure(response, onClose));
        }

        public RewardClaimPopup ShowRewardClaimPopup(IReadOnlyList<Scavenger.Network.DTOs.QuestRewardDto> rewards, string title = null, string subtitle = null, Action onClose = null)
        {
            if (rewards == null || rewards.Count == 0) return null;

            bool hasValid = false;
            for (int i = 0; i < rewards.Count; i++)
            {
                var r = rewards[i];
                if (r != null && r.id > 0 && r.count > 0)
                {
                    hasValid = true;
                    break;
                }
            }
            if (!hasValid) return null;

            return ShowPopup<RewardClaimPopup>(OutGamePopupType.RewardClaim,
                popup => popup.Configure(rewards, title, subtitle, onClose));
        }

        // 공용 오버레이의 토스트 대기열을 사용해 로딩 중에도 메시지가 가려지지 않게 합니다.
        public ToastPopup ShowToast(string message, float? duration = null)
        {
            var manager = Scavenger.Network.NetworkRequestManager.Instance;
            return manager != null ? manager.ShowToast(message, duration) : null;
        }

        public void GoBack()
        {
            if (Scavenger.Network.NetworkRequestManager.IsInputBlocked) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (OutGameCheatController.TryCloseIfOpen()) return;
#endif
            if (IsStoryPlaybackActive()) return;

            // 이미 꺼져 있거나 파괴된 팝업 참조를 먼저 정리합니다.
            while (_activePopups.Count > 0 && (_activePopups.Peek() == null || !_activePopups.Peek().activeSelf))
            {
                _activePopups.Pop();
            }

            // 현재 패널에 떠 있는 최상단 팝업 1개만 닫습니다.
            if (_activePopups.Count > 0)
            {
                GameObject topPopup = _activePopups.Peek();
                if (topPopup.TryGetComponent<IOutGameBackHandler>(out var backHandler)
                    && (!(backHandler is Behaviour behaviour) || behaviour.isActiveAndEnabled))
                {
                    backHandler.HandleBack();
                }
                else
                {
                    ClosePopup(topPopup);
                }
                return;
            }

            if (_panelHistory.Count > 0)
            {
                if (TryInterceptLeaveSettingPanel(GoBack)) return;

                CompleteActivePanelTransitionImmediate();

                OutGamePanelType outgoingPanelType = _currentPanelType;
                PanelHistoryEntry prevEntry = _panelHistory.Pop();
                OutGamePanelType previousPanelType = prevEntry.panelType;
                List<GameObject> restoredPopups = prevEntry.openPopups;

                _cachedPanels.TryGetValue(outgoingPanelType, out GameObject currentPanel);

                Action<GameObject> beforeEnablePrev = null;
                if (previousPanelType == OutGamePanelType.SelectStage)
                {
                    StageType stageTypeToRestore = SelectedStageType == StageType.None ? StageType.Normal : SelectedStageType;
                    beforeEnablePrev = panel =>
                    {
                        var selectPanel = panel.GetComponent<SelectStagePanel>();
                        if (selectPanel != null)
                        {
                            selectPanel.SetStageTypeForNextOpen(stageTypeToRestore);
                        }
                    };
                }

                GameObject prevPanel = GetOrCreatePanel(previousPanelType, beforeEnablePrev);
                if (prevPanel != null)
                {
                    _currentPanelType = previousPanelType;

                    if (!IsPartyScope(previousPanelType)
                        && Scavenger.Network.NetworkPartyManager.HasInstance
                        && Scavenger.Network.NetworkPartyManager.Instance.IsMultiplay)
                    {
                        _ = Scavenger.Network.NetworkPartyManager.Instance.LeavePartyAsync();
                    }

                    // 1) 직전 패널을 밑에 즉시 불투명 상태로 활성화
                    prevPanel.SetActive(true);
                    prevPanel.transform.SetAsLastSibling();
                    SyncPanelMusic();
                    UI_Transition prevTrans = GetOrAddTransition(prevPanel, UITransitionType.Panel, previousPanelType);
                    prevTrans.ShowImmediate(false);

                    // 2) 직전 패널 위에 떠 있던 팝업들도 순서대로 즉시 불투명 상태로 복원
                    _activePopups.Clear();
                    if (restoredPopups != null)
                    {
                        for (int i = 0; i < restoredPopups.Count; i++)
                        {
                            GameObject popup = restoredPopups[i];
                            if (popup == null) continue;

                            if (_closingPopups.TryGetValue(popup, out UI_Transition closingTrans))
                            {
                                _closingPopups.Remove(popup);
                                if (closingTrans != null) closingTrans.StopTransition();
                            }

                            popup.SetActive(true);
                            popup.transform.SetAsLastSibling();
                            GetOrAddTransition(popup, UITransitionType.Popup).ShowImmediate(false);
                            _activePopups.Push(popup);
                        }
                    }

                    // 3) 현재 닫힐 패널을 가장 위에 배치한 뒤 투명으로 벗겨냅니다.
                    if (currentPanel != null)
                    {
                        currentPanel.transform.SetAsLastSibling();
                    }

                    if (currentPanel != null && currentPanel.activeSelf && currentPanel != prevPanel)
                    {
                        UI_Transition currentTrans = GetOrAddTransition(currentPanel, UITransitionType.Panel, outgoingPanelType);
                        _activePanelTransitionCleanup = () =>
                        {
                            _activePanelTransitionCleanup = null;
                            if (currentTrans != null) currentTrans.StopTransition();
                            if (currentPanel != null) currentPanel.SetActive(false);
                            if (prevTrans != null) prevTrans.ShowImmediate(true);
                            if (restoredPopups != null)
                            {
                                for (int i = 0; i < restoredPopups.Count; i++)
                                {
                                    if (restoredPopups[i] != null && restoredPopups[i].activeSelf)
                                    {
                                        GetOrAddTransition(restoredPopups[i], UITransitionType.Popup).ShowImmediate(true);
                                    }
                                }
                            }
                            if (previousPanelType == OutGamePanelType.MainLobby)
                                HandleMainLobbyReady(isReturnFromOtherPanel: true);
                        };
                        currentTrans.PlayFadeOut(() => _activePanelTransitionCleanup?.Invoke());
                    }
                    else
                    {
                        if (currentPanel != null && currentPanel != prevPanel)
                        {
                            currentPanel.SetActive(false);
                        }
                        prevTrans.ShowImmediate(true);
                        if (restoredPopups != null)
                        {
                            for (int i = 0; i < restoredPopups.Count; i++)
                            {
                                if (restoredPopups[i] != null && restoredPopups[i].activeSelf)
                                {
                                    GetOrAddTransition(restoredPopups[i], UITransitionType.Popup).ShowImmediate(true);
                                }
                            }
                        }
                        if (previousPanelType == OutGamePanelType.MainLobby)
                            HandleMainLobbyReady(isReturnFromOtherPanel: true);
                    }
                }
                else if (currentPanel != null)
                {
                    currentPanel.SetActive(false);
                }
            }
        }

        public void ClosePopup(GameObject popup)
        {
            if (popup == null) return;

            if (_activePopups.Count > 0 && _activePopups.Peek() == popup)
            {
                _activePopups.Pop();
            }
            else if (_activePopups.Count > 0)
            {
                Stack<GameObject> temp = new Stack<GameObject>();
                while (_activePopups.Count > 0)
                {
                    var w = _activePopups.Pop();
                    if (w != popup) temp.Push(w);
                }
                while (temp.Count > 0) _activePopups.Push(temp.Pop());
            }

            if (!popup.activeInHierarchy)
            {
                popup.SetActive(false);
                return;
            }

            if (_closingPopups.ContainsKey(popup))
            {
                return;
            }

            UI_Transition popupTransition = GetOrAddTransition(popup, UITransitionType.Popup);
            _closingPopups[popup] = popupTransition;
            popupTransition.PlayFadeOut(() =>
            {
                _closingPopups.Remove(popup);
                if (popup != null)
                {
                    popup.SetActive(false);
                }
            });
        }

        private GameObject GetPanelPrefabByType(OutGamePanelType type)
        {
            switch (type)
            {
                case OutGamePanelType.MainLobby: return mainLobbyPanelPrefab;
                case OutGamePanelType.ReadyToBattle: return readyToBattlePanelPrefab;
                case OutGamePanelType.CharacterDeck: return characterDeckPanelPrefab;
                case OutGamePanelType.SelectOperation: return selectOperationPanelPrefab;
                case OutGamePanelType.SelectStage: return selectStagePanelPrefab;
                case OutGamePanelType.TrainCharacter: return trainCharacterPanelPrefab;
                case OutGamePanelType.StageInfo: return stageInfoPanelPrefab;
                case OutGamePanelType.Storage: return storagePanelPrefab;
                case OutGamePanelType.QuestBoard: return questBoardPanelPrefab;
                case OutGamePanelType.Setting: return settingPanelPrefab;
                case OutGamePanelType.StorySelect:
                    if (storySelectPanelPrefab == null)
                        storySelectPanelPrefab = Resources.Load<GameObject>("UIPrefabs/Panels/StorySelectPanel");
                    return storySelectPanelPrefab;
                case OutGamePanelType.Shop:
                    if (shopPanelPrefab == null)
                        shopPanelPrefab = Resources.Load<GameObject>("UIPrefabs/Panels/ShopPanel");
                    return shopPanelPrefab;
                case OutGamePanelType.Friend:
                    if (friendPanelPrefab == null)
                        friendPanelPrefab = Resources.Load<GameObject>("UIPrefabs/Panels/FriendPanel");
                    return friendPanelPrefab;
            }
            return null;
        }

        private bool TryInterceptLeaveSettingPanel(Action continueNavigation)
        {
            if (_currentPanelType != OutGamePanelType.Setting) return false;
            if (!_cachedPanels.TryGetValue(OutGamePanelType.Setting, out GameObject settingPanelObj)
                || settingPanelObj == null
                || !settingPanelObj.activeInHierarchy
                || !settingPanelObj.TryGetComponent<SettingPanel>(out var settingPanel))
            {
                return false;
            }

            return settingPanel.TryConfirmDiscardChanges(continueNavigation);
        }

        private bool IsStoryPlaybackActive()
        {
            if (_cachedPanels.TryGetValue(OutGamePanelType.StorySelect, out GameObject storyPanelObj)
                && storyPanelObj != null
                && storyPanelObj.activeInHierarchy
                && storyPanelObj.TryGetComponent<StorySelectPanel>(out var storyPanel))
            {
                return storyPanel.IsStoryPlaybackActive;
            }
            return false;
        }

        internal bool OwnsTransform(Transform target)
        {
            return canvasTransform != null && target != null && target.IsChildOf(canvasTransform);
        }

        private void SyncPanelMusic()
        {
            if (!TryResolveEffectivePanelMusic(out SoundKey key, out float fadeIn, out float fadeOut))
                return;

            RequestPanelMusicAsync(key, fadeIn, fadeOut);
        }

        private bool TryResolveEffectivePanelMusic(out SoundKey key, out float fadeIn, out float fadeOut)
        {
            if (_cachedPanels.TryGetValue(_currentPanelType, out GameObject currentObj)
                && TryReadPanelMusic(currentObj, out key, out fadeIn, out fadeOut))
            {
                return true;
            }

            foreach (PanelHistoryEntry entry in _panelHistory)
            {
                if (_cachedPanels.TryGetValue(entry.panelType, out GameObject historyObj)
                    && TryReadPanelMusic(historyObj, out key, out fadeIn, out fadeOut))
                {
                    return true;
                }
            }

            if (_cachedPanels.TryGetValue(OutGamePanelType.MainLobby, out GameObject lobbyObj)
                && TryReadPanelMusic(lobbyObj, out key, out fadeIn, out fadeOut))
            {
                return true;
            }

            key = SoundKey.LobbyMusic;
            fadeIn = 0.5f;
            fadeOut = 0.5f;
            return true;
        }

        private static bool TryReadPanelMusic(GameObject panelObj, out SoundKey key, out float fadeIn, out float fadeOut)
        {
            if (panelObj != null
                && panelObj.TryGetComponent<UI_SceneMusic>(out var panelMusic)
                && panelMusic.enabled
                && panelMusic.SoundKey != SoundKey.None)
            {
                key = panelMusic.SoundKey;
                fadeIn = panelMusic.FadeInSeconds;
                fadeOut = panelMusic.FadeOutSeconds;
                return true;
            }

            key = SoundKey.None;
            fadeIn = 0f;
            fadeOut = 0f;
            return false;
        }

        private async void RequestPanelMusicAsync(SoundKey key, float fadeIn, float fadeOut)
        {
            uint version = ++_panelMusicRequestVersion;
            if (!SoundManager.IsAudioEnabled || key == SoundKey.None)
                return;

            Scene ownerScene = gameObject.scene;

            try
            {
                if (!await SoundManager.InitializeAsync())
                    return;

                if (this == null || !isActiveAndEnabled || version != _panelMusicRequestVersion
                    || IsStoryPlaybackActive() || !ownerScene.IsValid() || !ownerScene.isLoaded)
                    return;

                SoundManager.PlayOrResumeMusic(key, ownerScene, fadeIn, fadeOut);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        public void RefreshActiveUI()
        {
            var refreshed = new HashSet<IOutGameRefreshable>();
            foreach (var panel in _cachedPanels.Values)
            {
                if (panel == null || !panel.activeInHierarchy) continue;
                var targets = panel.GetComponentsInChildren<IOutGameRefreshable>(false);
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] != null && refreshed.Add(targets[i]))
                        targets[i].RefreshOutGameUI();
                }
            }

            foreach (var popup in _activePopups)
            {
                if (popup == null || !popup.activeInHierarchy) continue;
                var targets = popup.GetComponentsInChildren<IOutGameRefreshable>(false);
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] != null && refreshed.Add(targets[i]))
                        targets[i].RefreshOutGameUI();
                }
            }

            OnOutGameRefreshed?.Invoke();
        }

        public void RefreshOutGameDataAndUI(bool showLoading = false, bool showErrorToast = false, Action<bool> onComplete = null)
        {
            if (UserDataManager.Instance == null)
            {
                RefreshActiveUI();
                onComplete?.Invoke(false);
                return;
            }

            UserDataManager.Instance.RefreshAllOutGameData(showLoading, showErrorToast, success =>
            {
                if (this == null) return;
                RefreshActiveUI();
                onComplete?.Invoke(success);
            });
        }

        private void HandleMainLobbyReady(bool isReturnFromOtherPanel)
        {
            TryClaimPendingRewardsOnLobbyReady();

            var auth = Scavenger.Network.NetworkAuthManager.Instance;
            if (auth != null && !string.IsNullOrEmpty(auth.AuthToken))
            {
                var partyManager = Scavenger.Network.NetworkPartyManager.EnsureInstance();
                if (!partyManager.IsConnected)
                {
                    partyManager.Connect();
                }

                var friendManager = FriendManager.EnsureInstance();
                friendManager.BindPartyHub();
                if (!friendManager.HasLoadedOverview)
                {
                    friendManager.RefreshOverview(showLoading: false, showErrorToast: false);
                }
                Scavenger.RedDot.RedDotManager.Instance.EnsureBound(this);
            }

            if (isReturnFromOtherPanel
                || (UserDataManager.Instance != null && UserDataManager.Instance.IsInitialDataLoaded))
            {
                RefreshOutGameDataAndUI(showLoading: false, showErrorToast: false);
            }
        }

        private void TryClaimPendingRewardsOnLobbyReady()
        {
            if (!Application.isPlaying) return;

            var auth = Scavenger.Network.NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken)) return;

            bool hasStoryPendingHint = Scavenger.Story.StoryProgressManager.HasInstance
                && Scavenger.Story.StoryProgressManager.Instance.HasPendingRewardsHint;

            if (_hasClaimedLobbyPendingRewardsOnBoot && !hasStoryPendingHint)
                return;

            PendingRewardManager.Instance.ClaimPendingRewards(
                onSuccess: _ => _hasClaimedLobbyPendingRewardsOnBoot = true,
                showLoading: false,
                showErrorToast: false);
        }

        private void HandlePendingRewardsClaimed(Scavenger.Network.DTOs.ClaimPendingRewardsResponse response)
        {
            if (this == null || !isActiveAndEnabled || response == null || !response.hasClaimed)
                return;

            if (IsStoryPlaybackActive())
            {
                _deferredRewardClaimResponse = response;
                return;
            }

            ShowRewardClaimPopup(response);
        }

        public void TryShowDeferredRewardClaimPopup()
        {
            if (_deferredRewardClaimResponse == null || IsStoryPlaybackActive())
                return;

            var pending = _deferredRewardClaimResponse;
            _deferredRewardClaimResponse = null;
            ShowRewardClaimPopup(pending);
        }

        private GameObject GetPopupPrefabByType(OutGamePopupType type)
        {
            switch (type)
            {
                case OutGamePopupType.CharacterSelect: return characterSelectPopupPrefab;
                case OutGamePopupType.CharacterLevelUpCelebration: return characterLevelUpCelebrationPopupPrefab;
                case OutGamePopupType.SkillLevelUpCelebration: return skillLevelUpCelebrationPopupPrefab;
                case OutGamePopupType.SkillLevelUp: return skillLevelUpPopupPrefab;
                case OutGamePopupType.SelectSkill: return selectSkillPopupPrefab;
                case OutGamePopupType.ItemInfo: return itemInfoPopupPrefab;
                case OutGamePopupType.EnemyInfo:
                    if (enemyInfoPopupPrefab == null)
                        enemyInfoPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/EnemyInfoPopup");
                    return enemyInfoPopupPrefab;
                case OutGamePopupType.DefaultConfirm: return defaultConfirmPopupPrefab;
                case OutGamePopupType.SelectCharacter: return selectCharacterPopupPrefab;
                case OutGamePopupType.InviteFriend: return inviteFriendPopupPrefab;
                case OutGamePopupType.Profile:
                    if (profilePopupPrefab == null)
                        profilePopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/ProfilePopup");
                    return profilePopupPrefab;
                case OutGamePopupType.DefaultInput:
                    if (defaultInputPopupPrefab == null)
                        defaultInputPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/DefaultInputPopup");
                    return defaultInputPopupPrefab;
                case OutGamePopupType.ProfileIcon:
                    if (profileIconPopupPrefab == null)
                        profileIconPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/ProfileIconPopup");
                    return profileIconPopupPrefab;
                case OutGamePopupType.RewardClaim:
                    if (rewardClaimPopupPrefab == null)
                        rewardClaimPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/RewardClaimPopup");
                    return rewardClaimPopupPrefab;
                case OutGamePopupType.StoryUnlock:
                    if (storyUnlockPopupPrefab == null)
                        storyUnlockPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/StoryUnlockPopup");
                    return storyUnlockPopupPrefab;
                case OutGamePopupType.PartyInvite:
                    if (partyInvitePopupPrefab == null)
                        partyInvitePopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/PartyInvitePopup");
                    return partyInvitePopupPrefab;
                case OutGamePopupType.CharacterLevelUp:
                    if (characterLevelUpPopupPrefab == null)
                        characterLevelUpPopupPrefab = Resources.Load<GameObject>("UIPrefabs/Popups/CharacterLevelUpPopup");
                    return characterLevelUpPopupPrefab;
            }
            return null;
        }

        public void OpenStageSelect(StageType stageType = StageType.Normal)
        {
            SelectedStageType = stageType == StageType.None ? StageType.Normal : stageType;
            ShowPanel(OutGamePanelType.SelectStage, panel =>
            {
                var selectPanel = panel.GetComponent<SelectStagePanel>();
                if (selectPanel != null)
                {
                    selectPanel.SetStageTypeForNextOpen(SelectedStageType);
                }
            });
        }

        public void OpenStageInfo(int stageId, StageType stageType)
        {
            if (stageType != StageType.None)
            {
                SelectedStageType = stageType;
            }
            OpenStageInfo(stageId);
        }

        public void OpenStageInfo(int stageId)
        {
            int targetStageId = stageId > 0 ? stageId : SelectedStageId;
            StageData stageData = DataManager.Instance != null
                ? DataManager.Instance.GetData<StageData>("Stage", targetStageId)
                : null;
            if (stageData != null && !UnlockConditionEvaluator.IsSatisfied(stageData.UnlockCondition))
            {
                ShowToast(UnlockConditionEvaluator.GetLockedMessage(stageData.UnlockCondition));
                return;
            }

            if (stageId > 0)
            {
                SelectedStageId = stageId;
            }

            if (_currentPanelType == OutGamePanelType.StageInfo
                && _cachedPanels.TryGetValue(OutGamePanelType.StageInfo, out GameObject currentStagePanel)
                && currentStagePanel != null
                && currentStagePanel.activeSelf)
            {
                List<GameObject> openPopups = CaptureAndClearCurrentActivePopups();
                for (int i = 0; i < openPopups.Count; i++)
                {
                    ClosePopup(openPopups[i]);
                }
            }

            ShowPanel(OutGamePanelType.StageInfo, panel =>
            {
                var infoPanel = panel.GetComponent<StageInfoPanel>();
                if (infoPanel != null)
                {
                    infoPanel.SetStageForNextOpen(SelectedStageId);
                    if (panel.activeInHierarchy)
                    {
                        infoPanel.RefreshUI();
                    }
                }
            });
        }

        public void OnClickGoToLobby() => ShowPanel(OutGamePanelType.MainLobby);
        public void OnClickGoToReadyToBattle() => ShowPanel(OutGamePanelType.ReadyToBattle);
        public void OnClickGoToParty() => ShowPopup<InviteFriendPopup>(OutGamePopupType.InviteFriend);
        public void OpenMyProfile() => ShowPopup<ProfilePopup>(OutGamePopupType.Profile, p => p.ConfigureForSelf());
        public void OpenUserProfile(int userId)
        {
            if (userId <= 0) return;
            ShowPopup<ProfilePopup>(OutGamePopupType.Profile, p => p.ConfigureForUser(userId));
        }
        public void OnClickGoToCharacterDeck() => ShowPanel(OutGamePanelType.CharacterDeck);
        public void OnClickGoToSelectOperation() => ShowPanel(OutGamePanelType.SelectOperation);
        public void OnClickGoToSelectStage() => OpenStageSelect(SelectedStageType);
        public void OnClickGoToTrainCharacter() => ShowPanel(OutGamePanelType.TrainCharacter);
        public void OnClickGoToStageInfo() => OpenStageInfo(SelectedStageId);
        public void OnClickGoToStorage() => ShowPanel(OutGamePanelType.Storage);
        public void OnClickGoToQuestBoard() => ShowPanel(OutGamePanelType.QuestBoard);
        public void OnClickGoToSetting() => ShowPanel(OutGamePanelType.Setting);
        public void OpenStorySelect(int chapterId = 1)
        {
            ShowPanel(OutGamePanelType.StorySelect, panel =>
            {
                var storyPanel = panel.GetComponent<StorySelectPanel>();
                if (storyPanel != null)
                {
                    storyPanel.SetChapterForNextOpen(chapterId);
                }
            });
        }
        public void OnClickGoToStorySelect() => OpenStorySelect(1);

        public void OpenShop(string shopType = "Convenience")
        {
            ShowPanel(OutGamePanelType.Shop, panel =>
            {
                var shopPanel = panel.GetComponent<ShopPanel>();
                if (shopPanel != null)
                {
                    shopPanel.SetShopTypeForNextOpen(shopType);
                }
            });
        }
        public void OnClickGoToShop() => OpenShop("Convenience");
    }
}
