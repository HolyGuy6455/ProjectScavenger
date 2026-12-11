using System;
using System.Collections.Generic;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using UnityEngine;

namespace Scavenger.Story
{
    public enum StoryEpisodeState
    {
        Locked = 0,
        Unlockable = 1,
        Unread = 2,
        Read = 3,
        ComingSoon = 4
    }

    /// <summary>
    /// 유저의 스토리 해금/열람/보상 상태를 캐싱하고 스토리 API(/list, /unlock, /complete)와 해금 조건 판정을 담당합니다.
    /// </summary>
    public sealed class StoryProgressManager : MonoBehaviour
    {
        private static StoryProgressManager _instance;
        private static bool _quitting;

        public static bool HasInstance => _instance != null;
        public static StoryProgressManager Instance
        {
            get
            {
                if (_instance == null && !_quitting)
                    _instance = new GameObject(nameof(StoryProgressManager)).AddComponent<StoryProgressManager>();
                return _instance;
            }
        }

        private readonly Dictionary<int, UserStoryDto> _storyStates = new Dictionary<int, UserStoryDto>();
        private NetworkAuthManager _authManager;
        private int _listRequestVersion;

        public bool HasLoaded { get; private set; }
        public bool HasPendingRewardsHint { get; private set; }

        public event Action OnStoryStatesUpdated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _quitting = false;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            TryBindAuthManager();
        }

        private void Start()
        {
            TryBindAuthManager();
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
        }

        private void OnDestroy()
        {
            if (_authManager != null)
            {
                _authManager.OnLoginComplete -= HandleLoginComplete;
                _authManager = null;
            }
            if (_instance == this) _instance = null;
        }

        private void TryBindAuthManager()
        {
            if (_authManager != null) return;
            _authManager = NetworkAuthManager.Instance;
            if (_authManager != null)
            {
                _authManager.OnLoginComplete += HandleLoginComplete;
            }
        }

        private void HandleLoginComplete(bool success)
        {
            if (!success) return;
            _storyStates.Clear();
            HasLoaded = false;
            HasPendingRewardsHint = false;
            _listRequestVersion++;
        }

        public UserStoryDto GetProgress(int storyId)
        {
            return _storyStates.TryGetValue(storyId, out var dto) ? dto : null;
        }

        public bool IsUnlocked(StoryData story)
        {
            if (story == null || story.isComingSoon) return false;
            if (!story.HasAnyUnlockCondition) return true;
            return _storyStates.TryGetValue(story.id, out var dto) && dto.isUnlocked;
        }

        public bool IsRead(int storyId)
        {
            return _storyStates.TryGetValue(storyId, out var dto) && dto.isRead;
        }

        public bool IsRewarded(int storyId)
        {
            return _storyStates.TryGetValue(storyId, out var dto) && dto.isRewarded;
        }

        public bool IsPreStoryMet(StoryData story)
        {
            if (story == null || story.preStoryId <= 0) return true;
            return IsRead(story.preStoryId);
        }

        public bool IsRequiredStageMet(StoryData story)
        {
            if (story == null || story.requiredStageId <= 0) return true;
            return UserDataManager.Instance != null && UserDataManager.Instance.IsStageCleared(story.requiredStageId);
        }

        public int GetOwnedCostAmount(StoryUnlockCost cost)
        {
            if (cost == null || UserDataManager.Instance == null) return 0;
            string type = cost.Type != null ? cost.Type.Trim() : string.Empty;
            if (type == "ITEM") return UserDataManager.Instance.GetGameItemAmount(cost.Id);
            if (type == "USER_ITEM") return UserDataManager.Instance.GetUserCurrencyAmount(cost.Id);
            return 0;
        }

        public bool AreAllCostsMet(StoryData story)
        {
            if (story == null || story.unlockCosts == null || story.unlockCosts.Length == 0) return true;
            if (UserDataManager.Instance == null) return false;

            // 동일 아이템이 여러 슬롯에 중복 기재된 경우 서버와 동일하게 합산해 판정합니다.
            var aggregated = new Dictionary<(string type, int id), int>();
            foreach (var cost in story.unlockCosts)
            {
                if (cost == null || cost.Id <= 0 || cost.Count <= 0) continue;
                string type = cost.Type != null ? cost.Type.Trim() : string.Empty;
                if (type != "ITEM" && type != "USER_ITEM") return false;

                var key = (type, cost.Id);
                aggregated.TryGetValue(key, out int prev);
                aggregated[key] = prev + cost.Count;
            }

            foreach (var kv in aggregated)
            {
                int owned = kv.Key.type == "ITEM"
                    ? UserDataManager.Instance.GetGameItemAmount(kv.Key.id)
                    : UserDataManager.Instance.GetUserCurrencyAmount(kv.Key.id);
                if (owned < kv.Value) return false;
            }

            return true;
        }

        public bool CanUnlock(StoryData story)
        {
            if (story == null || story.isComingSoon || IsUnlocked(story)) return false;
            return IsPreStoryMet(story) && IsRequiredStageMet(story) && AreAllCostsMet(story);
        }

