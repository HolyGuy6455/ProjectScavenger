using System;
using UnityEngine;
using System.Collections.Generic;
using Unity.Netcode;

namespace Scavenger.Manager
{
    public enum GameResultState
    {
        None,
        Clear,
        Fail,
        Exit
    }

    public class GameFlowManager : MonoBehaviour
    {
        public static GameFlowManager Instance { get; private set; }

        public GameResultState CurrentState { get; private set; } = GameResultState.None;

        public event Action<GameResultState> OnGameEnded;

        // 탈출 UI 연동을 위한 이벤트
        public event Action<Scavenger.Environment.ExtractionZone, bool> OnExtractionStateChanged;
        
        // 생존자 수 변경 이벤트 (탈출 구역 재평가용)
        public event Action<int> OnAlivePlayersChanged;

        private int _lastAlivePlayersCount = -1;
        private bool _hasHadAlivePlayers;
        private bool _gameEndedNotified;
        private bool _returnToMainMenuStarted;
        private bool _menuPresentationInterrupted;
        private bool _clearFlowActive;
        private int _clearGeneration;
        private PlayerController _clearPlayer;
        private BaseUltimateSkill _clearUltimate;
        private bool _clearHasPlayer;
        private bool _clearHadUltimate;
        private bool _clearWaitedForUltimate;
        private bool _clearExitStarted;
        private bool _clearStartedWhileDead;
        private bool _clearInputLocked;
        private bool _clearPlayerWasSpawned;
        private bool _clearPlayerWasOwner;
        private int _clearPlayerPresentationVersion;
        private int _clearUltimatePresentationVersion;
        private NetworkManager _clearNetwork;
        private bool _clearNetworkWasListening;
        private ulong _clearLocalClientId;
        private Scavenger.Network.NetworkGameResultSender _clearResultSender;
        private float _gameplayStartTime = -1f;
        private float _finalClearTimeSeconds;

        public void NotifyExtractionState(Scavenger.Environment.ExtractionZone zone, bool isExtracting)
        {
            OnExtractionStateChanged?.Invoke(zone, isExtracting);
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void Update()
        {
            if (_gameplayStartTime < 0f && CurrentState == GameResultState.None
                && !Scavenger.Network.MatchStartCoordinator.IsWaitingForMatchStart)
            {
                _gameplayStartTime = Time.unscaledTime;
            }

            if (_clearFlowActive)
            {
                if (!IsClearContextValid(_clearGeneration)) CancelClearFlow();
                else if (_clearHasPlayer && !_clearExitStarted && !_gameEndedNotified) TryStartClearExit();
            }

            // 방장(서버) 혹은 오프라인 상태에서만 생존자 수 추적
            bool isOffline = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
            if (!Scavenger.Network.MatchStartCoordinator.IsWaitingForMatchStart
                && (isOffline || NetworkManager.Singleton.IsServer))
            {
                int currentAlive = GetAlivePlayersCount();
                if (currentAlive > 0)
                {
                    _hasHadAlivePlayers = true;
                }

                if (currentAlive != _lastAlivePlayersCount)
                {
                    _lastAlivePlayersCount = currentAlive;
                    OnAlivePlayersChanged?.Invoke(currentAlive);

                    // 최소 한 명 이상의 플레이어가 참여/생존한 적이 있을 때만 전멸(currentAlive == 0) 패배 처리
                    if (_hasHadAlivePlayers && currentAlive == 0 && CurrentState == GameResultState.None)
                    {
                        OnGameFailed();
                    }
                }
            }
        }

        public int GetAlivePlayersCount()
        {
            bool isOffline = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
            if (isOffline || !NetworkManager.Singleton.IsServer)
            {
                if (PlayerController.LocalInstance != null)
                {
                    var localHealth = PlayerController.LocalInstance.GetComponent<Health>();
                    return (localHealth != null && (!localHealth.IsDead
                        || PlayerController.LocalInstance.IsWaitingForDeathAnimation
                        || PlayerController.LocalInstance.HasLivingReserveCharacter())) ? 1 : 0;
                }
                return 1;
            }

            int count = 0;
            foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject != null)
                {
                    var health = client.PlayerObject.GetComponent<Health>();
                    var player = client.PlayerObject.GetComponent<PlayerController>();
                    if (health != null && (!health.IsDead
                        || (player != null && (player.IsWaitingForDeathAnimation || player.HasLivingReserveCharacter())))) count++;
                }
            }
            return count;
        }

