using System.Collections.Generic;

namespace Scavenger.UI
{
    public static class CharacterLevelUpCostCalculator
    {
        private static readonly int[] DefaultManualItemIds = { 4, 5, 6, 7 };

        public static int[] GetOrderedExpBookItemIds()
        {
            if (DataManager.Instance == null) return DefaultManualItemIds;

            var levels = DataManager.Instance.GetAllData<LevelData>("Level");
            if (levels == null || levels.Count == 0) return DefaultManualItemIds;

            levels.Sort((a, b) => a.level.CompareTo(b.level));
            var ordered = new List<int>(4);
            foreach (var levelData in levels)
            {
                if (levelData != null && levelData.requiredItemId > 0 && !ordered.Contains(levelData.requiredItemId))
                {
                    ordered.Add(levelData.requiredItemId);
                }
            }

            return ordered.Count > 0 ? ordered.ToArray() : DefaultManualItemIds;
        }

        public static Dictionary<int, int> CalculateCosts(int currentLevel, int currentExp, int targetLevel)
        {
            var totalCosts = new Dictionary<int, int>();
            if (DataManager.Instance == null || targetLevel <= currentLevel) return totalCosts;

            int simulatedExp = currentExp;
            for (int i = currentLevel; i < targetLevel; i++)
            {
                var levelData = DataManager.Instance.GetData<LevelData>("Level", i);
                if (levelData == null) continue;

                int expNeeded = levelData.requiredExp - simulatedExp;
                if (expNeeded > 0)
                {
                    int reqItemId = levelData.requiredItemId;
                    if (reqItemId == 0) continue;

                    var itemData = DataManager.Instance.GetData<ItemData>("Item", reqItemId);
                    if (itemData == null || itemData.serverFunc != 1 || itemData.serverValue <= 0) continue;

                    int expPerItem = itemData.serverValue;
                    int itemsNeeded = (expNeeded + expPerItem - 1) / expPerItem;

                    if (totalCosts.TryGetValue(reqItemId, out int existing))
                        totalCosts[reqItemId] = existing + itemsNeeded;
                    else
                        totalCosts[reqItemId] = itemsNeeded;

                    simulatedExp += itemsNeeded * expPerItem;
                }

                simulatedExp -= levelData.requiredExp;
            }

            return totalCosts;
        }

        public static bool CanAfford(Dictionary<int, int> costs)
        {
            if (costs == null) return false;
            var userData = UserDataManager.Instance;
            if (userData == null) return false;

            foreach (var kvp in costs)
            {
                if (kvp.Value <= 0) continue;
                if (userData.GetGameItemAmount(kvp.Key) < kvp.Value)
                {
                    return false;
                }
            }

            return true;
        }

        public static int CalculateMaxAffordableLevel(int currentLevel, int currentExp, int maxLevel)
        {
            int bestLevel = currentLevel;
            for (int target = currentLevel + 1; target <= maxLevel; target++)
            {
                var costs = CalculateCosts(currentLevel, currentExp, target);
                if (!CanAfford(costs))
                {
                    break;
                }
                bestLevel = target;
            }

            return bestLevel;
        }
    }
}
