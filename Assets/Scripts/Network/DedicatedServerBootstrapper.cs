using System.Linq;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

namespace Scavenger.Network
{
    public class DedicatedServerBootstrapper : MonoBehaviour
    {
        private float _serverStartupTime;
        private bool _isServerStarted = false;
        private bool _hasAnyClientConnected = false;
        private const float EMPTY_SERVER_TIMEOUT = 60f; // 60초 대기
        private const int SERVER_DISCONNECT_TIMEOUT_MS = 30000;
        private ServerMatchWatchdog _matchWatchdog;
        private bool _isQuittingAfterUpload = false;

        public static bool IsDedicatedServer()
        {
            // 유니티 실행 인자에 -server 가 포함되어 있으면 서버로 간주
            string[] args = System.Environment.GetCommandLineArgs();
            return args.Contains("-server");
        }

        private void Awake()
        {
            if (IsDedicatedServer())
            {
                // Headless 환경에서 무제한 FPS로 인한 CPU 100% 점유 방지 (60 FPS 고정)
                Application.targetFrameRate = 60;
                DontDestroyOnLoad(gameObject);
            }
        }

        private void Start()
        {
            if (IsDedicatedServer())
            {
                _serverStartupTime = Time.realtimeSinceStartup;
                StartCoroutine(StartAsServerRoutine());
            }
        }

        private System.Collections.IEnumerator StartAsServerRoutine()
        {
            Debug.Log("[NGO] 초기화 중... 데디케이티드 서버 전용 씬 부팅");
            
            // DataManager가 모두 로드될 때까지 대기 (서버는 로딩씬을 거치지 않으므로 여기서 대기 필수)
            yield return new WaitUntil(() => DataManager.Instance != null && DataManager.Instance.IsDataLoaded);
            Debug.Log("[NGO] DataManager 데이터 비동기 로드 완료 확인.");

            // 포트 및 예상 플레이어 수, 맵 씬 이름, 내부 원장 업로드 설정 파싱
            string[] args = System.Environment.GetCommandLineArgs();
            int port = 7777; // 기본값
            int expectedPlayers = 1;
            string mapSceneName = "Stage001";
            string partyId = string.Empty;
            string internalApiUrl = string.Empty;
            string internalSecret = System.Environment.GetEnvironmentVariable("SCAVENGER_INTERNAL_SECRET") ?? string.Empty;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-port" && args.Length > i + 1)
                {
                    int.TryParse(args[i + 1], out port);
                }
                else if (args[i] == "-expectedPlayers" && args.Length > i + 1)
                {
                    if (int.TryParse(args[i + 1], out int parsedExpected) && parsedExpected >= 1)
                        expectedPlayers = parsedExpected;
                }
                else if (args[i] == "-map" && args.Length > i + 1)
                {
                    if (!string.IsNullOrWhiteSpace(args[i + 1]))
                        mapSceneName = args[i + 1].Trim();
                }
                else if (args[i] == "-scavengerPartyId" && args.Length > i + 1)
                {
                    if (!string.IsNullOrWhiteSpace(args[i + 1]))
                        partyId = args[i + 1].Trim();
                }
                else if (args[i] == "-internalApiUrl" && args.Length > i + 1)
                {
                    if (!string.IsNullOrWhiteSpace(args[i + 1]))
                        internalApiUrl = args[i + 1].Trim();
                }
            }

            Debug.Log($"[NGO] 데디케이티드 서버 모드로 가동합니다. 포트: {port}, 예상 인원: {expectedPlayers}, 맵: {mapSceneName}");

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.SetConnectionData("0.0.0.0", (ushort)port);
                if (transport.DisconnectTimeoutMS <= 0 || transport.DisconnectTimeoutMS > SERVER_DISCONNECT_TIMEOUT_MS)
                {
                    transport.DisconnectTimeoutMS = SERVER_DISCONNECT_TIMEOUT_MS;
                }
            }

            // 서버 구동
            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            NetworkManager.Singleton.ConnectionApprovalCallback = OnConnectionApproval;
            MatchStartCoordinator.ConfigureServerBarrier(expectedPlayers, true);
            SessionLootLedger.Reset();
            SessionLootLedgerUploader.Configure(partyId, internalApiUrl, internalSecret);