        public void OnGameCleared()
        {
            if (CurrentState != GameResultState.None || !isActiveAndEnabled) return;

            Debug.Log("[GameFlowManager] 게임 클리어 상태로 전환됩니다.");
            CurrentState = GameResultState.Clear;
            _finalClearTimeSeconds = _gameplayStartTime >= 0f
                ? Mathf.Max(0f, Time.unscaledTime - _gameplayStartTime)
                : 0f;

            _clearGeneration++;
            _clearFlowActive = true;
            _clearExitStarted = false;
            _clearPlayer = PlayerController.LocalInstance;
            _clearHasPlayer = _clearPlayer != null;
            _clearStartedWhileDead = _clearHasPlayer && _clearPlayer.IsDeathPresented;
            _clearNetwork = NetworkManager.Singleton;
            _clearNetworkWasListening = _clearNetwork != null && _clearNetwork.IsListening;
            if (_clearNetworkWasListening)
            {
                _clearLocalClientId = _clearNetwork.LocalClientId;
                _clearNetwork.OnClientDisconnectCallback += HandleClearClientDisconnected;
            }

            // 처음부터 로컬 플레이어가 없었던 경우에는 기존 즉시 완료 흐름을 유지합니다.
            if (!_clearHasPlayer)
            {
                PrepareClearUI();
                EndGame(GameResultState.Clear);
                return;
            }

            _clearPlayerPresentationVersion = _clearPlayer.PresentationVersion;
            _clearPlayerWasSpawned = _clearPlayer.IsSpawned;
            _clearPlayerWasOwner = _clearPlayer.IsOwner;
            if (_clearStartedWhileDead)
            {
                // 이미 전멸한 상태에서 파티원이 탈출한 경우 Exit 연출 없이 함께 클리어 처리합니다.
                _clearUltimate = null;
                _clearHadUltimate = false;
                _clearUltimatePresentationVersion = 0;
                _clearWaitedForUltimate = false;
                _clearExitStarted = true;
                PrepareClearUI();
                EndGame(GameResultState.Clear);
                return;
            }

            _clearUltimate = _clearPlayer.GetActiveUltimateSkill();
            _clearHadUltimate = _clearUltimate != null;
            _clearUltimatePresentationVersion = _clearHadUltimate ? _clearUltimate.PresentationVersion : 0;
            _clearWaitedForUltimate = _clearHadUltimate && _clearUltimate.IsPresentationPlaying;
            _clearPlayer.PresentationInterrupted += HandleClearPresentationInterrupted;
            _clearInputLocked = true;
            _clearPlayer.SetCinematicInputLocked(this, true);
            TryStartClearExit();
        }

        private void TryStartClearExit()
        {
            int generation = _clearGeneration;
            if (!IsClearContextValid(generation))
            {
                CancelClearFlow();
                return;
            }
            if (_clearExitStarted) return;
            if (_clearWaitedForUltimate)
            {
                if (_clearUltimate.IsPresentationPlaying) return;
                if (!_clearUltimate.LastPresentationCompleted)
                {
                    CancelClearFlow();
                    return;
                }
            }

            // 이 클라이언트의 진행 중이던 궁극기만 기다립니다. 파티원의 연출과는 동기화하지 않습니다.
            _clearExitStarted = true;
            PrepareClearUI();
            if (!IsClearContextValid(generation))
            {
                CancelClearFlow();
                return;
            }
            _clearPlayer.PlayCinematic("Exit", false,
                () => CompleteClearExit(generation), () => CancelClearFlow(generation));
        }

        private void CompleteClearExit(int generation)
        {
            if (!IsClearContextValid(generation))
            {
                CancelClearFlow(generation);
                return;
            }
            EndGame(GameResultState.Clear);
        }

