using System;
using System.Collections.Generic;
using Scavenger.Network;
using Scavenger.Story;
using Scavenger.UI;
using UnityEngine;

namespace Scavenger.RedDot
{
    public sealed class RedDotManager : MonoBehaviour
    {
        private static RedDotManager _instance;
        private static bool _quitting;

        public static bool HasInstance => _instance != null;
        public static RedDotManager Instance
        {
            get
            {
                if (_instance == null && !_quitting)
                    _instance = new GameObject(nameof(RedDotManager)).AddComponent<RedDotManager>();
                return _instance;
            }
        }

        private readonly Dictionary<RedDotCategory, IRedDotEvaluator> _evaluators
            = new Dictionary<RedDotCategory, IRedDotEvaluator>();
        private readonly Dictionary<RedDotNodeKey, int> _nodeCounts
            = new Dictionary<RedDotNodeKey, int>();
        private readonly Dictionary<RedDotNodeKey, int> _scratchLeaves
            = new Dictionary<RedDotNodeKey, int>();
        private readonly Dictionary<RedDotNodeKey, int> _scratchAggregated
            = new Dictionary<RedDotNodeKey, int>();
        private readonly List<RedDotNodeKey> _scratchKeys = new List<RedDotNodeKey>();
        private readonly List<RedDotNodeKey> _changedKeys = new List<RedDotNodeKey>();

        private NetworkAuthManager _boundAuth;
        private UserDataManager _boundUserData;
        private StoryProgressManager _boundStoryProgress;
        private OutGameUIManager _boundOutGameUI;
        private FriendManager _boundFriendManager;

        public IRedDotSeenStore SeenStore { get; private set; }

        public event Action<RedDotNodeKey, int> OnNodeChanged;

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

            SeenStore = new ServerRedDotSeenStore();
            SeenStore.OnSeenStatesUpdated += HandleSeenStatesUpdated;

            RegisterEvaluator(new QuestRedDotEvaluator());
            RegisterEvaluator(new StoryRedDotEvaluator());
            RegisterEvaluator(new ShopRedDotEvaluator());
            RegisterEvaluator(new FriendRedDotEvaluator());
            EnsureBound();
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
        }

        private void OnDestroy()
        {
            if (SeenStore != null)
            {
                SeenStore.OnSeenStatesUpdated -= HandleSeenStatesUpdated;
            }

            UnbindSources();

            if (_instance == this)
                _instance = null;
        }

        public void RegisterEvaluator(IRedDotEvaluator evaluator)
        {
            if (evaluator == null || evaluator.Category == RedDotCategory.None) return;
            _evaluators[evaluator.Category] = evaluator;
            Recalculate(evaluator.Category);
        }

        public void EnsureBound(OutGameUIManager uiManager = null)
        {
            var auth = NetworkAuthManager.Instance;
            if (_boundAuth != auth)
            {
                if (_boundAuth != null) _boundAuth.OnLoginComplete -= HandleLoginComplete;
                _boundAuth = auth;
                if (_boundAuth != null) _boundAuth.OnLoginComplete += HandleLoginComplete;
            }

            var userData = UserDataManager.Instance;
            if (_boundUserData != userData)
            {
                if (_boundUserData != null)
                {
                    _boundUserData.OnQuestDataUpdated -= HandleQuestDataChanged;
                    _boundUserData.OnItemDataUpdated -= HandleInventoryOrCurrencyChanged;
                    _boundUserData.OnCurrencyDataUpdated -= HandleInventoryOrCurrencyChanged;
                    _boundUserData.OnAllOutGameDataRefreshed -= HandleAllDataRefreshed;
                }
                _boundUserData = userData;
                if (_boundUserData != null)
                {
                    _boundUserData.OnQuestDataUpdated += HandleQuestDataChanged;
                    _boundUserData.OnItemDataUpdated += HandleInventoryOrCurrencyChanged;
                    _boundUserData.OnCurrencyDataUpdated += HandleInventoryOrCurrencyChanged;
                    _boundUserData.OnAllOutGameDataRefreshed += HandleAllDataRefreshed;
                }
            }

            StoryProgressManager story = StoryProgressManager.HasInstance ? StoryProgressManager.Instance : null;
            if (_boundStoryProgress != story)
            {
                if (_boundStoryProgress != null) _boundStoryProgress.OnStoryStatesUpdated -= HandleStoryChanged;
                _boundStoryProgress = story;
                if (_boundStoryProgress != null) _boundStoryProgress.OnStoryStatesUpdated += HandleStoryChanged;
            }

            OutGameUIManager targetUI = uiManager != null ? uiManager : OutGameUIManager.Instance;
            if (_boundOutGameUI != targetUI)
            {
                if (_boundOutGameUI != null) _boundOutGameUI.OnOutGameRefreshed -= HandleOutGameRefreshed;
                _boundOutGameUI = targetUI;
                if (_boundOutGameUI != null) _boundOutGameUI.OnOutGameRefreshed += HandleOutGameRefreshed;
            }

            FriendManager friendManager = FriendManager.HasInstance ? FriendManager.Instance : null;
            if (_boundFriendManager != friendManager)
            {
                if (_boundFriendManager != null) _boundFriendManager.OnOverviewUpdated -= HandleFriendOverviewChanged;
                _boundFriendManager = friendManager;
                if (_boundFriendManager != null) _boundFriendManager.OnOverviewUpdated += HandleFriendOverviewChanged;
            }
        }

