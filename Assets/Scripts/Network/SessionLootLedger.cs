using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.Network
{
    /// <summary>
    /// 매치 중 서버가 각 클라이언트에게 개인 루팅으로 내려준 아이템 누적 수량을 메모리에 보관하는 휘발성 원장입니다.
    /// 디스크나 DB에 저장하지 않으며, 세션/프로세스 종료 시 자동으로 소멸합니다.
    /// </summary>
    public static class SessionLootLedger
    {
        private static readonly object _gate = new object();
        private static readonly Dictionary<ulong, int> _userIdByClientId = new Dictionary<ulong, int>();
        private static readonly Dictionary<ulong, Dictionary<int, int>> _lootByClientId = new Dictionary<ulong, Dictionary<int, int>>();
        private static bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitOnLoad()
        {
            Reset();
        }

        public static void EnsureInitialized()
        {
            lock (_gate)
            {
                if (_subscribed) return;

                ItemInstanceManager.OnServerPersonalLootGranted -= HandleServerPersonalLootGranted;
                ItemInstanceManager.OnServerPersonalLootGranted += HandleServerPersonalLootGranted;
                _subscribed = true;
            }
        }

        public static void Reset()
        {
            lock (_gate)
            {
                _userIdByClientId.Clear();
                _lootByClientId.Clear();
            }
            EnsureInitialized();
        }

        public static void BindClientUser(ulong clientId, int userId)
        {
            if (userId <= 0) return;

            EnsureInitialized();
            lock (_gate)
            {
                _userIdByClientId[clientId] = userId;
            }
        }

        public static bool TryGetUserId(ulong clientId, out int userId)
        {
            lock (_gate)
            {
                return _userIdByClientId.TryGetValue(clientId, out userId);
            }
        }

        public static void RecordGrant(ulong clientId, int itemId, int quantity)
        {
            if (itemId <= 0 || quantity <= 0) return;

            lock (_gate)
            {
                if (!_lootByClientId.TryGetValue(clientId, out var items))
                {
                    items = new Dictionary<int, int>();
                    _lootByClientId[clientId] = items;
                }

                items[itemId] = items.TryGetValue(itemId, out int existing)
                    ? existing + quantity
                    : quantity;
            }
        }

        public static int GetTotalGrantedCountForClient(ulong clientId, int itemId)
        {
            if (itemId <= 0) return 0;

            lock (_gate)
            {
                if (_lootByClientId.TryGetValue(clientId, out var items)
                    && items.TryGetValue(itemId, out int count))
                {
                    return count;
                }
                return 0;
            }
        }

        public static Dictionary<int, int> GetGrantedItemsForClient(ulong clientId)
        {
            lock (_gate)
            {
                if (!_lootByClientId.TryGetValue(clientId, out var items))
                {
                    return new Dictionary<int, int>();
                }
                return new Dictionary<int, int>(items);
            }
        }

        public static Dictionary<int, int> GetGrantedItemsForUser(int userId)
        {
            var result = new Dictionary<int, int>();
            if (userId <= 0) return result;

            lock (_gate)
            {
                foreach (var kvp in _userIdByClientId)
                {
                    if (kvp.Value != userId) continue;
                    if (!_lootByClientId.TryGetValue(kvp.Key, out var clientItems)) continue;

                    MergeItemCounts(result, clientItems);
                }
            }
            return result;
        }

        public static Dictionary<int, Dictionary<int, int>> BuildSnapshotByUserId()
        {
            var snapshot = new Dictionary<int, Dictionary<int, int>>();

            lock (_gate)
            {
                foreach (var kvp in _lootByClientId)
                {
                    if (!_userIdByClientId.TryGetValue(kvp.Key, out int userId) || userId <= 0)
                    {
                        continue;
                    }

                    if (!snapshot.TryGetValue(userId, out var userItems))
                    {
                        userItems = new Dictionary<int, int>();
                        snapshot[userId] = userItems;
                    }

                    MergeItemCounts(userItems, kvp.Value);
                }
            }

            return snapshot;
        }

        private static void HandleServerPersonalLootGranted(ulong clientId, int itemId, int quantity)
        {
            RecordGrant(clientId, itemId, quantity);
        }

        private static void MergeItemCounts(Dictionary<int, int> target, Dictionary<int, int> source)
        {
            foreach (var itemKvp in source)
            {
                target[itemKvp.Key] = target.TryGetValue(itemKvp.Key, out int existing)
                    ? existing + itemKvp.Value
                    : itemKvp.Value;
            }
        }
    }
}