        private bool IsClearContextValid(int generation)
        {
            if (!_clearFlowActive || generation != _clearGeneration
                || !isActiveAndEnabled || CurrentState != GameResultState.Clear) return false;
            if (HasClearConnectionChanged()) return false;
            if (!_clearHasPlayer) return true;
            if (_clearPlayer == null || !ReferenceEquals(PlayerController.LocalInstance, _clearPlayer)
                || !_clearPlayer.isActiveAndEnabled
                || (_clearPlayerWasSpawned && !_clearPlayer.IsSpawned)
                || (_clearPlayerWasOwner && !_clearPlayer.IsOwner)) return false;
            if (_clearStartedWhileDead) return true;
            if (_clearPlayer.IsDeathPresented
                || _clearPlayer.PresentationVersion != _clearPlayerPresentationVersion) return false;
            if (!ReferenceEquals(_clearPlayer.GetActiveUltimateSkill(), _clearUltimate)) return false;
            if (_clearHadUltimate && (_clearUltimate == null || !_clearUltimate.isActiveAndEnabled
                || _clearUltimate.PresentationVersion != _clearUltimatePresentationVersion)) return false;
            return true;
        }

        private bool HasClearConnectionChanged()
        {
            return _clearNetworkWasListening && (_clearNetwork == null
                || !ReferenceEquals(NetworkManager.Singleton, _clearNetwork) || !_clearNetwork.IsListening);
        }

        private static void PrepareClearUI()
        {
            var menuToggle = FindObjectOfType<MenuToggleController>();
            if (menuToggle != null) menuToggle.PrepareClearResultUI();
        }

        private void HandleClearPresentationInterrupted() => CancelClearFlow();

        private void HandleClearClientDisconnected(ulong clientId)
        {
            if (clientId == _clearLocalClientId) CancelClearFlow(interruptPresentation: true);
        }

        private void ReleaseClearInputLock()
        {
            if (!_clearInputLocked) return;
            _clearInputLocked = false;
            if (_clearPlayer != null) _clearPlayer.SetCinematicInputLocked(this, false);
        }

        private void UnsubscribeClearResult()
        {
            if (!ReferenceEquals(_clearResultSender, null))
            {
                _clearResultSender.OnGameResultReceived -= HandleGameResultReceived;
                _clearResultSender.OnGameResultFailed -= HandleGameResultFailed;
            }
            _clearResultSender = null;
        }

        private void CancelClearFlow(int generation)
        {
            if (generation == _clearGeneration) CancelClearFlow();
        }

        private void CancelClearFlow(bool interruptPresentation = false)
        {
            // 연결 종료나 매니저 해제는 플레이어 despawn을 기다리지 않고 진행 중인 연출도 중단합니다.
            // 이미 완료한 Clear 또는 다른 수명의 플레이어 연출에는 관여하지 않습니다.
            var playerToInterrupt = _clearFlowActive && !_gameEndedNotified && !_clearStartedWhileDead
                && (interruptPresentation || HasClearConnectionChanged())
                && _clearPlayer != null && _clearPlayer.PresentationVersion == _clearPlayerPresentationVersion
                ? _clearPlayer : null;
            _clearGeneration++;
            _clearFlowActive = false;
            _clearExitStarted = false;
            _clearStartedWhileDead = false;
            if (!ReferenceEquals(_clearPlayer, null))
                _clearPlayer.PresentationInterrupted -= HandleClearPresentationInterrupted;
            if (!ReferenceEquals(_clearNetwork, null))
                _clearNetwork.OnClientDisconnectCallback -= HandleClearClientDisconnected;
            ReleaseClearInputLock();
            UnsubscribeClearResult();
            _clearPlayer = null;
            _clearUltimate = null;
            _clearNetwork = null;
            // 취소 콜백이 재진입하기 전에 위에서 세대와 구독을 무효화합니다.
            if (playerToInterrupt != null) playerToInterrupt.InterruptPresentation();
        }

        private void OnDisable() => CancelClearFlow(interruptPresentation: true);

        private void OnDestroy()
        {
            CancelClearFlow(interruptPresentation: true);
            if (Instance == this) Instance = null;
        }

        public void OnGameFailed()
        {
            if (CurrentState != GameResultState.None) return;

            Debug.Log("[GameFlowManager] 게임 오버 상태로 전환됩니다.");
            CurrentState = GameResultState.Fail;
            _finalClearTimeSeconds = _gameplayStartTime >= 0f
                ? Mathf.Max(0f, Time.unscaledTime - _gameplayStartTime)
                : 0f;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.IsListening)
            {
                foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
                {
                    var player = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerController>() : null;
                    if (player != null && player.IsSpawned)
                    {
                        player.NotifyGameFailedClientRpc();
                        break;
                    }
                }
            }

