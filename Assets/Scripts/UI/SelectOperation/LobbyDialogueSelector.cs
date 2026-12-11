using System;
using System.Collections.Generic;
using System.Globalization;
using Scavenger.RedDot;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Selects interactive character lines on SelectOperationPanel by priority
    /// (first login time slot -> Quest/Story/Friend red dots -> casual),
    /// while tracking cumulative touch spam and idle timers.
    /// </summary>
    public sealed class LobbyDialogueSelector
    {
        public const int DefaultTouchSpamThreshold = 6;
        public const float DefaultMinIdleIntervalSeconds = 14f;
        public const float DefaultMaxIdleIntervalSeconds = 20f;
        private const string GreetingSlotPrefPrefix = "SelectOp_LastGreetingSlot_";

        private static readonly (RedDotCategory Category, LobbyDialogueType DialogueType)[] SupportedRedDots =
        {
            (RedDotCategory.Quest, LobbyDialogueType.RedDotQuest),
            (RedDotCategory.Story, LobbyDialogueType.RedDotStory),
            (RedDotCategory.Friend, LobbyDialogueType.RedDotFriend)
        };

        private readonly int _touchSpamThreshold;
        private readonly float _minIdleIntervalSeconds;
        private readonly float _maxIdleIntervalSeconds;

        private readonly Dictionary<(int charId, LobbyDialogueType type), List<LobbyDialogueData>> _byCharAndType =
            new Dictionary<(int charId, LobbyDialogueType type), List<LobbyDialogueData>>();
        private readonly Dictionary<(int charId, LobbyDialogueType type), int> _lastPickedIdByKey =
            new Dictionary<(int charId, LobbyDialogueType type), int>();
        private readonly List<LobbyDialogueType> _activeRedDotScratch = new List<LobbyDialogueType>(3);

        private LobbyDialogueType? _lastPickedRedDotType;
        private bool _loaded;
        private bool _loadedFromDataManager;
        private int _touchCount;
        private float _idleElapsed;
        private float _nextIdleThreshold;

        public int TouchCount => _touchCount;

        public LobbyDialogueSelector(
            int touchSpamThreshold = DefaultTouchSpamThreshold,
            float minIdleIntervalSeconds = DefaultMinIdleIntervalSeconds,
            float maxIdleIntervalSeconds = DefaultMaxIdleIntervalSeconds)
        {
            _touchSpamThreshold = Mathf.Max(1, touchSpamThreshold);
            _minIdleIntervalSeconds = Mathf.Max(1f, minIdleIntervalSeconds);
            _maxIdleIntervalSeconds = Mathf.Max(_minIdleIntervalSeconds, maxIdleIntervalSeconds);
            _nextIdleThreshold = _minIdleIntervalSeconds;
        }

        public void ResetSession()
        {
            _touchCount = 0;
            _lastPickedIdByKey.Clear();
            ResetIdleTimer();
        }

        public void ResetIdleTimer()
        {
            _idleElapsed = 0f;
            _nextIdleThreshold = UnityEngine.Random.Range(_minIdleIntervalSeconds, _maxIdleIntervalSeconds);
        }

        public bool TickIdle(float deltaTime)
        {
            if (deltaTime <= 0f) return false;

            _idleElapsed += deltaTime;
            if (_idleElapsed < _nextIdleThreshold)
                return false;

            ResetIdleTimer();
            return true;
        }

        public LobbyDialogueType RecordTouch()
        {
            _touchCount++;
            ResetIdleTimer();
            return _touchCount >= _touchSpamThreshold
                ? LobbyDialogueType.TouchSpam
                : LobbyDialogueType.Touch;
        }

        public static string GetGreetingPrefKey(int userId)
        {
            return $"{GreetingSlotPrefPrefix}{Mathf.Max(0, userId)}";
        }

        /// <summary>
        /// Maps local time to the 4 daily greeting windows starting at 05:00, 11:00, 17:00, and 23:00.
        /// Uses a 05:00-shifted logical date so 23:00~04:59 shares one stamp across midnight.
        /// </summary>
        public static (int slotIndex, LobbyDialogueType type, string slotStamp) GetTimeSlotInfo(DateTime localNow)
        {
            int hour = localNow.Hour;
            int slotIndex;
            LobbyDialogueType type;

            if (hour >= 5 && hour < 11)
            {
                slotIndex = 0;
                type = LobbyDialogueType.TimeMorning;
            }
            else if (hour >= 11 && hour < 17)
            {
                slotIndex = 1;
                type = LobbyDialogueType.TimeNoon;
            }
            else if (hour >= 17 && hour < 23)
            {
                slotIndex = 2;
                type = LobbyDialogueType.TimeEvening;
            }
            else
            {
                slotIndex = 3;
                type = LobbyDialogueType.TimeNight;
            }

            string logicalDate = localNow.AddHours(-5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return (slotIndex, type, $"{logicalDate}_{slotIndex}");
        }

        public bool TryConsumeTimeGreeting(int userId, DateTime localNow, out LobbyDialogueType greetingType)
        {
            return TryConsumeTimeGreeting(
                userId,
                localNow,
                key => PlayerPrefs.GetString(key, string.Empty),
                (key, value) =>
                {
                    PlayerPrefs.SetString(key, value);
                    PlayerPrefs.Save();
                },
                out greetingType);
        }

        public bool TryConsumeTimeGreeting(
            int userId,
            DateTime localNow,
            Func<string, string> getSavedStamp,
            Action<string, string> saveStamp,
            out LobbyDialogueType greetingType)
        {
            var slotInfo = GetTimeSlotInfo(localNow);
            greetingType = slotInfo.type;
            string slotStamp = slotInfo.slotStamp;
            string prefKey = GetGreetingPrefKey(userId);
            string previousStamp = getSavedStamp != null ? getSavedStamp(prefKey) : string.Empty;

            if (string.Equals(previousStamp, slotStamp, StringComparison.Ordinal))
                return false;

            saveStamp?.Invoke(prefKey, slotStamp);
            return true;
        }

        public bool TryPickRedDotType(Func<RedDotCategory, bool> isCategoryActive, out LobbyDialogueType redDotType)
        {
            redDotType = LobbyDialogueType.Casual;
            if (isCategoryActive == null) return false;

            _activeRedDotScratch.Clear();
            for (int i = 0; i < SupportedRedDots.Length; i++)
            {
                var pair = SupportedRedDots[i];
                if (isCategoryActive(pair.Category))
                    _activeRedDotScratch.Add(pair.DialogueType);
            }

            if (_activeRedDotScratch.Count == 0)
                return false;

            if (_activeRedDotScratch.Count == 1)
            {
                redDotType = _activeRedDotScratch[0];
                _lastPickedRedDotType = redDotType;
                return true;
            }

            int startIndex = UnityEngine.Random.Range(0, _activeRedDotScratch.Count);
            for (int i = 0; i < _activeRedDotScratch.Count; i++)
            {
                LobbyDialogueType candidate = _activeRedDotScratch[(startIndex + i) % _activeRedDotScratch.Count];
                if (!_lastPickedRedDotType.HasValue || candidate != _lastPickedRedDotType.Value)
                {
                    redDotType = candidate;
                    _lastPickedRedDotType = redDotType;
                    return true;
                }
            }

            redDotType = _activeRedDotScratch[startIndex];
            _lastPickedRedDotType = redDotType;
            return true;
        }

        public LobbyDialogueType ResolveEnterDialogueType(
            int userId,
            DateTime localNow,
            Func<RedDotCategory, bool> isCategoryActive)
        {
            if (TryConsumeTimeGreeting(userId, localNow, out LobbyDialogueType timeType))
                return timeType;

            if (TryPickRedDotType(isCategoryActive, out LobbyDialogueType redDotType))
                return redDotType;

            return LobbyDialogueType.Casual;
        }

        public LobbyDialogueData Pick(int charId, LobbyDialogueType type)
        {
            EnsureLoaded();

            int bucketCharId = charId > 0 ? charId : 0;
            if (!_byCharAndType.TryGetValue((bucketCharId, type), out List<LobbyDialogueData> bucket) || bucket.Count == 0)
            {
                if (bucketCharId == 0 || !_byCharAndType.TryGetValue((0, type), out bucket) || bucket.Count == 0)
                    return null;

                bucketCharId = 0;
            }

            var key = (bucketCharId, type);
            if (bucket.Count == 1)
            {
                _lastPickedIdByKey[key] = bucket[0].id;
                return bucket[0];
            }

            _lastPickedIdByKey.TryGetValue(key, out int lastId);
            int startIndex = UnityEngine.Random.Range(0, bucket.Count);
            for (int i = 0; i < bucket.Count; i++)
            {
                LobbyDialogueData candidate = bucket[(startIndex + i) % bucket.Count];
                if (candidate.id != lastId)
                {
                    _lastPickedIdByKey[key] = candidate.id;
                    return candidate;
                }
            }

            LobbyDialogueData fallback = bucket[startIndex];
            _lastPickedIdByKey[key] = fallback.id;
            return fallback;
        }

        private void EnsureLoaded()
        {
            bool hasDataManager = DataManager.Instance != null && DataManager.Instance.IsDataLoaded;
            if (_loaded && (_loadedFromDataManager || !hasDataManager))
                return;

            _byCharAndType.Clear();

            if (hasDataManager)
            {
                List<LobbyDialogueData> entries = DataManager.Instance.GetAllData<LobbyDialogueData>("LobbyDialogue");
                AddEntries(entries);
                _loaded = true;
                _loadedFromDataManager = true;
                return;
            }

#if UNITY_EDITOR
            string jsonPath = System.IO.Path.Combine(Application.dataPath, "Data/Json/LobbyDialogue.json");
            if (System.IO.File.Exists(jsonPath))
            {
                string json = System.IO.File.ReadAllText(jsonPath);
                LobbyDialogueDataList parsed = JsonUtility.FromJson<LobbyDialogueDataList>(json);
                if (parsed != null)
                    AddEntries(parsed.GetList());
                _loaded = _byCharAndType.Count > 0;
            }
#endif
        }

        private void AddEntries(List<LobbyDialogueData> entries)
        {
            if (entries == null) return;

            for (int i = 0; i < entries.Count; i++)
            {
                LobbyDialogueData entry = entries[i];
                if (entry == null) continue;

                var key = (Mathf.Max(0, entry.charId), entry.type);
                if (!_byCharAndType.TryGetValue(key, out List<LobbyDialogueData> list))
                {
                    list = new List<LobbyDialogueData>();
                    _byCharAndType[key] = list;
                }
                list.Add(entry);
            }
        }
    }
}
