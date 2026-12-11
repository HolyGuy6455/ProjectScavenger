using System.Collections.Generic;
using UnityEngine;
using Scavenger.Network.DTOs;
using Scavenger.Manager;

namespace Scavenger.Network
{
    public class NetworkGameResultSender : MonoBehaviour
    {
        public static NetworkGameResultSender Instance { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            if (GameFlowManager.Instance != null)
            {
                GameFlowManager.Instance.OnGameEnded += SendGameResult;
            }
        }

        private void OnDestroy()
        {
            if (GameFlowManager.Instance != null)
            {
                GameFlowManager.Instance.OnGameEnded -= SendGameResult;
            }
        }

        public void SendGameResult(GameResultState state)
        {
            SendResult(state, false);
        }

        public event System.Action<GameResultResponse> OnGameResultReceived;
        public event System.Action<string> OnGameResultFailed;

        private void SendResult(GameResultState state, bool isRetry)
        {
            if (NetworkAuthManager.Instance == null || string.IsNullOrEmpty(NetworkAuthManager.Instance.AuthToken))
            {
                Debug.LogError("[NetworkGameResultSender] 서버 인증 토큰이 없습니다. 결과를 송신하지 않습니다.", this);
                OnGameResultFailed?.Invoke("AuthToken missing");
                return;
            }

            var requestDto = new GameResultRequest
            {
                ResultStatus = state.ToString(),
                StageId = Scavenger.Core.SceneTransitionManager.ResolveCurrentStageId(),
                MatchId = NetworkPartyManager.Instance != null ? NetworkPartyManager.Instance.CurrentMatchId : string.Empty,
                CollectedItems = new List<GameItemDto>(),
                KilledMonsters = MobManager.GetKilledMonsters()
            };

            // 모든 캐릭터의 인벤토리 아이템 취합
            if (PlayerInventory.Instance != null)
            {
                foreach (var item in PlayerInventory.Instance.GetAllItems())
                {
                    if (item != null && !item.IsEmpty)
                    {
                        requestDto.CollectedItems.Add(new GameItemDto
                        {
                            ItemId = item.Data.id,
                            Amount = item.Quantity
                        });
                    }
                }
            }

            string json = JsonUtility.ToJson(requestDto);
            string url = $"{NetworkAuthManager.Instance.ServerUrl}/api/game/result";

            Debug.Log($"[NetworkGameResultSender] 게임 결과 전송 중... ({state}) / Items: {requestDto.CollectedItems.Count} / KilledMonsters: {requestDto.KilledMonsters.Count}");

            var auth = NetworkAuthManager.Instance;
            string token = auth.AuthToken;
            var request = NetworkRequestManager.CreateJsonRequest(url, "POST", json, token);
            NetworkRequestManager.Instance.Send<GameResultResponse>(request, response =>
            {
                if (auth == null || auth.AuthToken != token) return;
                NetworkPartyManager.Instance?.ClearCurrentMatchId();
                var userData = UserDataManager.Instance;
                if (userData != null)
                {
                    if (response.CharacterExpData != null)
                        foreach (var exp in response.CharacterExpData)
                        {
                            var character = userData.GetCharacter(exp.CharId);
                            if (character == null) continue;
                            character.level = exp.CurrentLevel;
                            character.exp = exp.CurrentExp;
                        }
                    if (response.maxStamina > 0)
                    {
                        userData.SyncStamina(response.stamina, response.maxStamina, response.nextStaminaRecoverySeconds);
                    }
                    userData.FetchItemList(false, false);
                }
                if (this != null && isActiveAndEnabled) OnGameResultReceived?.Invoke(response);
            }, new NetworkRequestOptions
            {
                Name = "GameResult",
                DuplicateKey = auth.Username + (isRetry ? ":GameResult:Retry" : ":GameResult"),
                DuplicatePolicy = DuplicateRequestPolicy.Reject,
                HandleAuthFailureGlobally = false
            }, onFailure: error =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (error.HttpStatusCode == 401)
                {
                    if (!isRetry && NetworkAuthManager.Instance != null)
                    {
                        NetworkAuthManager.Instance.TrySilentRelogin(success =>
                        {
                            if (this == null || !isActiveAndEnabled) return;
                            if (success)
                            {
                                SendResult(state, true);
                            }
                            else
                            {
                                SessionLifecycleManager.Instance?.NotifyUnrecoverableAuthFailure();
                                OnGameResultFailed?.Invoke("Unauthorized");
                            }
                        });
                    }
                    else
                    {
                        SessionLifecycleManager.Instance?.NotifyUnrecoverableAuthFailure();
                        OnGameResultFailed?.Invoke("Unauthorized");
                    }
                }
                else
                {
                    OnGameResultFailed?.Invoke(error.ServerMessage ?? $"{error.Kind}:{error.HttpStatusCode}");
                }
            }, validateResponse: response => response.CharacterExpData != null);
        }
    }
}
