using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Scavenger.Network
{
    /// <summary>
    /// 데디케이티드 서버가 보유한 휘발성 드랍 원장(SessionLootLedger)을
    /// 매치 종료/탈출 시점에 백엔드 내부 API로 전송하는 경량 업로더입니다.
    /// </summary>
    public static class SessionLootLedgerUploader
    {
        private const string InternalSecretHeaderName = "X-Scavenger-Internal-Secret";

        [Serializable]
        private class InternalLootItemPayload
        {
            public int itemId;
            public int amount;
        }

        [Serializable]
        private class InternalUserLootPayload
        {
            public int userId;
            public List<InternalLootItemPayload> items = new List<InternalLootItemPayload>();
        }

        [Serializable]
        private class InternalLootLedgerPayload
        {
            public string partyId = string.Empty;
            public List<InternalUserLootPayload> users = new List<InternalUserLootPayload>();
        }

        private static string _partyId = string.Empty;
        private static string _internalApiUrl = string.Empty;
        private static string _internalSecret = string.Empty;

        public static bool IsConfigured =>
            !string.IsNullOrEmpty(_partyId)
            && !string.IsNullOrEmpty(_internalApiUrl)
            && !string.IsNullOrEmpty(_internalSecret);

        public static bool HasUploadedForCurrentSession { get; private set; }
        public static bool IsUploading { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitOnLoad()
        {
            Reset();
        }

        public static void Configure(string partyId, string internalApiUrl, string internalSecret)
        {
            _partyId = string.IsNullOrWhiteSpace(partyId) ? string.Empty : partyId.Trim();
            _internalApiUrl = string.IsNullOrWhiteSpace(internalApiUrl)
                ? string.Empty
                : internalApiUrl.Trim().TrimEnd('/');
            _internalSecret = string.IsNullOrWhiteSpace(internalSecret) ? string.Empty : internalSecret.Trim();
            HasUploadedForCurrentSession = false;
            IsUploading = false;
        }

        public static void Reset()
        {
            _partyId = string.Empty;
            _internalApiUrl = string.Empty;
            _internalSecret = string.Empty;
            HasUploadedForCurrentSession = false;
            IsUploading = false;
        }

        public static string BuildPayloadJson()
        {
            var payload = new InternalLootLedgerPayload
            {
                partyId = _partyId
            };

            Dictionary<int, Dictionary<int, int>> snapshot = SessionLootLedger.BuildSnapshotByUserId();
            foreach (var userKvp in snapshot)
            {
                if (userKvp.Key <= 0 || userKvp.Value == null || userKvp.Value.Count == 0) continue;

                var userEntry = new InternalUserLootPayload
                {
                    userId = userKvp.Key
                };

                foreach (var itemKvp in userKvp.Value)
                {
                    if (itemKvp.Key <= 0 || itemKvp.Value <= 0) continue;
                    userEntry.items.Add(new InternalLootItemPayload
                    {
                        itemId = itemKvp.Key,
                        amount = itemKvp.Value
                    });
                }

                if (userEntry.items.Count > 0)
                {
                    payload.users.Add(userEntry);
                }
            }

            return JsonUtility.ToJson(payload);
        }

        public static IEnumerator UploadSnapshotRoutine(float timeoutSeconds = 2f)
        {
            if (!IsConfigured)
            {
                yield break;
            }

            if (IsUploading)
            {
                while (IsUploading)
                {
                    yield return null;
                }
                yield break;
            }

            IsUploading = true;

            string json = BuildPayloadJson();
            byte[] bodyBytes = Encoding.UTF8.GetBytes(json);
            string url = $"{_internalApiUrl}/api/game/internal/loot-ledger";

            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(bodyBytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader(InternalSecretHeaderName, _internalSecret);
                request.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds));

                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    HasUploadedForCurrentSession = true;
                    Debug.Log($"[SessionLootLedgerUploader] 원장 업로드 완료 (partyId={_partyId}, status={request.responseCode}).");
                }
                else
                {
                    Debug.LogWarning($"[SessionLootLedgerUploader] 원장 업로드 실패 (status={request.responseCode}, error={request.error}).");
                }
            }

            IsUploading = false;
        }
    }
}
