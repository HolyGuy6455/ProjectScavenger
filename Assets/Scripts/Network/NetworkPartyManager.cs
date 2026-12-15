using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR.Client;
using Scavenger.Network.DTOs;
using UnityEngine;

namespace Scavenger.Network
{
    [Serializable]
    public class UserInfo
    {
        public int id;
        public string connectionId;
        public string username;
        public int level = 1;
        public int profileIconId = 1;
        public string partyId;
        public bool isReady;
        public List<int> selectedCharIds;
        public List<int> selectedCharLevels;
    }

    [System.Serializable]
    public class UserInfoListWrapper
    {
        public List<UserInfo> items;
    }

    public class NetworkPartyManager : MonoBehaviour
    {
        public static NetworkPartyManager Instance { get; private set; }
        public static bool HasInstance => Instance != null;

        private HubConnection _hubConnection;
        private CancellationTokenSource _connectCts;
        private bool _isConnecting;
        private bool _isIntentionalDisconnect;
        private bool _isQuitting;

        public List<UserInfo> OnlineUsers { get; private set; } = new List<UserInfo>();
        public List<UserInfo> PartyMembers { get; private set; } = new List<UserInfo>();
        public string CurrentMatchId { get; private set; }

        public bool IsConnected => _hubConnection != null && _hubConnection.State == HubConnectionState.Connected;
        public bool IsMultiplay => PartyMembers != null && PartyMembers.Count > 0;

        public event Action OnOnlineUsersUpdated;
        public event Action OnPartyMembersUpdated;
        public event Action<string, int, string, string> OnGameStartBroadcasted;
        public event Action<string> OnHostGameStartBroadcasted;
        public event Action<PartyInviteDto> OnPartyInviteReceived;
        public event Action<PartyInviteAcceptedDto> OnPartyInviteAccepted;
        public event Action<PartyInviteDeclinedDto> OnPartyInviteDeclined;
        public event Action<FriendStateChangedDto> OnFriendStateChanged;
        public event Action<Exception> OnHubClosed;
        public event Action OnPartyLostByDisconnect;
        public event Action<MatchStartRejectedDto> OnMatchStartRejected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        public static NetworkPartyManager EnsureInstance()
        {
            if (Instance != null) return Instance;

            var existing = FindFirstObjectByType<NetworkPartyManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            var partySessionObj = new GameObject("PartySession");
            Instance = partySessionObj.AddComponent<NetworkPartyManager>();
            return Instance;
        }

        public static bool IsLocalUser(UserInfo user)
        {
            if (user == null || NetworkAuthManager.Instance == null) return false;
            int myUserId = NetworkAuthManager.Instance.UserId;
            if (user.id > 0 && myUserId > 0) return user.id == myUserId;
            return !string.IsNullOrEmpty(user.username) && user.username == NetworkAuthManager.Instance.Username;
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            if (FriendManager.HasInstance)
            {
                FriendManager.Instance.BindPartyHub();
            }
        }

        private void OnApplicationQuit()
        {
            ShutdownConnectionForQuit();
        }

        private void OnDestroy()
        {
            ShutdownConnectionForQuit();

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ShutdownConnectionForQuit()
        {
            _isQuitting = true;
            _isIntentionalDisconnect = true;
            CancelAndDisposeConnectCts();

            var conn = _hubConnection;
            _hubConnection = null;
            if (conn != null)
            {
                _ = DisposeConnectionQuietlyAsync(conn);
            }
        }

        private void CancelAndDisposeConnectCts()
        {
            var cts = Interlocked.Exchange(ref _connectCts, null);
            if (cts == null) return;
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            cts.Dispose();
        }

        private static async Task DisposeConnectionQuietlyAsync(HubConnection conn)
        {
            try
            {
                using var cts = new CancellationTokenSource(400);
                await conn.StopAsync(cts.Token).ConfigureAwait(false);
            }
            catch
            {
            }

            try
            {
                await conn.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
            }
        }

        public void ClearCurrentMatchId()
        {
            CurrentMatchId = null;
        }

        public async void Connect()
        {
            await ConnectInternalAsync();
        }

        public async Task<bool> ReconnectAsync()
        {
            if (IsConnected) return true;

            if (_hubConnection != null && _hubConnection.State == HubConnectionState.Disconnected)
            {
                try
                {
                    await _hubConnection.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Party] 기존 HubConnection 정리 중 경고: {ex.Message}");
                }
                _hubConnection = null;
            }

            return await ConnectInternalAsync();
        }

        private async Task<bool> ConnectInternalAsync()
        {
            if (_isQuitting) return false;

            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                Debug.Log("[Party] 인증 토큰이 없어 파티 허브 연결을 건너뜁니다.");
                return false;
            }

