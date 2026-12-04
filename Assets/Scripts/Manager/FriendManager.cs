using System;
using System.Collections.Generic;
using UnityEngine;
using Scavenger.Network;
using Scavenger.Network.DTOs;

public class FriendManager : MonoBehaviour
{
    public static FriendManager Instance { get; private set; }
    public static bool HasInstance => Instance != null;

    public int MaxFriends { get; private set; } = 50;
    public int MaxPendingRequests { get; private set; } = 30;
    public IReadOnlyList<FriendEntryDto> Friends => _friends;
    public IReadOnlyList<FriendEntryDto> IncomingRequests => _incomingRequests;
    public IReadOnlyList<FriendEntryDto> OutgoingRequests => _outgoingRequests;
    public int IncomingRequestCount => _incomingRequests.Count;
    public bool HasLoadedOverview { get; private set; }

    public event Action OnOverviewUpdated;

    private readonly List<FriendEntryDto> _friends = new List<FriendEntryDto>();
    private readonly List<FriendEntryDto> _incomingRequests = new List<FriendEntryDto>();
    private readonly List<FriendEntryDto> _outgoingRequests = new List<FriendEntryDto>();
    private readonly HashSet<int> _friendIdSet = new HashSet<int>();

    private int _overviewRequestVersion;
    private NetworkPartyManager _boundPartyManager;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Instance = null;
    }

    public static FriendManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        var existing = FindFirstObjectByType<FriendManager>();
        if (existing != null)
        {
            Instance = existing;
            return Instance;
        }

        var go = new GameObject(nameof(FriendManager));
        Instance = go.AddComponent<FriendManager>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        BindPartyHub();
    }

    private void OnDestroy()
    {
        UnbindPartyHub();
        if (Instance == this) Instance = null;
    }

    public void BindPartyHub()
    {
        var partyManager = NetworkPartyManager.Instance;
        if (partyManager == null) return;
        if (_boundPartyManager == partyManager) return;

        UnbindPartyHub();
        _boundPartyManager = partyManager;
        _boundPartyManager.OnFriendStateChanged += HandleFriendStateChanged;
        _boundPartyManager.OnOnlineUsersUpdated += HandleOnlineUsersUpdated;
    }

    private void UnbindPartyHub()
    {
        if (_boundPartyManager == null) return;
        _boundPartyManager.OnFriendStateChanged -= HandleFriendStateChanged;
        _boundPartyManager.OnOnlineUsersUpdated -= HandleOnlineUsersUpdated;
        _boundPartyManager = null;
    }

    public bool IsFriend(int userId) => userId > 0 && _friendIdSet.Contains(userId);

    public void ClearState()
    {
        _overviewRequestVersion++;
        _friends.Clear();
        _incomingRequests.Clear();
        _outgoingRequests.Clear();
        _friendIdSet.Clear();
        HasLoadedOverview = false;
        OnOverviewUpdated?.Invoke();
    }

    public void RefreshOverview(Action<bool> onComplete = null, bool showLoading = false, bool showErrorToast = false)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onComplete?.Invoke(false);
            return;
        }

        string token = auth.AuthToken;
        int version = ++_overviewRequestVersion;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/friend", "GET", authToken: token);

        NetworkRequestManager.Instance.Send<FriendOverviewResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token || version != _overviewRequestVersion) return;

                ApplyOverview(response);
                OnOverviewUpdated?.Invoke();
                onComplete?.Invoke(true);
            },
            new NetworkRequestOptions
            {
                Name = "FriendOverview",
                ShowLoading = showLoading,
                ShowErrorToast = showErrorToast
            },
            onFailure: _ =>
            {
                if (this != null && version == _overviewRequestVersion)
                {
                    onComplete?.Invoke(false);
                }
            },
            validateResponse: response => response != null);
    }

    public void SearchByUid(
        int targetUid,
        Action<FriendSearchResponse> onSuccess,
        Action<string> onFailure = null,
        bool showLoading = true)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onFailure?.Invoke("로그인이 필요합니다.");
            return;
        }

        if (targetUid <= 0)
        {
            onFailure?.Invoke("올바른 UID를 입력해 주세요.");
            return;
        }

        string token = auth.AuthToken;
        string url = $"{auth.ServerUrl}/api/friend/search?uid={targetUid}";
        var request = NetworkRequestManager.CreateJsonRequest(url, "GET", authToken: token);

        NetworkRequestManager.Instance.Send<FriendSearchResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token) return;
                onSuccess?.Invoke(response);
            },
            new NetworkRequestOptions
            {
                Name = "FriendSearch",
                ShowLoading = showLoading,
                ShowErrorToast = false
            },
            onFailure: error =>
            {
                if (this == null) return;
                string message = GetErrorMessage(error);
                if (onFailure != null) onFailure.Invoke(message);
                else NetworkRequestManager.Instance.ShowToast(message);
            },
            validateResponse: response => response != null);
    }

    public void FetchRecommendations(
        int count = 10,
        Action<List<FriendEntryDto>> onSuccess = null,
        Action<string> onFailure = null,
        bool showLoading = false)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onFailure?.Invoke("로그인이 필요합니다.");
            return;
        }

        string token = auth.AuthToken;
        int clamped = Mathf.Clamp(count, 1, 20);
        string url = $"{auth.ServerUrl}/api/friend/recommendations?count={clamped}";
        var request = NetworkRequestManager.CreateJsonRequest(url, "GET", authToken: token);

        NetworkRequestManager.Instance.Send<FriendRecommendationsResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token) return;
                var list = response != null && response.recommendations != null
                    ? response.recommendations
                    : new List<FriendEntryDto>();
                onSuccess?.Invoke(list);
            },
            new NetworkRequestOptions
            {
                Name = "FriendRecommendations",
                ShowLoading = showLoading,
                ShowErrorToast = false
            },
            onFailure: error =>
            {
                if (this == null) return;
                string message = GetErrorMessage(error);
                if (onFailure != null) onFailure.Invoke(message);
                else NetworkRequestManager.Instance.ShowToast(message);
            },
            validateResponse: response => response != null);
    }

    public void SendFriendRequest(int targetUserId, Action<FriendActionResponse> onSuccess = null, Action<string> onFailure = null)
        => SendFriendAction("request", "SendFriendRequest", targetUserId, onSuccess, onFailure);

    public void AcceptFriendRequest(int targetUserId, Action<FriendActionResponse> onSuccess = null, Action<string> onFailure = null)
        => SendFriendAction("accept", "AcceptFriendRequest", targetUserId, onSuccess, onFailure);

    public void RejectFriendRequest(int targetUserId, Action<FriendActionResponse> onSuccess = null, Action<string> onFailure = null)
        => SendFriendAction("reject", "RejectFriendRequest", targetUserId, onSuccess, onFailure);

    public void CancelFriendRequest(int targetUserId, Action<FriendActionResponse> onSuccess = null, Action<string> onFailure = null)
        => SendFriendAction("cancel", "CancelFriendRequest", targetUserId, onSuccess, onFailure);

    public void RemoveFriend(int targetUserId, Action<FriendActionResponse> onSuccess = null, Action<string> onFailure = null)
        => SendFriendAction("remove", "RemoveFriend", targetUserId, onSuccess, onFailure);

    private void SendFriendAction(
        string endpoint,
        string actionName,
        int targetUserId,
        Action<FriendActionResponse> onSuccess,
        Action<string> onFailure)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onFailure?.Invoke("로그인이 필요합니다.");
            return;
        }

        if (targetUserId <= 0)
        {
            onFailure?.Invoke("유효하지 않은 사용자입니다.");
            return;
        }

        string token = auth.AuthToken;
        string body = JsonUtility.ToJson(new FriendTargetRequest { targetUserId = targetUserId });
        var request = NetworkRequestManager.CreateJsonRequest($"{auth.ServerUrl}/api/friend/{endpoint}", "POST", body, token);

        NetworkRequestManager.Instance.Send<FriendActionResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token) return;
                RefreshOverview(showLoading: false, showErrorToast: false);
                onSuccess?.Invoke(response);
            },
            new NetworkRequestOptions
            {
                Name = actionName,
                DuplicateKey = $"{auth.UserId}:{actionName}:{targetUserId}",
                DuplicatePolicy = DuplicateRequestPolicy.Reject,
                ShowLoading = true,
                ShowErrorToast = false
            },
            onFailure: error =>
            {
                if (this == null) return;
                string message = GetErrorMessage(error);
                if (onFailure != null) onFailure.Invoke(message);
                else NetworkRequestManager.Instance.ShowToast(message);
            },
            validateResponse: response => response != null);
    }

    private void ApplyOverview(FriendOverviewResponse response)
    {
        if (response.maxFriends > 0) MaxFriends = response.maxFriends;
        if (response.maxPendingRequests > 0) MaxPendingRequests = response.maxPendingRequests;

        _friends.Clear();
        if (response.friends != null) _friends.AddRange(response.friends);

        _incomingRequests.Clear();
        if (response.incomingRequests != null) _incomingRequests.AddRange(response.incomingRequests);

        _outgoingRequests.Clear();
        if (response.outgoingRequests != null) _outgoingRequests.AddRange(response.outgoingRequests);

        _friendIdSet.Clear();
        for (int i = 0; i < _friends.Count; i++)
        {
            if (_friends[i] != null && _friends[i].userId > 0)
            {
                _friendIdSet.Add(_friends[i].userId);
            }
        }

        SyncFriendsOnlinePresence();
        HasLoadedOverview = true;
    }

    private void HandleFriendStateChanged(FriendStateChangedDto _)
    {
        RefreshOverview(showLoading: false, showErrorToast: false);
    }

    private void HandleOnlineUsersUpdated()
    {
        if (!HasLoadedOverview) return;
        SyncFriendsOnlinePresence();
        OnOverviewUpdated?.Invoke();
    }

    private void SyncFriendsOnlinePresence()
    {
        var partyManager = NetworkPartyManager.Instance;
        if (partyManager == null || !partyManager.IsConnected) return;

        var onlineMap = new Dictionary<int, UserInfo>();
        var onlineUsers = partyManager.OnlineUsers;
        if (onlineUsers != null)
        {
            for (int i = 0; i < onlineUsers.Count; i++)
            {
                var u = onlineUsers[i];
                if (u != null && u.id > 0)
                {
                    onlineMap[u.id] = u;
                }
            }
        }

        for (int i = 0; i < _friends.Count; i++)
        {
            var friend = _friends[i];
            if (friend == null) continue;

            if (onlineMap.TryGetValue(friend.userId, out var online))
            {
                friend.isOnline = true;
                friend.inParty = !string.IsNullOrEmpty(online.partyId);
                if (!string.IsNullOrEmpty(online.username)) friend.username = online.username;
                if (online.level > 0) friend.level = online.level;
                if (online.profileIconId > 0) friend.profileIconId = online.profileIconId;
            }
            else
            {
                friend.isOnline = false;
                friend.inParty = false;
            }
        }
    }

    public static string GetErrorMessage(NetworkError error)
    {
        if (error.Kind == NetworkErrorKind.Connection || error.Kind == NetworkErrorKind.Timeout
            || error.HttpStatusCode == 401 || error.HttpStatusCode == 403)
        {
            return error.DefaultMessage;
        }

        var code = (FriendErrorCode)(error.ServerCode ?? 0);
        switch (code)
        {
            case FriendErrorCode.InvalidToken:
                return "인증이 만료되었습니다. 다시 로그인해 주세요.";
            case FriendErrorCode.InvalidUserId:
                return "유효하지 않은 사용자 UID입니다.";
            case FriendErrorCode.UserNotFound:
                return "해당 UID의 사용자를 찾을 수 없습니다.";
            case FriendErrorCode.CannotTargetSelf:
                return "자기 자신에게는 요청할 수 없습니다.";
            case FriendErrorCode.AlreadyFriends:
                return "이미 친구로 등록된 사용자입니다.";
            case FriendErrorCode.RequestAlreadySent:
                return "이미 친구 요청을 보냈습니다.";
            case FriendErrorCode.RequestNotFound:
                return "친구 요청을 찾을 수 없습니다.";
            case FriendErrorCode.FriendshipNotFound:
                return "친구 관계를 찾을 수 없습니다.";
            case FriendErrorCode.FriendLimitReached:
                return "친구 수가 최대 한도에 도달했습니다.";
            case FriendErrorCode.TargetFriendLimitReached:
                return "상대방의 친구 수가 최대 한도에 도달했습니다.";
            case FriendErrorCode.PendingRequestLimitReached:
                return "대기 중인 친구 요청 한도에 도달했습니다.";
            case FriendErrorCode.TargetPendingRequestLimitReached:
                return "상대방의 대기 중인 친구 요청 한도에 도달했습니다.";
            default:
                return !string.IsNullOrEmpty(error.DefaultMessage)
                    ? error.DefaultMessage
                    : "친구 요청 처리 중 오류가 발생했습니다.";
        }
    }
}
