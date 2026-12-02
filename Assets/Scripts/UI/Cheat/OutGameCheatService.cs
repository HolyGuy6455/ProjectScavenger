#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Scavenger.Network;
using UnityEngine;

namespace Scavenger.UI
{
    public static class OutGameCheatService
    {
        [Serializable]
        private sealed class GrantGameItemRequest
        {
            public int itemId;
            public int amount;
        }

        [Serializable]
        private sealed class GrantAllGameItemsRequest
        {
            public int amount;
        }

        [Serializable]
        private sealed class SetAccountLevelRequest
        {
            public int targetLevel;
        }

        [Serializable]
        private sealed class SetCharacterLevelRequest
        {
            public int charId;
            public int targetLevel;
        }

        [Serializable]
        private sealed class ResetCharacterSkillsRequest
        {
            public int charId;
        }

        [Serializable]
        private sealed class GrantCharacterRequest
        {
            public int charId;
        }

        [Serializable]
        private sealed class GrantCurrencyRequest
        {
            public int itemId;
            public int amount;
        }

        [Serializable]
        private sealed class EmptyRequest
        {
        }

        [Serializable]
        private sealed class DevCheatResponse
        {
            public string message;
        }

        public static void GrantGameItem(int itemId, int amount, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/gameitem", "DevCheatGrantGameItem",
                JsonUtility.ToJson(new GrantGameItemRequest { itemId = itemId, amount = amount }),
                $"아이템 {itemId} x{amount} 지급 완료", onComplete);
        }

        public static void GrantAllGameItems(int amount, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/gameitem/all", "DevCheatGrantAllGameItems",
                JsonUtility.ToJson(new GrantAllGameItemsRequest { amount = amount }),
                $"전체 아이템 x{amount} 지급 완료", onComplete);
        }

        public static void SetAccountLevel(int targetLevel, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/account/level", "DevCheatSetAccountLevel",
                JsonUtility.ToJson(new SetAccountLevelRequest { targetLevel = targetLevel }),
                $"계정 레벨 {targetLevel} 변경 완료", onComplete);
        }

        public static void SetCharacterLevel(int charId, int targetLevel, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/character/level", "DevCheatSetCharacterLevel",
                JsonUtility.ToJson(new SetCharacterLevelRequest { charId = charId, targetLevel = targetLevel }),
                $"캐릭터 {charId} 레벨 {targetLevel} 변경 완료", onComplete);
        }

        public static void ResetCharacterSkills(int charId, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/character/skills/reset", "DevCheatResetCharacterSkills",
                JsonUtility.ToJson(new ResetCharacterSkillsRequest { charId = charId }),
                $"캐릭터 {charId} 스킬 초기화 완료", onComplete);
        }

        public static void GrantCharacter(int charId, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/character/grant", "DevCheatGrantCharacter",
                JsonUtility.ToJson(new GrantCharacterRequest { charId = charId }),
                $"캐릭터 {charId} 지급 완료", onComplete);
        }

        public static void MarkAllStoriesRead(Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/story/read-all", "DevCheatMarkAllStoriesRead",
                JsonUtility.ToJson(new EmptyRequest()),
                "전체 스토리 읽음 처리 완료", onComplete);
        }

        public static void ResetAllStoriesUnread(Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/story/reset-all", "DevCheatResetAllStoriesUnread",
                JsonUtility.ToJson(new EmptyRequest()),
                "전체 스토리 미읽음 초기화 완료", onComplete);
        }

        public static void GrantCurrency(int itemId, int amount, Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/currency", "DevCheatGrantCurrency",
                JsonUtility.ToJson(new GrantCurrencyRequest { itemId = itemId, amount = amount }),
                $"재화 {itemId} +{amount} 지급 완료", onComplete);
        }

        public static void ResetRedDotSeenStates(Action<bool, string> onComplete)
        {
            SendPost("/api/dev-cheat/reddot/reset", "DevCheatResetRedDotSeenStates",
                JsonUtility.ToJson(new EmptyRequest()),
                "레드닷 확인 기록 초기화 완료", onComplete);
        }

        private static void SendPost(
            string route,
            string requestName,
            string jsonBody,
            string fallbackSuccessMessage,
            Action<bool, string> onComplete)
        {
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                onComplete?.Invoke(false, "로그인 토큰이 없어 치트 요청을 보낼 수 없습니다.");
                return;
            }

            string url = auth.ServerUrl.TrimEnd('/') + route;
            var request = NetworkRequestManager.CreateJsonRequest(url, "POST", jsonBody, auth.AuthToken);
            NetworkRequestManager.Instance.Send<DevCheatResponse>(
                request,
                response =>
                {
                    string message = response != null && !string.IsNullOrEmpty(response.message)
                        ? response.message
                        : fallbackSuccessMessage;

                    if (OutGameUIManager.Instance != null)
                    {
                        OutGameUIManager.Instance.RefreshOutGameDataAndUI(
                            showLoading: false,
                            showErrorToast: false,
                            onComplete: _ => onComplete?.Invoke(true, message));
                    }
                    else
                    {
                        onComplete?.Invoke(true, message);
                    }
                },
                new NetworkRequestOptions
                {
                    Name = requestName,
                    ShowLoading = true,
                    ShowErrorToast = false
                },
                onFailure: error =>
                {
                    string message = error.HttpStatusCode == 404
                        ? "404: 프로덕션 서버 또는 치트 비활성 서버입니다."
                        : error.DefaultMessage;
                    onComplete?.Invoke(false, message);
                },
                validateResponse: _ => true);
        }
    }
}
#endif