            if (_isConnecting)
            {
                Debug.Log("[Party] 이미 연결 중입니다.");
                return false;
            }

            if (_hubConnection != null && _hubConnection.State != HubConnectionState.Disconnected)
            {
                return _hubConnection.State == HubConnectionState.Connected;
            }

            _isConnecting = true;
            _isIntentionalDisconnect = false;
            string url = auth.ServerUrl + "/partyHub";

            _hubConnection = new HubConnectionBuilder()
                .WithUrl(url, options =>
                {
                    options.AccessTokenProvider = () => Task.FromResult(NetworkAuthManager.Instance != null ? NetworkAuthManager.Instance.AuthToken : string.Empty);
                })
                .WithAutomaticReconnect()
                .Build();

            RegisterHubHandlers(_hubConnection);

            var localCts = new CancellationTokenSource();
            var previousCts = Interlocked.Exchange(ref _connectCts, localCts);
            if (previousCts != null)
            {
                try { previousCts.Cancel(); } catch (ObjectDisposedException) { }
                previousCts.Dispose();
            }

            try
            {
                Debug.Log($"[Party] 파티 허브({url})에 연결 시도 중...");
                await _hubConnection.StartAsync(localCts.Token);
                Debug.Log("[Party] 파티 허브(서버)에 연결 성공!");

                if (FriendManager.HasInstance)
                {
                    FriendManager.Instance.BindPartyHub();
                    FriendManager.Instance.RefreshOverview(showLoading: false, showErrorToast: false);
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                if (!_isQuitting && !_isIntentionalDisconnect)
                {
                    Debug.Log("[Party] 파티 허브 연결 시도가 취소되었습니다.");
                }
                return false;
            }
            catch (Exception ex)
            {
                if (!_isQuitting)
                {
                    Debug.LogError($"[Party] 파티 허브 연결 실패!!! 상세 에러: {ex}");
                }
                return false;
            }
            finally
            {
                if (ReferenceEquals(Interlocked.CompareExchange(ref _connectCts, null, localCts), localCts))
                {
                    localCts.Dispose();
                }
                _isConnecting = false;
            }
        }

        private void RegisterHubHandlers(HubConnection connection)
        {
            connection.Reconnected += _ =>
            {
                if (_isQuitting) return Task.CompletedTask;
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    if (_isQuitting || this == null) return;
                    if (PartyMembers.Count > 0)
                    {
                        PartyMembers.Clear();
                        OnPartyMembersUpdated?.Invoke();
                        OnPartyLostByDisconnect?.Invoke();
                    }

                    if (FriendManager.HasInstance)
                    {
                        FriendManager.Instance.RefreshOverview(showLoading: false, showErrorToast: false);
                    }
                });
                return Task.CompletedTask;
            };

