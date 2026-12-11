using System.Collections.Generic;
using Scavenger.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 인게임 일시정지 화면의 '작전 개요' 탭을 담당합니다.
    /// 현재 스테이지 정보, 획득 가능 주요 아이템, 주요 위협 적군을 표시합니다.
    /// </summary>
    public class IngamePauseOverviewPanel : MonoBehaviour
    {
        private const float SLOT_SIZE = 88f;

        [Header("Stage Info")]
        [SerializeField] private TMP_Text stageTitleText;
        [SerializeField] private TMP_Text stageDescriptionText;

        [Header("Rewards & Enemies")]
        [SerializeField] private GameObject rewardsSectionObject;
        [SerializeField] private Transform rewardsRowContainer;
        [SerializeField] private GameObject enemiesSectionObject;
        [SerializeField] private Transform enemiesRowContainer;
        [SerializeField] private ItemSlotWrapper slotPrefab;

        private readonly List<ItemSlotWrapper> _rewardSlots = new List<ItemSlotWrapper>();
        private readonly List<ItemSlotWrapper> _enemySlots = new List<ItemSlotWrapper>();

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshUI;
            LocalizationManager.OnLanguageChanged += RefreshUI;
            RefreshUI();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshUI;
        }

        public void RefreshUI()
        {
            if (DataManager.Instance == null) return;

            StageData stageData = DataManager.Instance.GetData<StageData>("Stage", ResolveCurrentStageId());
            if (stageData == null) return;

            if (stageTitleText != null)
            {
                LocalizedText.ApplyFont(stageTitleText);
                stageTitleText.text = stageData.GetLocalizedName();
            }

            if (stageDescriptionText != null)
            {
                LocalizedText.ApplyFont(stageDescriptionText);
                stageDescriptionText.text = stageData.GetLocalizedDesc();
            }

            int rewardCount = RefreshRewardSlots(stageData);
            if (rewardsSectionObject != null)
            {
                rewardsSectionObject.SetActive(rewardCount > 0);
            }

            int enemyCount = RefreshEnemySlots(stageData);
            if (enemiesSectionObject != null)
            {
                enemiesSectionObject.SetActive(enemyCount > 0);
            }
        }

        private static int ResolveCurrentStageId()
        {
            return SceneTransitionManager.ResolveCurrentStageId();
        }

        private int RefreshRewardSlots(StageData stageData)
        {
            if (rewardsRowContainer == null) return 0;

            CacheExistingSlotsIfNeeded(rewardsRowContainer, _rewardSlots);

            int count = stageData.mainRewards != null ? stageData.mainRewards.Length : 0;
            int validIndex = 0;

            for (int i = 0; i < count; i++)
            {
                int itemId = stageData.mainRewards[i];
                if (itemId <= 0) continue;

                ItemData itemData = DataManager.Instance.GetData<ItemData>("Item", itemId);
                if (itemData == null) continue;

                Sprite icon = !string.IsNullOrEmpty(itemData.uiResource) && SpriteManager.Instance != null
                    ? SpriteManager.Instance.LoadSprite(itemData.uiResource)
                    : null;

                ItemSlotWrapper slot = GetOrCreateSlot(rewardsRowContainer, _rewardSlots, validIndex);
                if (slot != null)
                {
                    slot.gameObject.SetActive(true);
                    // 인게임에서는 OutGameUIManager가 없으므로 아이템 상세 팝업 비활성화(0)
                    slot.SetIconOnlyData(icon, 0);
                    validIndex++;
                }
            }

            HideUnusedSlots(_rewardSlots, validIndex);
            return validIndex;
        }

        private int RefreshEnemySlots(StageData stageData)
        {
            if (enemiesRowContainer == null) return 0;

            CacheExistingSlotsIfNeeded(enemiesRowContainer, _enemySlots);

            int count = stageData.mainEnemies != null ? stageData.mainEnemies.Length : 0;
            int validIndex = 0;

            for (int i = 0; i < count; i++)
            {
                int enemyId = stageData.mainEnemies[i];
                if (enemyId <= 0) continue;

                EnemyData enemyData = DataManager.Instance.GetData<EnemyData>("Enemy", enemyId);
                if (enemyData == null) continue;

                Sprite icon = !string.IsNullOrEmpty(enemyData.icon) && SpriteManager.Instance != null
                    ? SpriteManager.Instance.LoadSprite(enemyData.icon)
                    : null;

                ItemSlotWrapper slot = GetOrCreateSlot(enemiesRowContainer, _enemySlots, validIndex);
                if (slot != null)
                {
                    slot.gameObject.SetActive(true);
                    slot.SetIconOnlyData(icon, 0);
                    validIndex++;
                }
            }

            HideUnusedSlots(_enemySlots, validIndex);
            return validIndex;
        }

        private static void CacheExistingSlotsIfNeeded(Transform container, List<ItemSlotWrapper> pool)
        {
            pool.RemoveAll(s => s == null);
            if (pool.Count > 0 || container == null) return;

            for (int i = 0; i < container.childCount; i++)
            {
                var slot = container.GetChild(i).GetComponent<ItemSlotWrapper>();
                if (slot != null)
                {
                    ConfigureSlotSize(slot);
                    pool.Add(slot);
                }
            }
        }

        private ItemSlotWrapper GetOrCreateSlot(Transform container, List<ItemSlotWrapper> pool, int index)
        {
            if (index < pool.Count && pool[index] != null)
            {
                return pool[index];
            }

            if (slotPrefab == null)
            {
                slotPrefab = Resources.Load<ItemSlotWrapper>("UIPrefabs/Node/ItemSlotWrapper");
                if (slotPrefab == null) return null;
            }

            ItemSlotWrapper inst = Instantiate(slotPrefab, container);
            inst.name = $"ItemSlotWrapper ({index})";
            ConfigureSlotSize(inst);
            pool.Add(inst);
            return inst;
        }

        private static void HideUnusedSlots(List<ItemSlotWrapper> pool, int validCount)
        {
            for (int i = validCount; i < pool.Count; i++)
            {
                if (pool[i] != null)
                {
                    pool[i].gameObject.SetActive(false);
                }
            }
        }

        private static void ConfigureSlotSize(ItemSlotWrapper slot)
        {
            if (slot == null) return;

            if (slot.transform is RectTransform rt)
            {
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(SLOT_SIZE, SLOT_SIZE);
            }

            var le = slot.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredWidth = SLOT_SIZE;
                le.preferredHeight = SLOT_SIZE;
                le.minWidth = SLOT_SIZE;
                le.minHeight = SLOT_SIZE;
            }
        }
    }
}