        private void UnbindSources()
        {
            if (_boundAuth != null)
            {
                _boundAuth.OnLoginComplete -= HandleLoginComplete;
                _boundAuth = null;
            }

            if (_boundUserData != null)
            {
                _boundUserData.OnQuestDataUpdated -= HandleQuestDataChanged;
                _boundUserData.OnItemDataUpdated -= HandleInventoryOrCurrencyChanged;
                _boundUserData.OnCurrencyDataUpdated -= HandleInventoryOrCurrencyChanged;
                _boundUserData.OnAllOutGameDataRefreshed -= HandleAllDataRefreshed;
                _boundUserData = null;
            }

            if (_boundStoryProgress != null)
            {
                _boundStoryProgress.OnStoryStatesUpdated -= HandleStoryChanged;
                _boundStoryProgress = null;
            }

            if (_boundOutGameUI != null)
            {
                _boundOutGameUI.OnOutGameRefreshed -= HandleOutGameRefreshed;
                _boundOutGameUI = null;
            }

            if (_boundFriendManager != null)
            {
                _boundFriendManager.OnOverviewUpdated -= HandleFriendOverviewChanged;
                _boundFriendManager = null;
            }
        }

        public int GetCount(RedDotNodeKey key)
        {
            return _nodeCounts.TryGetValue(key, out int count) ? count : 0;
        }

        public bool IsActive(RedDotNodeKey key) => GetCount(key) > 0;

        public void MarkSeen(RedDotCategory category, int targetId = 0)
        {
            SeenStore?.MarkSeen(category, targetId);
        }

        public void RecalculateAll()
        {
            EnsureBound();
            foreach (RedDotCategory category in _evaluators.Keys)
            {
                RecalculateCategoryInternal(category);
            }
        }

        public void Recalculate(RedDotCategory category)
        {
            if (category == RedDotCategory.None) return;
            EnsureBound();
            RecalculateCategoryInternal(category);
        }

        private void RecalculateCategoryInternal(RedDotCategory category)
        {
            _scratchLeaves.Clear();
            _scratchAggregated.Clear();
            _changedKeys.Clear();

            if (_evaluators.TryGetValue(category, out IRedDotEvaluator evaluator))
            {
                evaluator.Evaluate(_scratchLeaves);
            }

            foreach (var kv in _scratchLeaves)
            {
                if (kv.Key.Category != category || kv.Value <= 0) continue;

                AddCount(_scratchAggregated, kv.Key, kv.Value);

                if (kv.Key.GroupId != 0 && kv.Key.TargetId != 0)
                {
                    AddCount(_scratchAggregated, RedDotNodeKey.ForGroup(category, kv.Key.GroupId), kv.Value);
                }

                if (kv.Key.GroupId != 0 || kv.Key.TargetId != 0)
                {
                    AddCount(_scratchAggregated, RedDotNodeKey.ForCategory(category), kv.Value);
                }
            }

            _scratchKeys.Clear();
            foreach (var kv in _nodeCounts)
            {
                if (kv.Key.Category == category)
                    _scratchKeys.Add(kv.Key);
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                RedDotNodeKey existingKey = _scratchKeys[i];
                if (!_scratchAggregated.ContainsKey(existingKey))
                {
                    _nodeCounts.Remove(existingKey);
                    _changedKeys.Add(existingKey);
                }
            }

            foreach (var kv in _scratchAggregated)
            {
                if (!_nodeCounts.TryGetValue(kv.Key, out int prev) || prev != kv.Value)
                {
                    _nodeCounts[kv.Key] = kv.Value;
                    _changedKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < _changedKeys.Count; i++)
            {
                RedDotNodeKey key = _changedKeys[i];
                OnNodeChanged?.Invoke(key, GetCount(key));
            }
        }

        private static void AddCount(IDictionary<RedDotNodeKey, int> map, RedDotNodeKey key, int delta)
        {
            map.TryGetValue(key, out int existing);
            map[key] = existing + delta;
        }

        private void HandleLoginComplete(bool success)
        {
            if (!success) return;
            _nodeCounts.Clear();
            SeenStore?.ClearCache();
        }

        private void HandleQuestDataChanged() => Recalculate(RedDotCategory.Quest);

        private void HandleStoryChanged() => Recalculate(RedDotCategory.Story);

        private void HandleInventoryOrCurrencyChanged() => Recalculate(RedDotCategory.Story);

        private void HandleAllDataRefreshed() => RecalculateAll();

        private void HandleOutGameRefreshed() => RecalculateAll();

        private void HandleSeenStatesUpdated() => RecalculateAll();

        private void HandleFriendOverviewChanged() => Recalculate(RedDotCategory.Friend);
    }
}
