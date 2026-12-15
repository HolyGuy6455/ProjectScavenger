using System;
using System.Collections.Generic;
using UnityEngine;
using Scavenger.Network;
using Scavenger.Network.DTOs;

namespace Scavenger.UI
{
    [RequireComponent(typeof(FriendPanelView))]
    public class FriendPanel : MonoBehaviour, IOutGameRefreshable
    {
        [SerializeField] private FriendPanelView view;

        private readonly List<FriendEntryDto> _recommendations = new List<FriendEntryDto>();
        private FriendSearchResponse _lastSearchResponse;
        private bool _eventsSubscribed;

        public void BindView(FriendPanelView targetView)
        {
            view = targetView;
        }

        private void Awake()
        {
            if (view == null)
            {
                view = GetComponent<FriendPanelView>();
            }
        }

        private void OnEnable()
        {
            if (view == null)
            {
                view = GetComponent<FriendPanelView>();
            }

            // 에디터 프리뷰 씬(FriendPreview.unity)에서는 Mock 드라이버가 뷰를 제어하도록 둡니다.
            if (!IsAuthenticated())
            {
                return;
            }

            SubscribeEvents();

            int myUid = NetworkAuthManager.Instance != null ? NetworkAuthManager.Instance.UserId : 0;
            view.SetMyUid(myUid);

            _lastSearchResponse = null;
            view.ClearSearchResult();

            var partyManager = NetworkPartyManager.EnsureInstance();
            if (!partyManager.IsConnected)
            {
                partyManager.Connect();
            }

            var friendManager = FriendManager.EnsureInstance();
            friendManager.BindPartyHub();

            RenderFromManager();

            friendManager.RefreshOverview(
                onComplete: _ =>
                {
                    if (this == null || !isActiveAndEnabled) return;
                    if (view.ActiveTab == FriendTabType.Add && _recommendations.Count == 0)
                    {
                        FetchRecommendations(showLoading: false);
                    }
                },
                showLoading: !friendManager.HasLoadedOverview,
                showErrorToast: true);
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        public void RefreshOutGameUI()
        {
            if (!IsAuthenticated()) return;

            var friendManager = FriendManager.Instance;
            if (friendManager != null)
            {
                friendManager.RefreshOverview(showLoading: false, showErrorToast: false);
            }
        }

        private static bool IsAuthenticated()
        {
            return NetworkAuthManager.Instance != null && !string.IsNullOrEmpty(NetworkAuthManager.Instance.AuthToken);
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed) return;

            if (view != null)
            {
                view.OnTabChanged += HandleTabChanged;
                view.OnCopyMyUidClicked += HandleCopyMyUidClicked;
                view.OnRefreshFriendsClicked += HandleRefreshOverviewClicked;
                view.OnRefreshRequestsClicked += HandleRefreshOverviewClicked;
                view.OnSearchUidSubmitted += HandleSearchUidSubmitted;
                view.OnClearSearchClicked += HandleClearSearchClicked;
                view.OnRefreshRecommendationsClicked += HandleRefreshRecommendationsClicked;
                view.OnProfileClicked += HandleProfileClicked;
                view.OnRemoveFriendClicked += HandleRemoveFriendClicked;
                view.OnAcceptRequestClicked += HandleAcceptRequestClicked;
                view.OnRejectRequestClicked += HandleRejectRequestClicked;
                view.OnCancelRequestClicked += HandleCancelRequestClicked;
                view.OnSendRequestClicked += HandleSendRequestClicked;
            }

            var friendManager = FriendManager.EnsureInstance();
            friendManager.OnOverviewUpdated += HandleOverviewUpdated;
            LocalizationManager.OnLanguageChanged += HandleOverviewUpdated;

            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed) return;

