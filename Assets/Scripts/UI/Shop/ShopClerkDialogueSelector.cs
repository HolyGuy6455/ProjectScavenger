using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Selects Convenience Store clerk lines by ShopDialogueType,
    /// avoiding immediate repeats and tracking touch spam and idle timing.
    /// </summary>
    public sealed class ShopClerkDialogueSelector
    {
        private const int TouchSpamThreshold = 10;
        private const float MinIdleIntervalSeconds = 12f;
        private const float MaxIdleIntervalSeconds = 18f;

        private readonly Dictionary<ShopDialogueType, List<ShopDialogueData>> _byType =
            new Dictionary<ShopDialogueType, List<ShopDialogueData>>();
        private readonly Dictionary<ShopDialogueType, int> _lastPickedIdByType =
            new Dictionary<ShopDialogueType, int>();

        private bool _loaded;
        private bool _loadedFromDataManager;
        private int _touchCount;
        private float _idleElapsed;
        private float _nextIdleThreshold = MinIdleIntervalSeconds;

        public void ResetSession()
        {
            _touchCount = 0;
            _lastPickedIdByType.Clear();
            ResetIdleTimer();
        }

        public void ResetIdleTimer()
        {
            _idleElapsed = 0f;
            _nextIdleThreshold = Random.Range(MinIdleIntervalSeconds, MaxIdleIntervalSeconds);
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

        public ShopDialogueType RecordTouch()
        {
            _touchCount++;
            ResetIdleTimer();
            return _touchCount >= TouchSpamThreshold
                ? ShopDialogueType.TouchSpam
                : ShopDialogueType.Touch;
        }

        public ShopDialogueData Pick(ShopDialogueType type)
        {
            EnsureLoaded();

            if (!_byType.TryGetValue(type, out List<ShopDialogueData> bucket) || bucket.Count == 0)
                return null;

            if (bucket.Count == 1)
            {
                _lastPickedIdByType[type] = bucket[0].id;
                return bucket[0];
            }

            _lastPickedIdByType.TryGetValue(type, out int lastId);
            int startIndex = Random.Range(0, bucket.Count);
            for (int i = 0; i < bucket.Count; i++)
            {
                ShopDialogueData candidate = bucket[(startIndex + i) % bucket.Count];
                if (candidate.id != lastId)
                {
                    _lastPickedIdByType[type] = candidate.id;
                    return candidate;
                }
            }

            ShopDialogueData fallback = bucket[startIndex];
            _lastPickedIdByType[type] = fallback.id;
            return fallback;
        }

        private void EnsureLoaded()
        {
            bool hasDataManager = DataManager.Instance != null && DataManager.Instance.IsDataLoaded;
            if (_loaded && (_loadedFromDataManager || !hasDataManager))
                return;

            _byType.Clear();

            if (hasDataManager)
            {
                List<ShopDialogueData> entries = DataManager.Instance.GetAllData<ShopDialogueData>("ShopDialogue");
                AddEntries(entries);
                _loaded = true;
                _loadedFromDataManager = true;
                return;
            }

#if UNITY_EDITOR
            string jsonPath = System.IO.Path.Combine(Application.dataPath, "Data/Json/ShopDialogue.json");
            if (System.IO.File.Exists(jsonPath))
            {
                string json = System.IO.File.ReadAllText(jsonPath);
                ShopDialogueDataList parsed = JsonUtility.FromJson<ShopDialogueDataList>(json);
                if (parsed != null)
                    AddEntries(parsed.GetList());
                _loaded = _byType.Count > 0;
            }
#endif
        }

        private void AddEntries(List<ShopDialogueData> entries)
        {
            if (entries == null) return;

            for (int i = 0; i < entries.Count; i++)
            {
                ShopDialogueData entry = entries[i];
                if (entry == null) continue;

                if (!_byType.TryGetValue(entry.type, out List<ShopDialogueData> list))
                {
                    list = new List<ShopDialogueData>();
                    _byType[entry.type] = list;
                }
                list.Add(entry);
            }
        }
    }
}
