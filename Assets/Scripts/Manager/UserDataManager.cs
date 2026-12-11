using System;
using System.Collections.Generic;
using UnityEngine;
using Scavenger.Network;
using Scavenger.Network.DTOs;

public class UserDataManager : MonoBehaviour
{
    public static UserDataManager Instance { get; private set; }

    // Cached data
    public List<UserCharacterDto> OwnedCharacters { get; private set; } = new List<UserCharacterDto>();
    public int[] SelectedDeck { get; private set; } = new int[4];
    public Dictionary<int, int> OwnedUserCurrencys { get; private set; } = new Dictionary<int, int>();
    public Dictionary<int, int> OwnedGameItems { get; private set; } = new Dictionary<int, int>();
    public List<UserQuestDto> CachedQuests { get; private set; } = new List<UserQuestDto>();
    private readonly HashSet<int> _clearedStageIds = new HashSet<int>();
    public bool HasLoadedCharacterData { get; private set; }
    public bool HasLoadedItemData { get; private set; }
    public bool HasLoadedQuestData { get; private set; }
    public bool IsInitialDataLoaded => HasLoadedCharacterData && HasLoadedItemData;
    public string InitialDataError { get; private set; }
    public ProfileResponse MyProfile { get; private set; }
    private NetworkAuthManager authManager;