            if (view != null)
            {
                view.OnTabChanged -= HandleTabChanged;
                view.OnCopyMyUidClicked -= HandleCopyMyUidClicked;
                view.OnRefreshFriendsClicked -= HandleRefreshOverviewClicked;
                view.OnRefreshRequestsClicked -= HandleRefreshOverviewClicked;
                view.OnSearchUidSubmitted -= HandleSearchUidSubmitted;
                view.OnClearSearchClicked -= HandleClearSearchClicked;
                view.OnRefreshRecommendationsClicked -= HandleRefreshRecommendationsClicked;
                view.OnProfileClicked -= HandleProfileClicked;
                view.OnRemoveFriendClicked -= HandleRemoveFriendClicked;
                view.OnAcceptRequestClicked -= HandleAcceptRequestClicked;
                view.OnRejectRequestClicked -= HandleRejectRequestClicked;
                view.OnCancelRequestClicked -= HandleCancelRequestClicked;
                view.OnSendRequestClicked -= HandleSendRequestClicked;
            }

            if (FriendManager.HasInstance)
            {
                FriendManager.Instance.OnOverviewUpdated -= HandleOverviewUpdated;
            }
            LocalizationManager.OnLanguageChanged -= HandleOverviewUpdated;

            _eventsSubscribed = false;
        }

        private void HandleOverviewUpdated()
        {
            if (!isActiveAndEnabled) return;
            RenderFromManager();
        }

        private void RenderFromManager()
        {
            if (view == null || !FriendManager.HasInstance) return;

            var fm = FriendManager.Instance;

            var friendCards = new List<FriendCardViewModel>(fm.Friends.Count);
            for (int i = 0; i < fm.Friends.Count; i++)
            {
                var dto = fm.Friends[i];
                if (dto != null)
                {
                    friendCards.Add(ToCardViewModel(dto, FriendCardMode.Friend));
                }
            }
            view.RenderFriends(friendCards, fm.MaxFriends);

            var incomingCards = new List<FriendCardViewModel>(fm.IncomingRequests.Count);
            for (int i = 0; i < fm.IncomingRequests.Count; i++)
            {
                var dto = fm.IncomingRequests[i];
                if (dto != null)
                {
                    incomingCards.Add(ToCardViewModel(dto, FriendCardMode.IncomingRequest));
                }
            }

            var outgoingCards = new List<FriendCardViewModel>(fm.OutgoingRequests.Count);
            for (int i = 0; i < fm.OutgoingRequests.Count; i++)
            {
                var dto = fm.OutgoingRequests[i];
                if (dto != null)
                {
                    outgoingCards.Add(ToCardViewModel(dto, FriendCardMode.OutgoingRequest));
                }
            }

            view.RenderRequests(incomingCards, outgoingCards, fm.MaxPendingRequests);
            RenderRecommendationsList();
            ReapplyLastSearchResult();
        }

        private void HandleTabChanged(FriendTabType tab)
        {
            if (tab == FriendTabType.Add && _recommendations.Count == 0)
            {
                FetchRecommendations(showLoading: false);
            }
        }

        private void HandleCopyMyUidClicked()
        {
            int myUid = NetworkAuthManager.Instance != null ? NetworkAuthManager.Instance.UserId : 0;
            if (myUid <= 0) return;

            GUIUtility.systemCopyBuffer = myUid.ToString();
            ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_UID_COPIED", myUid));
        }

        private void HandleRefreshOverviewClicked()
        {
            FriendManager.Instance?.RefreshOverview(showLoading: true, showErrorToast: true);
        }

        private void HandleSearchUidSubmitted(string rawUid)
        {
            string trimmed = rawUid != null ? rawUid.Trim() : string.Empty;
            if (string.IsNullOrEmpty(trimmed))
            {
                _lastSearchResponse = null;
                view.ClearSearchResult();
                return;
            }

            if (!int.TryParse(trimmed, out int targetUid) || targetUid <= 0)
            {
                _lastSearchResponse = null;
                view.SetSearchNotFound(LocalizationManager.Get("UI_FRIEND_SEARCH_INVALID_UID"));
                return;
            }

            FriendManager.EnsureInstance().SearchByUid(
                targetUid,
                response =>
                {
                    if (this == null || view == null) return;

                    if (response == null || !response.found || response.user == null || response.user.userId <= 0)
                    {
                        _lastSearchResponse = null;
                        view.SetSearchNotFound(LocalizationManager.Get("UI_FRIEND_SEARCH_NOT_FOUND"));
                        return;
                    }

                    _lastSearchResponse = response;
                    FriendCardMode mode = ToCardMode(response.relationStatus);
                    view.SetSearchResult(ToCardViewModel(response.user, mode));
                },
                errorMessage =>
                {
                    if (this == null || view == null) return;
                    _lastSearchResponse = null;
                    view.SetSearchNotFound(errorMessage);
                },
                showLoading: true);
        }