            if (NetworkManager.Singleton.StartServer())
            {
                _isServerStarted = true;
                _serverStartupTime = Time.realtimeSinceStartup;
                _matchWatchdog = GetComponent<ServerMatchWatchdog>() ?? gameObject.AddComponent<ServerMatchWatchdog>();
                Debug.Log("[NGO] 전용 서버 구동 성공. InGameScene으로 동기화합니다.");
                
                // NGO가 Addressable 씬(Stage*)을 클라이언트에게 동기화하려다 해시를 찾지 못해 터지는 것을 방지합니다.
                NetworkManager.Singleton.SceneManager.VerifySceneBeforeLoading = (sceneIndex, sceneName, loadSceneMode) =>
                {
                    if (sceneName != null && sceneName.StartsWith("Stage", System.StringComparison.OrdinalIgnoreCase)) return false;
                    return true;
                };
                
                NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += (sceneName, loadSceneMode, clientsCompleted, clientsTimedOut) =>
                {
                    Debug.Log($"[NGO-DEBUG] OnLoadEventCompleted! sceneName: {sceneName}");
                    if (sceneName != null && sceneName.Equals("IngameScene", System.StringComparison.OrdinalIgnoreCase))
                    {
                        Debug.Log($"[NGO-DEBUG] NGO 내부 씬 로드 완료 감지! Addressables를 통해 {mapSceneName}을 로드합니다.");
                        UnityEngine.AddressableAssets.Addressables.LoadSceneAsync(mapSceneName, UnityEngine.SceneManagement.LoadSceneMode.Additive).Completed += handle =>
                        {
                            if (handle.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded)
                            {
                                Debug.Log($"[Bootstrapper] {mapSceneName} 맵 로드 성공! 몬스터/엄폐물 동적 스폰을 시작합니다.");
                                try
                                {
                                    Scavenger.Core.MapSpawner.SpawnMapObjects();
                                }
                                finally
                                {
                                    MatchStartCoordinator.MarkServerMapReady();
                                }
                            }
                            else
                            {
                                Debug.LogError($"[Bootstrapper] {mapSceneName} 맵 로드 실패!");
                                MatchStartCoordinator.MarkServerMapReady();
                            }
                        };
                    }
                };

                NetworkManager.Singleton.SceneManager.LoadScene("IngameScene", UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
            else
            {
                MatchStartCoordinator.Reset();
                SessionLootLedger.Reset();
                SessionLootLedgerUploader.Reset();
                Debug.LogError("[NGO] 서버 구동 실패. 프로세스를 종료합니다.");
                Application.Quit();
            }
        }


        private void OnConnectionApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            if (request.Payload != null && request.Payload.Length > 0)
            {
                try
                {
                    string payloadStr = System.Text.Encoding.UTF8.GetString(request.Payload);
                    Scavenger.Network.UserInfo userInfo = null;
                    
                    // 백엔드 파스칼케이스(PascalCase) 이슈 우회
                    payloadStr = payloadStr
                        .Replace("\"SelectedCharIds\"", "\"selectedCharIds\"")
                        .Replace("\"SelectedCharLevels\"", "\"selectedCharLevels\"")
                        .Replace("\"Id\"", "\"id\"");
                    
                    if (payloadStr.Trim().StartsWith("["))
                    {
                        string wrapped = $"{{\"items\":{payloadStr}}}";
                        var wrapper = JsonUtility.FromJson<Scavenger.Network.UserInfoListWrapper>(wrapped);
                        if (wrapper != null && wrapper.items != null && wrapper.items.Count > 0)
                            userInfo = wrapper.items[0];
                    }
                    else
                    {
                        userInfo = JsonUtility.FromJson<Scavenger.Network.UserInfo>(payloadStr);
                    }

                    if (userInfo != null && userInfo.id > 0)
                    {
                        SessionLootLedger.BindClientUser(request.ClientNetworkId, userInfo.id);
                    }
                    
                    if (userInfo != null && userInfo.selectedCharIds != null && userInfo.selectedCharIds.Count >= 4)
                    {
                        int GetLevel(int idx) =>
                            userInfo.selectedCharLevels != null && idx < userInfo.selectedCharLevels.Count && userInfo.selectedCharLevels[idx] > 0
                                ? userInfo.selectedCharLevels[idx]
                                : 1;

                        var deck = new PlayerController.CharacterDeckData
                        {
                            char1 = userInfo.selectedCharIds[0],
                            char2 = userInfo.selectedCharIds[1],
                            char3 = userInfo.selectedCharIds[2],
                            char4 = userInfo.selectedCharIds[3],
                            lvl1 = GetLevel(0),
                            lvl2 = GetLevel(1),
                            lvl3 = GetLevel(2),
                            lvl4 = GetLevel(3)
                        };
                        PlayerController.PendingClientDecks[request.ClientNetworkId] = deck;
                        
                        // 닉네임 저장 로직 (OffScreenAllySpawner 연동)
                        string playerName = !string.IsNullOrEmpty(userInfo.username) ? userInfo.username : $"Player_{request.ClientNetworkId}";
                        OffScreenAllySpawner.PendingClientNames[request.ClientNetworkId] = playerName;

                        Debug.Log($"[NGO] Connection Approval 성공! ClientID: {request.ClientNetworkId}, UserId: {userInfo.id}, Name: {playerName}, Deck: {deck.char1}(Lv.{deck.lvl1}), {deck.char2}(Lv.{deck.lvl2}), {deck.char3}(Lv.{deck.lvl3}), {deck.char4}(Lv.{deck.lvl4})");
                    }
                    else
                    {
                        Debug.LogWarning($"[NGO] Connection Payload 파싱 실패 (데이터 불충분): {payloadStr}");
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[NGO] Connection Payload 파싱 중 에러: {ex.Message}");
                }
            }
            else
            {
                Debug.LogWarning($"[NGO] 클라이언트가 Connection Payload를 보내지 않았습니다. ClientID: {request.ClientNetworkId}");
            }

            // 테스트 환경이므로 일단 무조건 승인 및 플레이어 오브젝트 생성 허용
            response.Approved = true;
            response.CreatePlayerObject = true;
        }

        private void OnClientConnected(ulong clientId)
        {
            _hasAnyClientConnected = true;
            _matchWatchdog?.RegisterClient(clientId);
            MatchStartCoordinator.HandleClientConnected(clientId);
            Debug.Log($"[NGO] 클라이언트 접속 완료. ClientID: {clientId}");
        }

        private void OnClientDisconnected(ulong clientId)
        {
            _matchWatchdog?.UnregisterClient(clientId);
            MatchStartCoordinator.HandleClientDisconnected(clientId);
            Debug.Log($"[NGO] 클라이언트 연결 해제. ClientID: {clientId}");
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
            }
        }