        public StoryEpisodeState GetEpisodeState(StoryData story)
        {
            if (story == null) return StoryEpisodeState.Locked;
            if (story.isComingSoon) return StoryEpisodeState.ComingSoon;
            if (IsRead(story.id)) return StoryEpisodeState.Read;
            if (IsUnlocked(story)) return StoryEpisodeState.Unread;
            return CanUnlock(story) ? StoryEpisodeState.Unlockable : StoryEpisodeState.Locked;
        }

        public void ClearPendingRewardsHint()
        {
            HasPendingRewardsHint = false;
        }

        public void FetchStoryList(Action<bool> onComplete = null, bool showLoading = true, bool showErrorToast = true)
        {
            TryBindAuthManager();
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                onComplete?.Invoke(false);
                return;
            }

            string token = auth.AuthToken;
            int version = ++_listRequestVersion;
            var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/story/list", "GET", authToken: token);

            NetworkRequestManager.Instance.Send<StoryListResponse>(
                request,
                response =>
                {
                    if (this == null || auth == null || auth.AuthToken != token || version != _listRequestVersion) return;

                    _storyStates.Clear();
                    if (response.stories != null)
                    {
                        foreach (var dto in response.stories)
                        {
                            if (dto != null && dto.storyId > 0)
                                _storyStates[dto.storyId] = dto;
                        }
                    }

                    HasLoaded = true;
                    OnStoryStatesUpdated?.Invoke();
                    onComplete?.Invoke(true);
                },
                new NetworkRequestOptions
                {
                    Name = "StoryList",
                    ShowLoading = showLoading,
                    ShowErrorToast = showErrorToast
                },
                onFailure: _ =>
                {
                    if (this != null && version == _listRequestVersion)
                        onComplete?.Invoke(false);
                },
                validateResponse: response => response != null && response.stories != null);
        }

        public void UnlockStory(
            int storyId,
            Action<StoryUnlockResponse> onSuccess = null,
            Action<string> onFailure = null,
            bool showLoading = true)
        {
            TryBindAuthManager();
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                onFailure?.Invoke("인증 정보가 없습니다.");
                return;
            }

            string token = auth.AuthToken;
            string body = JsonUtility.ToJson(new StoryIdRequest { storyId = storyId });
            var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/story/unlock", "POST", body, token);

            NetworkRequestManager.Instance.Send<StoryUnlockResponse>(
                request,
                response =>
                {
                    if (this == null || auth == null || auth.AuthToken != token) return;

                    if (response.story != null && response.story.storyId > 0)
                        _storyStates[response.story.storyId] = response.story;

                    UserDataManager.Instance?.ApplyBalanceUpdates(response.updatedCurrencies, response.updatedGameItems);
                    OnStoryStatesUpdated?.Invoke();
                    onSuccess?.Invoke(response);
                },
                new NetworkRequestOptions
                {
                    Name = "UnlockStory",
                    DuplicateKey = $"{auth.UserId}:UnlockStory:{storyId}",
                    DuplicatePolicy = DuplicateRequestPolicy.Reject,
                    ShowLoading = showLoading,
                    ShowErrorToast = onFailure == null
                },
                onFailure: error =>
                {
                    if (this == null) return;
                    onFailure?.Invoke(error.DefaultMessage);
                },
                validateResponse: response => response != null && response.story != null && response.story.isUnlocked);
        }

        public void CompleteStory(
            int storyId,
            Action<StoryCompleteResponse> onSuccess = null,
            Action<string> onFailure = null,
            bool showLoading = true)
        {
            TryBindAuthManager();
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                onFailure?.Invoke("인증 정보가 없습니다.");
                return;
            }

            string token = auth.AuthToken;
            string body = JsonUtility.ToJson(new StoryIdRequest { storyId = storyId });
            var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/story/complete", "POST", body, token);

            NetworkRequestManager.Instance.Send<StoryCompleteResponse>(
                request,
                response =>
                {
                    if (this == null || auth == null || auth.AuthToken != token) return;

                    if (response.story != null && response.story.storyId > 0)
                        _storyStates[response.story.storyId] = response.story;

                    if (response.hasPendingRewards)
                        HasPendingRewardsHint = true;

                    OnStoryStatesUpdated?.Invoke();
                    onSuccess?.Invoke(response);
                },
                new NetworkRequestOptions
                {
                    Name = "CompleteStory",
                    DuplicateKey = $"{auth.UserId}:CompleteStory:{storyId}",
                    DuplicatePolicy = DuplicateRequestPolicy.Reject,
                    ShowLoading = showLoading,
                    ShowErrorToast = onFailure == null
                },
                onFailure: error =>
                {
                    if (this == null) return;
                    onFailure?.Invoke(error.DefaultMessage);
                },
                validateResponse: response => response != null && response.story != null && response.story.isRead);
        }
    }
}