        private void HandleClearSearchClicked()
        {
            _lastSearchResponse = null;
            view.ClearSearchResult();
        }

        private void HandleRefreshRecommendationsClicked()
        {
            FetchRecommendations(showLoading: true);
        }

        private void FetchRecommendations(bool showLoading)
        {
            FriendManager.EnsureInstance().FetchRecommendations(
                10,
                list =>
                {
                    if (this == null || view == null) return;
                    _recommendations.Clear();
                    if (list != null) _recommendations.AddRange(list);
                    RenderRecommendationsList();
                },
                errorMessage => ShowToast(errorMessage),
                showLoading: showLoading);
        }

        private void RenderRecommendationsList()
        {
            if (view == null) return;

            var cards = new List<FriendCardViewModel>(_recommendations.Count);
            for (int i = 0; i < _recommendations.Count; i++)
            {
                var dto = _recommendations[i];
                if (dto == null || dto.userId <= 0) continue;

                FriendCardMode mode = ResolveCurrentMode(dto.userId, FriendCardMode.Addable);
                cards.Add(ToCardViewModel(dto, mode));
            }
            view.RenderRecommendations(cards);
        }

        private void ReapplyLastSearchResult()
        {
            if (view == null || _lastSearchResponse == null || !_lastSearchResponse.found || _lastSearchResponse.user == null)
            {
                return;
            }

            var user = _lastSearchResponse.user;
            if (user.userId <= 0) return;

            FriendCardMode fallback = ToCardMode(_lastSearchResponse.relationStatus);
            FriendCardMode resolved = ResolveCurrentMode(user.userId, fallback == FriendCardMode.Self ? FriendCardMode.Self : FriendCardMode.Addable);
            view.SetSearchResult(ToCardViewModel(user, resolved));
        }

        private void HandleProfileClicked(int userId)
        {
            if (userId <= 0) return;
            OutGameUIManager.Instance?.OpenUserProfile(userId);
        }