            connection.Closed += ex =>
            {
                if (_isQuitting) return Task.CompletedTask;
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    if (_isQuitting || _isIntentionalDisconnect || this == null) return;

                    if (PartyMembers.Count > 0)
                    {
                        PartyMembers.Clear();
                        OnPartyMembersUpdated?.Invoke();
                    }

                    OnHubClosed?.Invoke(ex);
                });
                return Task.CompletedTask;
            };

            connection.On<object>("OnActiveMatchAssigned", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var assigned = ParseJsonObject<ActiveMatchAssignedDto>(rawData, "OnActiveMatchAssigned");
                    if (assigned != null && !string.IsNullOrEmpty(assigned.matchId))
                    {
                        CurrentMatchId = assigned.matchId;
                    }
                });
            });

            connection.On<object>("OnMatchStartRejected", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var rejected = ParseJsonObject<MatchStartRejectedDto>(rawData, "OnMatchStartRejected");
                    if (rejected != null)
                    {
                        OnMatchStartRejected?.Invoke(rejected);
                    }
                });
            });

            connection.On<object>("UpdateOnlineUsers", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    try
                    {
                        string rawString = rawData?.ToString();
                        string wrappedJson = $"{{\"items\":{rawString}}}";
                        var wrapper = JsonUtility.FromJson<UserInfoListWrapper>(wrappedJson);
                        OnlineUsers = wrapper?.items ?? new List<UserInfo>();
                        OnOnlineUsersUpdated?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[Party] 온라인 친구 파싱 에러: {ex.Message}");
                    }
                });
            });

            connection.On<object>("UpdatePartyMembers", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    try
                    {
                        string rawString = rawData?.ToString();
                        string wrappedJson = $"{{\"items\":{rawString}}}";
                        var wrapper = JsonUtility.FromJson<UserInfoListWrapper>(wrappedJson);
                        PartyMembers = wrapper?.items ?? new List<UserInfo>();
                        OnPartyMembersUpdated?.Invoke();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[Party] 파티 멤버 파싱 에러: {ex.Message}");
                    }
                });
            });

            connection.On<string, int, string, string>("OnGameStart", (ip, port, matchToken, mapSceneName) =>
            {
                UnityMainThreadDispatcher.Enqueue(() => OnGameStartBroadcasted?.Invoke(ip, port, matchToken, mapSceneName));
            });

            connection.On<string>("OnHostGameStart", matchToken =>
            {
                UnityMainThreadDispatcher.Enqueue(() => OnHostGameStartBroadcasted?.Invoke(matchToken));
            });

            connection.On<object>("OnPartyInviteReceived", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var invite = ParseJsonObject<PartyInviteDto>(rawData, "OnPartyInviteReceived");
                    if (invite != null && !string.IsNullOrEmpty(invite.inviteId))
                    {
                        OnPartyInviteReceived?.Invoke(invite);
                    }
                });
            });

            connection.On<object>("OnPartyInviteAccepted", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var accepted = ParseJsonObject<PartyInviteAcceptedDto>(rawData, "OnPartyInviteAccepted");
                    if (accepted != null)
                    {
                        OnPartyInviteAccepted?.Invoke(accepted);
                    }
                });
            });

            connection.On<object>("OnPartyInviteDeclined", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var declined = ParseJsonObject<PartyInviteDeclinedDto>(rawData, "OnPartyInviteDeclined");
                    if (declined != null)
                    {
                        OnPartyInviteDeclined?.Invoke(declined);
                    }
                });
            });

            connection.On<object>("OnFriendStateChanged", rawData =>
            {
                UnityMainThreadDispatcher.Enqueue(() =>
                {
                    var changed = ParseJsonObject<FriendStateChangedDto>(rawData, "OnFriendStateChanged");
                    if (changed != null)
                    {
                        OnFriendStateChanged?.Invoke(changed);
                    }
                });
            });
        }

        private static T ParseJsonObject<T>(object rawData, string label) where T : class
        {
            if (rawData == null) return null;
            try
            {
                string rawString = rawData.ToString();
                if (string.IsNullOrEmpty(rawString)) return null;
                return JsonUtility.FromJson<T>(rawString);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Party] {label} JSON 파싱 에러: {ex.Message}");
                return null;
            }
        }

        public async void InviteToParty(
            int targetUserId,
            int stageId = 1,
            int stageType = 0,
            Action<PartyInviteResultDto> onResult = null)
        {
            if (!IsConnected)
            {
                onResult?.Invoke(new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.NotConnected,
                    message = "파티 서버에 연결되어 있지 않습니다.",
                    targetUserId = targetUserId
                });
                return;
            }

            try
            {
                object rawResult = await _hubConnection.InvokeAsync<object>("InviteToParty", targetUserId, stageId, stageType);
                var result = ParseJsonObject<PartyInviteResultDto>(rawResult, "InviteToParty") ?? new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.None,
                    message = "초대 응답을 처리하지 못했습니다.",
                    targetUserId = targetUserId
                };
                onResult?.Invoke(result);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Party] 초대 실패: {ex.Message}");
                onResult?.Invoke(new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.None,
                    message = "파티 초대 전송 중 오류가 발생했습니다.",
                    targetUserId = targetUserId
                });
            }
        }

        public async void RespondPartyInvite(string inviteId, bool accept, Action<PartyInviteResultDto> onResult = null)
        {
            if (!IsConnected)
            {
                onResult?.Invoke(new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.NotConnected,
                    message = "파티 서버에 연결되어 있지 않습니다.",
                    inviteId = inviteId
                });
                return;
            }

            try
            {
                object rawResult = await _hubConnection.InvokeAsync<object>("RespondPartyInvite", inviteId, accept);
                var result = ParseJsonObject<PartyInviteResultDto>(rawResult, "RespondPartyInvite") ?? new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.None,
                    message = "초대 응답을 처리하지 못했습니다.",
                    inviteId = inviteId
                };
                onResult?.Invoke(result);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Party] 초대 응답 실패: {ex.Message}");
                onResult?.Invoke(new PartyInviteResultDto
                {
                    success = false,
                    errorCode = PartyInviteErrorCode.None,
                    message = "초대 응답 처리 중 오류가 발생했습니다.",
                    inviteId = inviteId
                });
            }
        }

        // 파티원이 레디 버튼을 누를 때 호출하는 함수
        public async void SendReadyState(bool isReady, int stageId = 0)
        {
            if (_hubConnection != null && _hubConnection.State == HubConnectionState.Connected)
            {
                try
                {
                    if (stageId > 0)
                    {
                        await _hubConnection.InvokeAsync("SetReadyWithStage", isReady, stageId);
                    }
                    else
                    {
                        await _hubConnection.InvokeAsync("SetReady", isReady);
                    }
                    Debug.Log($"[Party] 레디 상태 전송 완료: {isReady}");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Party] 레디 상태 전송 실패: {ex.Message}");
                }
            }
        }

        // 파티를 떠날 때 호출하는 함수 (Hub 연결은 유지하고 현재 파티에서만 탈퇴)
        public async Task LeavePartyAsync()
        {
            if (_hubConnection != null && _hubConnection.State == HubConnectionState.Connected)
            {
                try
                {
                    await _hubConnection.InvokeAsync("LeaveParty");
                    Debug.Log("[Party] 파티 떠나기 요청 완료");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Party] 파티 떠나기 실패: {ex.Message}");
                }
            }

            if (this != null && PartyMembers.Count > 0)
            {
                PartyMembers.Clear();
                OnPartyMembersUpdated?.Invoke();
            }
        }

        // 로그아웃/계정 초기화 등에서 모든 상태를 정리하고 Hub 연결 및 객체를 종료하는 함수
        public async void LeavePartyAndDestroy()
        {
            _isIntentionalDisconnect = true;
            await LeavePartyAsync();

            // await 도중 오브젝트가 파괴되었는지 검사 (Unity C++ 객체 소멸 확인)
            if (this == null) return;

            var conn = _hubConnection;
            _hubConnection = null;
            if (conn != null)
            {
                try
                {
                    await conn.StopAsync();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Party] 허브 연결 종료 중 경고: {ex.Message}");
                }

                try
                {
                    await conn.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Party] 허브 리소스 해제 중 경고: {ex.Message}");
                }
            }

            if (this == null) return;

            OnlineUsers.Clear();
            PartyMembers.Clear();

            if (Instance == this)
            {
                Instance = null;
            }

            if (gameObject != null)
            {
                Destroy(gameObject);
            }
        }

        public static string GetInviteErrorMessage(PartyInviteResultDto result)
        {
            if (result == null) return "파티 초대 처리에 실패했습니다.";

            switch (result.errorCode)
            {
                case PartyInviteErrorCode.NotConnected:
                    return "파티 서버에 연결되어 있지 않습니다.";
                case PartyInviteErrorCode.InvalidTarget:
                    return "초대할 수 없는 대상입니다.";
                case PartyInviteErrorCode.NotFriends:
                    return "친구만 파티에 초대할 수 있습니다.";
                case PartyInviteErrorCode.TargetOffline:
                    return "친구가 현재 오프라인 상태입니다.";
                case PartyInviteErrorCode.TargetAlreadyInParty:
                    return "친구가 이미 다른 파티에 참여 중입니다.";
                case PartyInviteErrorCode.PartyFull:
                    return "파티 정원(4명)이 가득 찼습니다.";
                case PartyInviteErrorCode.AlreadyInvited:
                    return "이미 파티 초대를 보냈습니다.";
                case PartyInviteErrorCode.InviteNotFound:
                    return "초대 정보를 찾을 수 없습니다.";
                case PartyInviteErrorCode.InviteExpired:
                    return "파티 초대가 만료되었습니다.";
                case PartyInviteErrorCode.InviterUnavailable:
                    return "초대한 플레이어를 찾을 수 없습니다.";
                case PartyInviteErrorCode.AlreadyInParty:
                    return "이미 다른 파티에 참여 중입니다.";
                case PartyInviteErrorCode.TargetInMatch:
                    return "상대방이 현재 멀티플레이 미션을 진행 중입니다.";
                case PartyInviteErrorCode.CallerInMatch:
                    return "진행 중인 멀티플레이 매치가 있어 파티 기능을 이용할 수 없습니다.";
                default:
                    return !string.IsNullOrEmpty(result.message)
                        ? result.message
                        : "파티 초대 처리에 실패했습니다.";
            }
        }

        // 진행 중(또는 비정상 종료된) 싱글플레이 미션 락을 포기합니다.
        public async Task<bool> AbandonActiveSingleMatchAsync()
        {
            if (_hubConnection == null || _hubConnection.State != HubConnectionState.Connected)
            {
                return false;
            }

            try
            {
                return await _hubConnection.InvokeAsync<bool>("AbandonActiveSingleMatch");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Party] 진행 중 싱글 미션 포기 요청 실패: {ex.Message}");
                return false;
            }
        }

        // 서버에 저장된 덱 정보를 다시 읽어와 파티에 반영하도록 요청하는 함수
        public async void RefreshDeck()
        {
            if (_hubConnection != null && _hubConnection.State == HubConnectionState.Connected)
            {
                try
                {
                    await _hubConnection.InvokeAsync("RefreshDeck");
                    Debug.Log($"[Party] 덱 갱신 요청 완료");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Party] 캐릭터 선택 전송 실패: {ex.Message}");
                }
            }
        }
    }
}