        private void Update()
        {
            if (!IsDedicatedServer())
                return;

            if (_isServerStarted)
            {
                MatchStartCoordinator.TickServer();
            }

            // 1. 처음 구동 후 60초 동안 아무도 접속하지 않으면 자동 종료
            if (!_hasAnyClientConnected)
            {
                if (Time.realtimeSinceStartup - _serverStartupTime > EMPTY_SERVER_TIMEOUT)
                {
                    Debug.Log("[NGO] 60초 내에 접속한 클라이언트가 없어 데디케이티드 서버를 자동 종료합니다.");
                    Application.Quit();
                    return;
                }
            }
            else
            {
                // 2. 한 명이라도 접속했었는데, 현재 접속자가 0명이 되면 자동 종료
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsIds.Count == 0)
                {
                    if (SessionLootLedgerUploader.IsConfigured && !SessionLootLedgerUploader.HasUploadedForCurrentSession)
                    {
                        if (!_isQuittingAfterUpload)
                        {
                            _isQuittingAfterUpload = true;
                            StartCoroutine(UploadThenQuitRoutine());
                        }
                        return;
                    }

                    Debug.Log("[NGO] 모든 클라이언트가 퇴장하여 데디케이티드 서버를 자동 종료합니다.");
                    Application.Quit();
                    return;
                }
            }

            // 3. 서버가 시작된 이후 NetworkManager가 비정상적으로 리스닝을 중단했거나 셧다운된 경우 자동 종료
            if (_isServerStarted && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening))
            {
                Debug.LogWarning("[NGO] NetworkManager 리스닝이 중단되어 데디케이티드 서버를 종료합니다.");
                Application.Quit();
            }
        }

        private System.Collections.IEnumerator UploadThenQuitRoutine()
        {
            yield return SessionLootLedgerUploader.UploadSnapshotRoutine(2f);
            Debug.Log("[NGO] 모든 클라이언트가 퇴장하여 데디케이티드 서버를 자동 종료합니다.");
            Application.Quit();
        }
    }
}
