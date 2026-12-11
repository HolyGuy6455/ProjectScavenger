using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 루트 테이블 추첨 및 희귀도 기반 2단계 태그 드랍 판정을 담당하는 공용 헬퍼입니다.
/// </summary>
public static class LootResolver
{
    public const int CommonWeight = 60;
    public const int UncommonWeight = 25;
    public const int RareWeight = 10;
    public const int LegendaryWeight = 5;

    public static int GetRarityWeight(ItemRarity rarity)
    {
        return rarity switch
        {
            ItemRarity.Common => CommonWeight,
            ItemRarity.Uncommon => UncommonWeight,
            ItemRarity.Rare => RareWeight,
            ItemRarity.Legendary => LegendaryWeight,
            _ => CommonWeight
        };
    }

    public static void RollLootTable(int lootTableId, List<int> results, int maxCount = int.MaxValue)
    {
        results.Clear();
        if (lootTableId <= 0 || maxCount <= 0 || DataManager.Instance == null) return;

        LootData lootData = DataManager.Instance.GetData<LootData>("Loot", lootTableId);
        if (lootData == null || lootData.itemRef == null || lootData.chance == null) return;

        for (int i = 0; i < lootData.itemRef.Length; i++)
        {
            if (results.Count >= maxCount) break;

            string refValue = lootData.itemRef[i];
            if (string.IsNullOrEmpty(refValue) || refValue == "0") continue;

            // 확률 배열이 짧으면 100%(1000)로 간주합니다.
            int chance = i < lootData.chance.Length ? lootData.chance[i] : 1000;

            // 0 ~ 999의 난수와 비교합니다. (예: 500 = 50%, 1000 = 100%)
            if (Random.Range(0, 1000) >= chance) continue;

            if (TryResolveItemRef(refValue, out int itemId))
            {
                results.Add(itemId);
            }
        }
    }

    public static bool TryResolveItemRef(string refValue, out int itemId)
    {
        if (string.IsNullOrEmpty(refValue) || refValue == "0")
        {
            itemId = 0;
            return false;
        }

        if (int.TryParse(refValue, out int directId))
        {
            if (directId > 0)
            {
                itemId = directId;
                return true;
            }

            itemId = 0;
            return false;
        }

        return TryRollItemIdByTag(refValue, out itemId);
    }

    public static bool TryRollItemIdByTag(string tag, out int itemId)
    {
        if (DataManager.Instance == null)
        {
            itemId = 0;
            return false;
        }

        List<ItemData> tagItems = DataManager.Instance.GetItemsByTag(tag);
        if (tagItems == null || tagItems.Count == 0)
        {
            Debug.LogWarning($"[LootResolver] 기획 데이터 오류: '{tag}' 태그를 가진 아이템을 찾을 수 없습니다.");
            itemId = 0;
            return false;
        }

        return TryRollItemIdFromCandidates(tagItems, out itemId);
    }

    public static bool TryRollItemIdFromCandidates(IReadOnlyList<ItemData> candidates, out int itemId)
    {
        if (candidates == null || candidates.Count == 0)
        {
            itemId = 0;
            return false;
        }

        bool hasCommon = false;
        bool hasUncommon = false;
        bool hasRare = false;
        bool hasLegendary = false;

        for (int i = 0; i < candidates.Count; i++)
        {
            ItemData candidate = candidates[i];
            if (candidate == null) continue;

            switch (candidate.Rarity)
            {
                case ItemRarity.Common:
                    hasCommon = true;
                    break;
                case ItemRarity.Uncommon:
                    hasUncommon = true;
                    break;
                case ItemRarity.Rare:
                    hasRare = true;
                    break;
                case ItemRarity.Legendary:
                    hasLegendary = true;
                    break;
            }
        }

        // 후보군에 실제로 존재하는 희귀도 티어들만 합산하여 재정규화합니다.
        int totalWeight = (hasCommon ? CommonWeight : 0)
                        + (hasUncommon ? UncommonWeight : 0)
                        + (hasRare ? RareWeight : 0)
                        + (hasLegendary ? LegendaryWeight : 0);

        if (totalWeight <= 0)
        {
            itemId = 0;
            return false;
        }

        int roll = Random.Range(0, totalWeight);
        ItemRarity selectedRarity = SelectRarityFromRoll(roll, hasCommon, hasUncommon, hasRare, hasLegendary);

        int matchCount = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            ItemData candidate = candidates[i];
            if (candidate != null && candidate.Rarity == selectedRarity)
            {
                matchCount++;
            }
        }

        if (matchCount <= 0)
        {
            itemId = 0;
            return false;
        }

        int targetIndex = Random.Range(0, matchCount);
        int currentMatch = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            ItemData candidate = candidates[i];
            if (candidate != null && candidate.Rarity == selectedRarity)
            {
                if (currentMatch == targetIndex)
                {
                    itemId = candidate.id;
                    return true;
                }
                currentMatch++;
            }
        }

        itemId = 0;
        return false;
    }

    private static ItemRarity SelectRarityFromRoll(int roll, bool hasCommon, bool hasUncommon, bool hasRare, bool hasLegendary)
    {
        if (hasCommon)
        {
            if (roll < CommonWeight) return ItemRarity.Common;
            roll -= CommonWeight;
        }
        if (hasUncommon)
        {
            if (roll < UncommonWeight) return ItemRarity.Uncommon;
            roll -= UncommonWeight;
        }
        if (hasRare)
        {
            if (roll < RareWeight) return ItemRarity.Rare;
        }
        return hasLegendary ? ItemRarity.Legendary : ItemRarity.Common;
    }
}
