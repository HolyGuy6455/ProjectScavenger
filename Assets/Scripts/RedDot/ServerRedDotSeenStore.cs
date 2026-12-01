using System;
using System.Collections.Generic;
using System.Globalization;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using UnityEngine;

namespace Scavenger.RedDot
{
    public sealed class ServerRedDotSeenStore : IRedDotSeenStore
    {
        private readonly Dictionary<(RedDotCategory category, int targetId), DateTime> _seenByKey
            = new Dictionary<(RedDotCategory category, int targetId), DateTime>();

        private int _fetchVersion;
        private DateTime _lastSyncServerUtc;
        private float _lastSyncRealtime;

        public bool HasLoaded { get; private set; }
        public DateTime DailyResetUtc { get; private set; }
        public DateTime WeeklyResetUtc { get; private set; }

        public DateTime ServerUtcNow
        {
            get
            {
                if (_lastSyncServerUtc == default) return DateTime.UtcNow;
                float elapsed = Mathf.Max(0f, Time.realtimeSinceStartup - _lastSyncRealtime);
                return _lastSyncServerUtc.AddSeconds(elapsed);
            }
        }

        public event Action OnSeenStatesUpdated;

        public bool TryGetLastSeenUtc(RedDotCategory category, int targetId, out DateTime lastSeenUtc)
        {
            return _seenByKey.TryGetValue((category, targetId), out lastSeenUtc);
        }

        public bool HasSeenSince(RedDotCategory category, int targetId, DateTime boundaryUtc)
        {
            return TryGetLastSeenUtc(category, targetId, out DateTime lastSeen) && lastSeen >= boundaryUtc;
        }

        public void ClearCache()
        {
            _fetchVersion++;
            _seenByKey.Clear();
            HasLoaded = false;
            _lastSyncServerUtc = default;
            _lastSyncRealtime = 0f;
            DailyResetUtc = default;
            WeeklyResetUtc = default;
            OnSeenStatesUpdated?.Invoke();
        }

        public void FetchSeenStates(Action<bool> onComplete = null, bool showLoading = false, bool showErrorToast = false)
        {
            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken))
            {
                onComplete?.Invoke(false);
                return;
            }

            string token = auth.AuthToken;
            int version = ++_fetchVersion;
            var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/reddot/states", "GET", authToken: token);

            NetworkRequestManager.Instance.Send<RedDotStateListResponse>(
                request,
                response =>
                {
                    if (auth == null || auth.AuthToken != token || version != _fetchVersion) return;

                    _seenByKey.Clear();
                    if (TryParseUtc(response.serverUtcNow, out DateTime serverUtc))
                    {
                        _lastSyncServerUtc = serverUtc;
                        _lastSyncRealtime = Time.realtimeSinceStartup;
                    }
                    if (TryParseUtc(response.dailyResetUtc, out DateTime dailyUtc)) DailyResetUtc = dailyUtc;
                    if (TryParseUtc(response.weeklyResetUtc, out DateTime weeklyUtc)) WeeklyResetUtc = weeklyUtc;

                    if (response.states != null)
                    {
                        for (int i = 0; i < response.states.Count; i++)
                        {
                            RedDotSeenStateDto dto = response.states[i];
                            if (dto == null || dto.targetId < 0) continue;
                            if (!Enum.TryParse(dto.category, true, out RedDotCategory category) || category == RedDotCategory.None)
                                continue;
                            if (TryParseUtc(dto.lastSeenAtUtc, out DateTime seenUtc))
                                _seenByKey[(category, dto.targetId)] = seenUtc;
                        }
                    }

                    HasLoaded = true;
                    OnSeenStatesUpdated?.Invoke();
                    onComplete?.Invoke(true);
                },
                new NetworkRequestOptions
                {
                    Name = "RedDotStates",
                    ShowLoading = showLoading,
                    ShowErrorToast = showErrorToast
                },
                onFailure: _ =>
                {
                    if (version == _fetchVersion) onComplete?.Invoke(false);
                },
                validateResponse: response => response != null && response.states != null);
        }

        public void MarkSeen(RedDotCategory category, int targetId = 0)
        {
            if (category == RedDotCategory.None || targetId < 0) return;

            DateTime estimatedNowUtc = ServerUtcNow;
            if (_seenByKey.TryGetValue((category, targetId), out DateTime existingUtc)
                && (estimatedNowUtc - existingUtc).TotalSeconds < 1.0)
            {
                return;
            }

            _seenByKey[(category, targetId)] = estimatedNowUtc;
            OnSeenStatesUpdated?.Invoke();

            var auth = NetworkAuthManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken)) return;

            string token = auth.AuthToken;
            var payload = new MarkRedDotSeenRequest
            {
                items = new List<RedDotSeenItemRequest>
                {
                    new RedDotSeenItemRequest
                    {
                        category = category.ToString(),
                        targetId = targetId
                    }
                }
            };

            var request = NetworkRequestManager.CreateJsonRequest(
                auth.ServerUrl + "/api/reddot/seen",
                "POST",
                JsonUtility.ToJson(payload),
                token);

            NetworkRequestManager.Instance.Send<MarkRedDotSeenResponse>(
                request,
                response =>
                {
                    if (auth == null || auth.AuthToken != token || response == null) return;

                    if (TryParseUtc(response.serverUtcNow, out DateTime serverUtc))
                    {
                        _lastSyncServerUtc = serverUtc;
                        _lastSyncRealtime = Time.realtimeSinceStartup;
                    }

                    if (response.updatedStates != null)
                    {
                        for (int i = 0; i < response.updatedStates.Count; i++)
                        {
                            RedDotSeenStateDto dto = response.updatedStates[i];
                            if (dto == null || dto.targetId < 0) continue;
                            if (!Enum.TryParse(dto.category, true, out RedDotCategory parsedCat) || parsedCat == RedDotCategory.None)
                                continue;
                            if (TryParseUtc(dto.lastSeenAtUtc, out DateTime seenUtc))
                                _seenByKey[(parsedCat, dto.targetId)] = seenUtc;
                        }
                    }

                    OnSeenStatesUpdated?.Invoke();
                },
                new NetworkRequestOptions
                {
                    Name = "MarkRedDotSeen",
                    ShowLoading = false,
                    ShowErrorToast = false
                },
                validateResponse: response => response != null && response.updatedStates != null);
        }

        private static bool TryParseUtc(string raw, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrEmpty(raw)) return false;
            return DateTime.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out utc);
        }
    }
}