    public event Action OnCharacterDataUpdated;
    public event Action OnItemDataUpdated;
    public event Action OnCurrencyDataUpdated;
    public event Action OnProfileUpdated;
    public event Action OnQuestDataUpdated;
    public event Action OnAllOutGameDataRefreshed;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        // Start 실행 순서와 무관하게 이미 로그인된 경우에도 최초 데이터를 가져옵니다.
        authManager = NetworkAuthManager.Instance;
        if (authManager != null)
        {
            authManager.OnLoginComplete += HandleLoginComplete;
            if (!string.IsNullOrEmpty(authManager.AuthToken))
                HandleLoginComplete(true);
        }
    }

    private void OnDestroy()
    {
        if (authManager != null)
        {
            authManager.OnLoginComplete -= HandleLoginComplete;
        }
        if (Instance == this) Instance = null;
    }

    private void HandleLoginComplete(bool success)
    {
        if (success)
        {
            HasLoadedCharacterData = false;
            HasLoadedItemData = false;
            HasLoadedQuestData = false;
            InitialDataError = null;
            MyProfile = null;
            CachedQuests.Clear();
            _clearedStageIds.Clear();
            // 로그인 직후 최초 데이터 로딩은 로그인 화면에서 안내합니다.
            FetchCharacterList(showLoading: false);
            FetchItemList(showLoading: false);
            FetchMyProfile(showLoading: false, showErrorToast: false);
            FetchQuestList(showLoading: false, showErrorToast: false);
            Scavenger.Story.StoryProgressManager.Instance.FetchStoryList(showLoading: false, showErrorToast: false);
            Scavenger.RedDot.RedDotManager.Instance.SeenStore.FetchSeenStates(showLoading: false, showErrorToast: false);
        }
    }

    private int _characterRequestVersion;
    private int _itemRequestVersion;
    private int _profileRequestVersion;
    private int _showcaseRequestVersion;
    private int _questRequestVersion;
    private int _refreshAllVersion;

    public void FetchCharacterList() => FetchCharacterList(true);

    public void FetchCharacterList(bool showLoading, bool showErrorToast = true, Action<bool> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null) { onComplete?.Invoke(false); return; }
        string token = auth.AuthToken;
        int version = ++_characterRequestVersion;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/game/character/list", "GET", authToken: token);
        NetworkRequestManager.Instance.Send<UserCharacterListResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token || version != _characterRequestVersion) return;
            OwnedCharacters = response.characters;
            if (response.selectedDeck != null && response.selectedDeck.Length == 4) SelectedDeck = response.selectedDeck;
            HasLoadedCharacterData = true;
            if (IsInitialDataLoaded) InitialDataError = null;
            OnCharacterDataUpdated?.Invoke();
            onComplete?.Invoke(true);
        }, new NetworkRequestOptions { Name = "CharacterList", ShowLoading = showLoading, ShowErrorToast = showErrorToast },
            onFailure: error =>
            {
                if (this != null && version == _characterRequestVersion)
                {
                    InitialDataError = error.DefaultMessage;
                    onComplete?.Invoke(false);
                }
            }, validateResponse: response => response.characters != null);
    }

    public UserCharacterDto GetCharacter(int charId)
    {
        return OwnedCharacters.Find(c => c.charId == charId);
    }

    public void FetchMyProfile(bool showLoading = false, bool showErrorToast = true, Action<ProfileResponse> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null) { onComplete?.Invoke(null); return; }
        string token = auth.AuthToken;
        int version = ++_profileRequestVersion;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/profile/me", "GET", authToken: token);
        NetworkRequestManager.Instance.Send<ProfileResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token || version != _profileRequestVersion) return;
            MyProfile = response;
            OnProfileUpdated?.Invoke();
            onComplete?.Invoke(response);
        }, new NetworkRequestOptions { Name = "MyProfile", ShowLoading = showLoading, ShowErrorToast = showErrorToast },
            onFailure: _ =>
            {
                if (this != null && version == _profileRequestVersion) onComplete?.Invoke(null);
            }, validateResponse: response => response != null && response.userId > 0);
    }

    public void FetchUserProfile(int userId, Action<ProfileResponse> onSuccess, Action<string> onFailure = null, bool showLoading = true)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || userId <= 0) { onFailure?.Invoke("Invalid user"); return; }
        string token = auth.AuthToken;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/profile/" + userId, "GET", authToken: token);
        NetworkRequestManager.Instance.Send<ProfileResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token) return;
            if (userId == auth.UserId)
            {
                MyProfile = response;
                OnProfileUpdated?.Invoke();
            }
            onSuccess?.Invoke(response);
        }, new NetworkRequestOptions { Name = "UserProfile", ShowLoading = showLoading, ShowErrorToast = true },
            onFailure: error =>
            {
                if (this != null) onFailure?.Invoke(error.DefaultMessage);
            }, validateResponse: response => response != null && response.userId > 0);
    }

    public void UpdateNickname(string newNickname, Action<ProfileResponse> onSuccess = null, Action<string> onFailure = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null) { onFailure?.Invoke("Not authenticated"); return; }
        string token = auth.AuthToken;
        string body = JsonUtility.ToJson(new UpdateNicknameRequest { username = newNickname });
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/profile/nickname", "POST", body, token);
        NetworkRequestManager.Instance.Send<ProfileResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token) return;
            MyProfile = response;
            auth.SetUsername(response.username);
            OnProfileUpdated?.Invoke();
            onSuccess?.Invoke(response);
        }, new NetworkRequestOptions
        {
            Name = "UpdateNickname",
            DuplicateKey = auth.UserId + ":UpdateNickname",
            DuplicatePolicy = DuplicateRequestPolicy.Reject,
            ShowLoading = true,
            ShowErrorToast = false
        }, onFailure: error =>
        {
            if (this == null) return;
            string message = GetUpdateNicknameErrorMessage(error);
            if (onFailure != null) onFailure.Invoke(message);
            else NetworkRequestManager.Instance.ShowToast(message);
        }, validateResponse: response => response != null && response.userId > 0);
    }

    private static string GetUpdateNicknameErrorMessage(NetworkError error)
    {
        if (error.Kind == NetworkErrorKind.Connection || error.Kind == NetworkErrorKind.Timeout
            || error.HttpStatusCode == 401 || error.HttpStatusCode == 403) return error.DefaultMessage;
        var errorCode = (NicknameErrorCode)(error.ServerCode ?? 0);

        switch (errorCode)
        {
            case NicknameErrorCode.InvalidToken:
                return LocalizationManager.Get("UI_NET_ERR_AUTH");
            case NicknameErrorCode.InvalidLength:
                return LocalizationManager.Get("UI_PROFILE_ERR_NICKNAME_LENGTH");
            case NicknameErrorCode.InvalidCharacters:
                return LocalizationManager.Get("UI_PROFILE_ERR_NICKNAME_CHARS");
            case NicknameErrorCode.ContainsProfanity:
                return LocalizationManager.Get("UI_PROFILE_ERR_NICKNAME_PROFANITY");
            case NicknameErrorCode.UserNotFound:
                return LocalizationManager.Get("UI_NET_ERR_DEFAULT");
            default:
                return error.DefaultMessage;
        }
    }

    public void UpdateShowcase(int[] showcaseCharIds, Action<ProfileResponse> onSuccess = null, Action<string> onFailure = null, bool showLoading = false)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken) || showcaseCharIds == null || showcaseCharIds.Length != 4)
        {
            onFailure?.Invoke("Invalid showcase");
            return;
        }

        string token = auth.AuthToken;
        int version = ++_showcaseRequestVersion;
        int[] payload = (int[])showcaseCharIds.Clone();
        int[] previousShowcase = (MyProfile != null && MyProfile.showcaseCharIds != null)
            ? (int[])MyProfile.showcaseCharIds.Clone()
            : null;

        if (MyProfile != null)
        {
            MyProfile.showcaseCharIds = (int[])payload.Clone();
        }

        string body = JsonUtility.ToJson(new UpdateShowcaseRequest { showcaseCharIds = payload });
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/profile/showcase", "POST", body, token);
        NetworkRequestManager.Instance.Send<ProfileResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token || version != _showcaseRequestVersion) return;
            _profileRequestVersion++;
            MyProfile = response;
            OnProfileUpdated?.Invoke();
            onSuccess?.Invoke(response);
        }, new NetworkRequestOptions
        {
            Name = "UpdateShowcase",
            DuplicatePolicy = DuplicateRequestPolicy.Allow,
            ShowLoading = showLoading,
            ShowErrorToast = onFailure == null
        }, onFailure: error =>
        {
            if (this == null || auth == null || auth.AuthToken != token) return;
            if (version == _showcaseRequestVersion && MyProfile != null && previousShowcase != null)
            {
                MyProfile.showcaseCharIds = previousShowcase;
                OnProfileUpdated?.Invoke();
            }
            onFailure?.Invoke(error.DefaultMessage);
        }, validateResponse: response => response != null && response.userId > 0);
    }

    public void UpdateProfileIcon(int profileIconId, Action<ProfileResponse> onSuccess = null, Action<string> onFailure = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken) || profileIconId <= 0)
        {
            onFailure?.Invoke("Invalid profile icon");
            return;
        }

        string token = auth.AuthToken;
        string body = JsonUtility.ToJson(new UpdateProfileIconRequest { profileIconId = profileIconId });
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/profile/icon", "POST", body, token);
        NetworkRequestManager.Instance.Send<ProfileResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token) return;
            _profileRequestVersion++;
            MyProfile = response;
            OnProfileUpdated?.Invoke();
            onSuccess?.Invoke(response);
        }, new NetworkRequestOptions
        {
            Name = "UpdateProfileIcon",
            DuplicateKey = auth.UserId + ":UpdateProfileIcon",
            DuplicatePolicy = DuplicateRequestPolicy.Reject,
            ShowLoading = true,
            ShowErrorToast = onFailure == null
        }, onFailure: error =>
        {
            if (this == null) return;
            onFailure?.Invoke(error.DefaultMessage);
        }, validateResponse: response => response != null && response.userId > 0);
    }

    public void FetchItemList() => FetchItemList(true);

    public void FetchItemList(bool showLoading, bool showErrorToast = true, Action<bool> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null) { onComplete?.Invoke(false); return; }
        string token = auth.AuthToken;
        int version = ++_itemRequestVersion;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/game/item/list", "GET", authToken: token);
        NetworkRequestManager.Instance.Send<UserCurrencyListResponse>(request, response =>
        {
            if (this == null || auth == null || auth.AuthToken != token || version != _itemRequestVersion) return;
            OwnedUserCurrencys.Clear();
            if (response.userCurrencys != null)
                foreach (var item in response.userCurrencys) OwnedUserCurrencys[item.itemId] = item.amount;
            OwnedGameItems.Clear();
            if (response.gameItems != null)
                foreach (var item in response.gameItems) OwnedGameItems[item.itemId] = item.amount;
            _clearedStageIds.Clear();
            if (response.clearedStageIds != null)
                foreach (int stageId in response.clearedStageIds) _clearedStageIds.Add(stageId);
            SyncStamina(response.stamina, response.maxStamina, response.nextStaminaRecoverySeconds);
            HasLoadedItemData = true;
            if (IsInitialDataLoaded) InitialDataError = null;
            OnItemDataUpdated?.Invoke();
            OnCurrencyDataUpdated?.Invoke();
            onComplete?.Invoke(true);
        }, new NetworkRequestOptions { Name = "ItemList", ShowLoading = showLoading, ShowErrorToast = showErrorToast },
            onFailure: error =>
            {
                if (this != null && version == _itemRequestVersion)
                {
                    InitialDataError = error.DefaultMessage;
                    onComplete?.Invoke(false);
                }
            }, validateResponse: response => response.userCurrencys != null || response.gameItems != null);
    }

    public void SetCachedQuests(List<UserQuestDto> quests)
    {
        CachedQuests = quests != null ? new List<UserQuestDto>(quests) : new List<UserQuestDto>();
        HasLoadedQuestData = true;
        OnQuestDataUpdated?.Invoke();
    }

    public void FetchQuestList(bool showLoading = false, bool showErrorToast = false, Action<bool> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onComplete?.Invoke(false);
            return;
        }

        string token = auth.AuthToken;
        int version = ++_questRequestVersion;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/quest/list", "GET", authToken: token);
        NetworkRequestManager.Instance.Send<QuestListResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token || version != _questRequestVersion) return;
                SetCachedQuests(response.quests);
                onComplete?.Invoke(true);
            },
            new NetworkRequestOptions { Name = "QuestListSync", ShowLoading = showLoading, ShowErrorToast = showErrorToast },
            onFailure: _ =>
            {
                if (this != null && version == _questRequestVersion) onComplete?.Invoke(false);
            },
            validateResponse: response => response != null && response.quests != null);
    }

    public void RefreshAllOutGameData(bool showLoading = false, bool showErrorToast = false, Action<bool> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onComplete?.Invoke(false);
            return;
        }

        int version = ++_refreshAllVersion;
        int remaining = 6;
        bool allSucceeded = true;

        void OnPartFinished(bool success)
        {
            if (this == null || version != _refreshAllVersion) return;
            if (!success) allSucceeded = false;
            remaining--;
            if (remaining > 0) return;

            OnAllOutGameDataRefreshed?.Invoke();
            onComplete?.Invoke(allSucceeded);
        }

        FetchCharacterList(showLoading, showErrorToast, OnPartFinished);
        FetchItemList(showLoading, showErrorToast, OnPartFinished);
        FetchMyProfile(showLoading, showErrorToast, profile => OnPartFinished(profile != null));
        FetchQuestList(showLoading, showErrorToast, OnPartFinished);
        Scavenger.Story.StoryProgressManager.Instance.FetchStoryList(OnPartFinished, showLoading, showErrorToast);
        Scavenger.RedDot.RedDotManager.Instance.SeenStore.FetchSeenStates(OnPartFinished, showLoading, showErrorToast);
    }

    public int GetGameItemAmount(int itemId)
    {
        if (OwnedGameItems.TryGetValue(itemId, out int amount))
        {
            return amount;
        }
        return 0;
    }

    public int GetUserCurrencyAmount(int itemId)
    {
        if (OwnedUserCurrencys.TryGetValue(itemId, out int amount))
        {
            return amount;
        }
        return 0;
    }

    public bool IsStageCleared(int stageId) => _clearedStageIds.Contains(stageId);

    public void UpdateGameItems(List<UserCurrencyDto> updatedItems)
    {
        if (updatedItems == null || updatedItems.Count == 0) return;

        foreach (var item in updatedItems)
        {
            OwnedGameItems[item.itemId] = item.amount;
        }
        
        Debug.Log($"[UserDataManager] 아이템 수량 부분 갱신 완료 ({updatedItems.Count}종)");
        OnItemDataUpdated?.Invoke();
    }

    /// <summary>
    /// 서버가 돌려준 차감/지급 후 최종 보유 수량을 로컬 캐시에 반영하고 변경된 그룹 이벤트만 발생시킵니다.
    /// </summary>
    public void ApplyBalanceUpdates(List<UserCurrencyDto> updatedCurrencies, List<UserCurrencyDto> updatedGameItems)
    {
        bool currencyUpdated = false;
        bool gameItemsUpdated = false;

        if (updatedCurrencies != null)
        {
            foreach (var item in updatedCurrencies)
            {
                if (item == null) continue;
                OwnedUserCurrencys[item.itemId] = item.amount;
                currencyUpdated = true;
            }
        }

        if (updatedGameItems != null)
        {
            foreach (var item in updatedGameItems)
            {
                if (item == null) continue;
                OwnedGameItems[item.itemId] = item.amount;
                gameItemsUpdated = true;
            }
        }

        // 이벤트 구독자는 두 종류의 잔액이 모두 반영된 상태를 조회합니다.
        if (gameItemsUpdated) OnItemDataUpdated?.Invoke();
        if (currencyUpdated) OnCurrencyDataUpdated?.Invoke();
    }

    public void ApplyQuestReward(QuestRewardResponse response)
    {
        if (response == null) return;
        ApplyBalanceUpdates(response.addedItems, response.addedGameItems);
    }

    public void SaveSelectedDeck(int[] newDeck, Action<bool> onComplete = null)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null) { onComplete?.Invoke(false); return; }
        string token = auth.AuthToken;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/game/character/deck", "POST",
            JsonUtility.ToJson(new SaveDeckRequest { selectedCharIds = (int[])newDeck.Clone() }), token);
        NetworkRequestManager.Instance.Send<SaveDeckResponse>(request, response =>
        {
            if (this != null && auth != null && auth.AuthToken == token) SelectedDeck = response.selectedDeck;
        }, new NetworkRequestOptions
        {
            Name = "SaveDeck", DuplicateKey = auth.Username + ":SaveDeck",
            DuplicatePolicy = DuplicateRequestPolicy.Reject, ShowErrorToast = false
        }, onFailure: error =>
        {
            NetworkRequestManager.Instance.ShowToast(GetSaveDeckFailureToastMessage(error));
        }, validateResponse: response => response.selectedDeck != null && response.selectedDeck.Length == 4,
            onFinished: handle => onComplete?.Invoke(handle.Status == NetworkRequestStatus.Succeeded));
    }

    private static string GetSaveDeckFailureToastMessage(NetworkError error)
    {
        if (error.Kind == NetworkErrorKind.Connection || error.Kind == NetworkErrorKind.Timeout
            || error.HttpStatusCode == 401 || error.HttpStatusCode == 403) return error.DefaultMessage;
        var errorCode = (SaveDeckErrorCode)(error.ServerCode ?? 0);

        switch (errorCode)
        {
            case SaveDeckErrorCode.InvalidToken:
                return LocalizationManager.Get("UI_NET_ERR_AUTH");
            case SaveDeckErrorCode.InvalidDeck:
                return LocalizationManager.Get("UI_TOAST_DECK_INVALID");
            default:
                return error.DefaultMessage;
        }
    }

    // --- 스테미너 동기화 및 로컬 계산 로직 ---
    private int _syncedStamina;
    private int _maxStamina = 300;
    private int _secondsUntilNextRecoveryAtSync;
    private System.DateTime _staminaSyncTime;

    public void SyncStamina(int current, int max, int nextRecoverySeconds)
    {
        _syncedStamina = current;
        _maxStamina = max;
        _secondsUntilNextRecoveryAtSync = nextRecoverySeconds;
        _staminaSyncTime = System.DateTime.Now;
        OnCurrencyDataUpdated?.Invoke();
    }

    public int GetCurrentStamina()
    {
        if (_syncedStamina >= _maxStamina) return _syncedStamina;

        double elapsedSeconds = (System.DateTime.Now - _staminaSyncTime).TotalSeconds;
        int firstThreshold = _secondsUntilNextRecoveryAtSync > 0 ? _secondsUntilNextRecoveryAtSync : 360;
        if (elapsedSeconds < firstThreshold)
        {
            return _syncedStamina;
        }

        // 첫 회복 이후 경과 시간
        double remainingElapsed = elapsedSeconds - firstThreshold;
        int recovered = 1 + (int)(remainingElapsed / 360.0); // 360초당 1회복
        int current = _syncedStamina + recovered;
        
        return Mathf.Min(current, _maxStamina);
    }

    public int GetMaxStamina() => _maxStamina;
}