        private void HandleRemoveFriendClicked(int userId)
        {
            if (userId <= 0) return;

            string displayName = FindDisplayName(userId);
            string description = string.IsNullOrEmpty(displayName)
                ? LocalizationManager.Get("UI_FRIEND_DELETE_CONFIRM_MSG_GENERIC")
                : LocalizationManager.Get("UI_FRIEND_DELETE_CONFIRM_MSG_NAMED", displayName);

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ShowDefaultConfirmPopup(
                    description,
                    () => ExecuteRemoveFriend(userId),
                    description: LocalizationManager.Get("UI_FRIEND_DELETE_CONFIRM_TITLE"),
                    confirmLabel: LocalizationManager.Get("UI_COMMON_DELETE"),
                    cancelLabel: LocalizationManager.Get("UI_COMMON_CANCEL"));
            }
            else
            {
                ExecuteRemoveFriend(userId);
            }
        }

        private void ExecuteRemoveFriend(int userId)
        {
            FriendManager.EnsureInstance().RemoveFriend(
                userId,
                _ => ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_DELETED")),
                ShowToast);
        }

        private void HandleAcceptRequestClicked(int userId)
        {
            FriendManager.EnsureInstance().AcceptFriendRequest(
                userId,
                _ =>
                {
                    UpdateCachedSearchMode(userId, FriendRelationStatus.Friend);
                    ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_ACCEPTED"));
                },
                ShowToast);
        }

        private void HandleRejectRequestClicked(int userId)
        {
            FriendManager.EnsureInstance().RejectFriendRequest(
                userId,
                _ =>
                {
                    UpdateCachedSearchMode(userId, FriendRelationStatus.None);
                    ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_DECLINED"));
                },
                ShowToast);
        }

        private void HandleCancelRequestClicked(int userId)
        {
            FriendManager.EnsureInstance().CancelFriendRequest(
                userId,
                _ =>
                {
                    UpdateCachedSearchMode(userId, FriendRelationStatus.None);
                    ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_CANCELED"));
                },
                ShowToast);
        }

        private void HandleSendRequestClicked(int userId)
        {
            FriendManager.EnsureInstance().SendFriendRequest(
                userId,
                res =>
                {
                    if (res != null && res.autoAccepted)
                    {
                        UpdateCachedSearchMode(userId, FriendRelationStatus.Friend);
                        ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_MUTUAL_ADDED"));
                    }
                    else
                    {
                        UpdateCachedSearchMode(userId, FriendRelationStatus.OutgoingRequest);
                        ShowToast(LocalizationManager.Get("UI_FRIEND_TOAST_REQUEST_SENT"));
                    }
                },
                ShowToast);
        }

        private void UpdateCachedSearchMode(int userId, FriendRelationStatus nextStatus)
        {
            if (_lastSearchResponse != null && _lastSearchResponse.user != null && _lastSearchResponse.user.userId == userId)
            {
                _lastSearchResponse.relationStatus = nextStatus;
                ReapplyLastSearchResult();
            }
        }

        private FriendCardMode ResolveCurrentMode(int userId, FriendCardMode fallback)
        {
            if (NetworkAuthManager.Instance != null && userId == NetworkAuthManager.Instance.UserId)
            {
                return FriendCardMode.Self;
            }

            if (!FriendManager.HasInstance) return fallback;
            var fm = FriendManager.Instance;

            if (fm.IsFriend(userId)) return FriendCardMode.AlreadyFriend;

            for (int i = 0; i < fm.IncomingRequests.Count; i++)
            {
                if (fm.IncomingRequests[i] != null && fm.IncomingRequests[i].userId == userId)
                {
                    return FriendCardMode.IncomingRequest;
                }
            }

            for (int i = 0; i < fm.OutgoingRequests.Count; i++)
            {
                if (fm.OutgoingRequests[i] != null && fm.OutgoingRequests[i].userId == userId)
                {
                    return FriendCardMode.RequestSent;
                }
            }

            return fallback;
        }

        private string FindDisplayName(int userId)
        {
            if (!FriendManager.HasInstance) return string.Empty;
            var friends = FriendManager.Instance.Friends;
            for (int i = 0; i < friends.Count; i++)
            {
                if (friends[i] != null && friends[i].userId == userId)
                {
                    return friends[i].username;
                }
            }
            return string.Empty;
        }

        private static FriendCardMode ToCardMode(FriendRelationStatus status)
        {
            switch (status)
            {
                case FriendRelationStatus.Friend:
                    return FriendCardMode.AlreadyFriend;
                case FriendRelationStatus.OutgoingRequest:
                    return FriendCardMode.RequestSent;
                case FriendRelationStatus.IncomingRequest:
                    return FriendCardMode.IncomingRequest;
                case FriendRelationStatus.Self:
                    return FriendCardMode.Self;
                default:
                    return FriendCardMode.Addable;
            }
        }

        private static FriendCardViewModel ToCardViewModel(FriendEntryDto dto, FriendCardMode mode)
        {
            return new FriendCardViewModel
            {
                UserId = dto.userId,
                Username = dto.username ?? string.Empty,
                Level = dto.level > 0 ? dto.level : 1,
                ProfileIconId = dto.profileIconId > 0 ? dto.profileIconId : ProfileIconHelper.DefaultProfileIconId,
                IsOnline = dto.isOnline,
                InParty = dto.inParty,
                Mode = mode
            };
        }

        private static void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ShowToast(message);
            }
            else
            {
                NetworkRequestManager.Instance?.ShowToast(message);
            }
        }
    }
}