            EndGame(GameResultState.Fail);
        }

        public void OnGameExited()
        {
            if (_returnToMainMenuStarted || CurrentState == GameResultState.Exit
                || CurrentState == GameResultState.Fail) return;
            CancelClearFlow();

            Debug.Log("[GameFlowManager] 사용자가 메뉴로 이탈합니다.");
            CurrentState = GameResultState.Exit;
            InterruptForMenuExit();
            // Clear가 이미 보고됐더라도 메뉴 이탈은 즉시 처리하되 결과 이벤트는 중복 발행하지 않습니다.
            if (_gameEndedNotified) ReturnToMainMenu();
            else EndGame(GameResultState.Exit);
        }

        private void EndGame(GameResultState result)
        {
            if (_gameEndedNotified) return;
            int generation = _clearGeneration;
            if (result == GameResultState.Clear && !IsClearContextValid(generation))
            {
                CancelClearFlow();
                return;
            }
            _gameEndedNotified = true;
            ReleaseClearInputLock();
            // 여기서 이벤트를 발생시키면 서버로 결과를 전송하는 로직 등이 실행됩니다.
            OnGameEnded?.Invoke(result);
            if (!isActiveAndEnabled) return;

            // 이벤트 송신이 완료된 후 후속 처리
            if (result == GameResultState.Fail)
            {
                if (Scavenger.Network.DedicatedServerBootstrapper.IsDedicatedServer())
                {
                    StartCoroutine(DelayedDedicatedServerShutdownRoutine());
                    return;
                }

                if (MenuToggleController.Instance != null && MenuToggleController.Instance.HasClearResultPanel)
                {
                    MenuToggleController.Instance.PrepareClearResultUI();
                    MenuToggleController.Instance.ShowFailResultUI(BuildStageClearSummary());
                    return;
                }

                ReturnToMainMenu();
                return;
            }

            // Exit 등 클리어/실패가 아니면 즉시 로비로 복귀
            if (result != GameResultState.Clear)
            {
                ReturnToMainMenu();
                return;
            }

            // 이벤트 구독자가 화면을 떠나거나 플레이어를 교체한 경우 후속 UI를 열지 않습니다.
            if (!IsClearContextValid(generation))
            {
                CancelClearFlow(generation);
                return;
            }

            // 2. 서버 응답을 기다립니다. NetworkGameResultSender 이벤트 구독.
            _clearResultSender = Scavenger.Network.NetworkGameResultSender.Instance;
            if (_clearResultSender != null)
            {
                _clearResultSender.OnGameResultReceived -= HandleGameResultReceived;
                _clearResultSender.OnGameResultFailed -= HandleGameResultFailed;
                _clearResultSender.OnGameResultReceived += HandleGameResultReceived;
                _clearResultSender.OnGameResultFailed += HandleGameResultFailed;
            }
            else
            {
                Debug.LogWarning("[GameFlowManager] NetworkGameResultSender 인스턴스가 없어 로컬 데이터로 결과창을 구성합니다.");
            }

            // 3. 결산창 표시 시도 (시네마틱 종료 콜백을 위해)
            if (MenuToggleController.Instance == null)
            {
                Debug.LogWarning("[GameFlowManager] MenuToggleController 인스턴스가 없어 결과창을 띄우지 못했습니다. 바로 로비로 복귀합니다.");
                ReturnToMainMenu();
                return;
            }
            MenuToggleController.Instance.ShowClearResultUI();

            if (_clearResultSender == null)
            {
                HandleGameResultFailed("NetworkGameResultSender missing");
            }
        }

        private void HandleGameResultReceived(Scavenger.Network.DTOs.GameResultResponse response)
        {
            if (!_gameEndedNotified || !IsClearContextValid(_clearGeneration))
            {
                CancelClearFlow();
                return;
            }
            UnsubscribeClearResult();

            // LootInfo 파싱
            List<Scavenger.UI.LootInfo> loots = new List<Scavenger.UI.LootInfo>();
            if (response.AddedItems != null)
            {
                foreach (var item in response.AddedItems)
                {
                    loots.Add(new Scavenger.UI.LootInfo { itemId = item.ItemId, count = item.Amount, isBonus = false });
                }
            }

            // PlayerExpResult 파싱
            Scavenger.UI.PlayerExpResult playerExp = new Scavenger.UI.PlayerExpResult();
            playerExp.oldLevel = response.UserPrevLevel;
            playerExp.newLevel = response.UserCurrentLevel;
            playerExp.oldExp = response.UserPrevExp;
            playerExp.newExp = response.UserCurrentExp;

            var oldLevelData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", playerExp.oldLevel) : null;
            var newLevelData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", playerExp.newLevel) : null;
            playerExp.maxExpForOldLevel = Mathf.Max(1, oldLevelData != null ? oldLevelData.requiredExp : 1);
            playerExp.maxExpForNewLevel = Mathf.Max(1, newLevelData != null ? newLevelData.requiredExp : 1);
            playerExp.addedExp = CalculateAddedExp(playerExp.oldLevel, playerExp.oldExp, playerExp.newLevel, playerExp.newExp);

            // CharExpResult 파싱
            List<Scavenger.UI.CharExpResult> charExpList = new List<Scavenger.UI.CharExpResult>();
            if (response.CharacterExpData != null)
            {
                foreach (var ch in response.CharacterExpData)
                {
                    var charData = DataManager.Instance != null ? DataManager.Instance.GetData<CharData>("Char", ch.CharId) : null;
                    if (charData == null) continue;

                    Scavenger.UI.CharExpResult charExp = new Scavenger.UI.CharExpResult();
                    charExp.charData = charData;
                    charExp.oldLevel = ch.PrevLevel;
                    charExp.newLevel = ch.CurrentLevel;
                    charExp.oldExp = ch.PrevExp;
                    charExp.newExp = ch.CurrentExp;

                    var cOldLevelData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", charExp.oldLevel) : null;
                    var cNewLevelData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", charExp.newLevel) : null;
                    charExp.maxExpForOldLevel = Mathf.Max(1, cOldLevelData != null ? cOldLevelData.requiredExp : 1);
                    charExp.maxExpForNewLevel = Mathf.Max(1, cNewLevelData != null ? cNewLevelData.requiredExp : 1);
                    charExp.addedExp = CalculateAddedExp(charExp.oldLevel, charExp.oldExp, charExp.newLevel, charExp.newExp);

                    charExpList.Add(charExp);
                }
            }

            if (MenuToggleController.Instance != null)
            {
                MenuToggleController.Instance.SetupClearResultData(loots, charExpList, playerExp, BuildStageClearSummary());
            }
            // 응답까지 처리한 뒤에는 플레이어/네트워크 수명 감시도 해제합니다.
            CancelClearFlow();
        }

        private void HandleGameResultFailed(string reason)
        {
            if (!_gameEndedNotified || !IsClearContextValid(_clearGeneration))
            {
                CancelClearFlow();
                return;
            }
            UnsubscribeClearResult();
            Debug.LogWarning($"[GameFlowManager] 결과 수신 실패로 로컬 폴백 결과창을 표시합니다: {reason}");

            List<Scavenger.UI.LootInfo> loots = new List<Scavenger.UI.LootInfo>();
            if (PlayerInventory.Instance != null)
            {
                foreach (var item in PlayerInventory.Instance.GetAllItems())
                {
                    if (item != null && !item.IsEmpty && item.Data != null)
                    {
                        loots.Add(new Scavenger.UI.LootInfo { itemId = item.Data.id, count = item.Quantity, isBonus = false });
                    }
                }
            }

            var userData = UserDataManager.Instance;
            int userLv = userData != null && userData.MyProfile != null ? Mathf.Max(1, userData.MyProfile.level) : 1;
            int userExp = userData != null && userData.MyProfile != null ? Mathf.Max(0, userData.MyProfile.exp) : 0;
            var userLvData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", userLv) : null;
            int userMaxExp = Mathf.Max(1, userLvData != null ? userLvData.requiredExp : 1);

            var playerExp = new Scavenger.UI.PlayerExpResult
            {
                oldLevel = userLv,
                newLevel = userLv,
                oldExp = userExp,
                newExp = userExp,
                maxExpForOldLevel = userMaxExp,
                maxExpForNewLevel = userMaxExp,
                addedExp = 0
            };

            List<Scavenger.UI.CharExpResult> charExpList = new List<Scavenger.UI.CharExpResult>();
            if (DataManager.Instance != null)
            {
                int[] deckIds = userData != null ? userData.SelectedDeck : null;
                if (PlayerController.LocalInstance != null)
                {
                    var localDeck = PlayerController.LocalInstance.GetLocalDeck();
                    deckIds = new[] { localDeck.char1, localDeck.char2, localDeck.char3, localDeck.char4 };
                }

                if (deckIds != null)
                {
                    for (int i = 0; i < deckIds.Length; i++)
                    {
                        if (deckIds[i] <= 0) continue;
                        var cData = DataManager.Instance.GetData<CharData>("Char", deckIds[i]);
                        if (cData == null) continue;
                        var dto = userData != null ? userData.GetCharacter(deckIds[i]) : null;
                        int lv = dto != null ? Mathf.Max(1, dto.level) : 1;
                        int exp = dto != null ? Mathf.Max(0, dto.exp) : 0;
                        var lvData = DataManager.Instance.GetData<LevelData>("Level", lv);
                        int reqExp = Mathf.Max(1, lvData != null ? lvData.requiredExp : 1);

                        charExpList.Add(new Scavenger.UI.CharExpResult
                        {
                            charData = cData,
                            oldLevel = lv,
                            newLevel = lv,
                            oldExp = exp,
                            newExp = exp,
                            maxExpForOldLevel = reqExp,
                            maxExpForNewLevel = reqExp,
                            addedExp = 0
                        });
                    }
                }
            }

            if (MenuToggleController.Instance != null)
            {
                MenuToggleController.Instance.SetupClearResultData(loots, charExpList, playerExp, BuildStageClearSummary());
            }
            CancelClearFlow();
        }

        private Scavenger.UI.StageClearSummary BuildStageClearSummary()
        {
            int killedCount = 0;
            var killedList = MobManager.GetKilledMonsters();
            if (killedList != null)
            {
                for (int i = 0; i < killedList.Count; i++)
                {
                    if (killedList[i] != null && killedList[i].Amount > 0)
                    {
                        killedCount += killedList[i].Amount;
                    }
                }
            }

            return new Scavenger.UI.StageClearSummary
            {
                stageId = Scavenger.Core.SceneTransitionManager.ResolveCurrentStageId(),
                clearTimeSeconds = _finalClearTimeSeconds,
                killedEnemyCount = killedCount
            };
        }

        private static int CalculateAddedExp(int oldLevel, int oldExp, int newLevel, int newExp)
        {
            if (newLevel <= oldLevel)
            {
                return Mathf.Max(0, newExp - oldExp);
            }

            int total = 0;
            for (int lv = oldLevel; lv < newLevel; lv++)
            {
                var lvData = DataManager.Instance != null ? DataManager.Instance.GetData<LevelData>("Level", lv) : null;
                int req = Mathf.Max(1, lvData != null ? lvData.requiredExp : 1);
                total += req;
            }

            return Mathf.Max(0, total - oldExp + newExp);
        }

        private System.Collections.IEnumerator DelayedDedicatedServerShutdownRoutine()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            ReturnToMainMenu();
        }

        private void ReturnToMainMenu()
        {
            if (_returnToMainMenuStarted) return;
            _returnToMainMenuStarted = true;
            CancelClearFlow();
            InterruptForMenuExit();

            // 데디케이티드 서버 환경인 경우 UI가 없으므로 메뉴로 이동하지 않고 서버 프로세스를 정상 종료
            if (Scavenger.Network.DedicatedServerBootstrapper.IsDedicatedServer())
            {
                Debug.Log("[GameFlowManager] 데디케이티드 서버 환경이므로 게임 종료 후 프로세스를 종료합니다.");
                Application.Quit();
                return;
            }

            var uiSystem = FindObjectOfType<Scavenger.UI.UI_SystemActions>();
            if (uiSystem != null)
            {
                uiSystem.DoReturnToMainMenu();
            }
            else
            {
                Debug.LogWarning("[GameFlowManager] UI_SystemActions를 찾을 수 없어 로비로 돌아갈 수 없습니다.");
            }
        }

        private void InterruptForMenuExit()
        {
            if (_menuPresentationInterrupted) return;
            _menuPresentationInterrupted = true;
            var player = PlayerController.LocalInstance;
            if (player != null) player.InterruptPresentation();
        }
    }
}
