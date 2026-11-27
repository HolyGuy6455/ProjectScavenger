using System;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using Scavenger.Story;
using UnityEngine;

/// <summary>
/// 서버의 미수령 보상 대기열(UserPendingRewards)을 수령하고 로컬 재화/아이템 잔액을 동기화합니다.
/// </summary>
public sealed class PendingRewardManager : MonoBehaviour
{
    private static PendingRewardManager _instance;
    private static bool _quitting;

    public static bool HasInstance => _instance != null;
    public static PendingRewardManager Instance
    {
        get
        {
            if (_instance == null && !_quitting)
                _instance = new GameObject(nameof(PendingRewardManager)).AddComponent<PendingRewardManager>();
            return _instance;
        }
    }

    public event Action<ClaimPendingRewardsResponse> OnRewardsClaimed;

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
    }

    private void OnApplicationQuit()
    {
        _quitting = true;
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    public void ClaimPendingRewards(
        Action<ClaimPendingRewardsResponse> onSuccess = null,
        Action<string> onFailure = null,
        bool showLoading = true,
        bool showErrorToast = true)
    {
        var auth = NetworkAuthManager.Instance;
        if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
        {
            onFailure?.Invoke("인증 정보가 없습니다.");
            return;
        }

        string token = auth.AuthToken;
        var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/reward/claim-pending", "POST", authToken: token);

        NetworkRequestManager.Instance.Send<ClaimPendingRewardsResponse>(
            request,
            response =>
            {
                if (this == null || auth == null || auth.AuthToken != token) return;

                if (StoryProgressManager.HasInstance)
                    StoryProgressManager.Instance.ClearPendingRewardsHint();

                if (response.hasClaimed)
                    UserDataManager.Instance?.ApplyBalanceUpdates(response.addedItems, response.addedGameItems);

                OnRewardsClaimed?.Invoke(response);
                onSuccess?.Invoke(response);
            },
            new NetworkRequestOptions
            {
                Name = "ClaimPendingRewards",
                DuplicateKey = $"{auth.UserId}:ClaimPendingRewards",
                DuplicatePolicy = DuplicateRequestPolicy.Reject,
                ShowLoading = showLoading,
                ShowErrorToast = onFailure == null && showErrorToast
            },
            onFailure: error =>
            {
                if (this == null) return;
                onFailure?.Invoke(error.DefaultMessage);
            },
            validateResponse: response => response != null);
    }
}
