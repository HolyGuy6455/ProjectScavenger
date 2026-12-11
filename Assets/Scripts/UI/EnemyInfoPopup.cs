using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    public class EnemyInfoPopup : MonoBehaviour
    {
        [Header("적 정보")]
        [SerializeField] private GameObject enemyInfoRoot;
        [SerializeField] private Image enemyIconImage;
        [SerializeField] private FigmaImage enemyIconFrame;
        [SerializeField] private TextMeshProUGUI enemyNameText;
        [SerializeField] private TextMeshProUGUI enemyDescriptionText;
        [SerializeField] private TextMeshProUGUI categoryText;

        [Header("주요 전리품")]
        [SerializeField] private GameObject dropSectionRoot;
        [SerializeField] private Transform dropSlotsContainer;
        [SerializeField] private ItemSlotWrapper dropSlotPrefab;

        [Header("출현 구역")]
        [SerializeField] private GameObject locationSectionRoot;
        [SerializeField] private ItemInfoShortcutNode locationNodeTemplate;

        private const float DropSlotSize = 72f;
        private const int MaxPreviewDropCount = 5;
        private const float PopupAccentedStrokeWidth = 2.5f;
        private const float PopupFillTintStrength = 0.14f;

        private static readonly Color BossBorderColor = new Color(0.86f, 0.28f, 0.25f, 0.94f);
        private static readonly Color BossTintColor = new Color(0.82f, 0.22f, 0.20f, 1f);

        private FigmaFrameVisualBackup _iconFrameBackup;
        private readonly List<ItemSlotWrapper> _dropSlots = new List<ItemSlotWrapper>();
        private readonly List<ItemInfoShortcutNode> _locationNodes = new List<ItemInfoShortcutNode>();
        private readonly List<int> _previewDropIdsBuffer = new List<int>(MaxPreviewDropCount);
        private readonly List<StageData> _appearanceStagesBuffer = new List<StageData>(4);

        private int _enemyId;
        private EnemyData _enemyData;
        private Coroutine _loadingRoutine;

        public int CurrentEnemyId => _enemyId;

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += RefreshUI;
            RefreshUI();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshUI;
            StopWaitingForData();
        }

        public void Open(int enemyId)
        {
            SetEnemyForNextOpen(enemyId);
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
            else
            {
                RefreshUI();
            }
        }

        public void SetEnemyForNextOpen(int enemyId)
        {
            _enemyId = enemyId;
        }

        public void RefreshUI()
        {
            if (_enemyId <= 0)
            {
                StopWaitingForData();
                ClearDisplay();
                return;
            }

            if (DataManager.Instance == null || !DataManager.Instance.IsDataLoaded)
            {
                ClearDisplay();
                if (isActiveAndEnabled && _loadingRoutine == null)
                {
                    _loadingRoutine = StartCoroutine(WaitForData());
                }
                return;
            }

            StopWaitingForData();
            _enemyData = DataManager.Instance.GetData<EnemyData>("Enemy", _enemyId);
            if (_enemyData == null)
            {
                ClearDisplay();
                return;
            }

            if (enemyInfoRoot != null) enemyInfoRoot.SetActive(true);

            ApplyBossFrameVisual(_enemyData.HasTag("Boss"));

            if (enemyNameText != null)
            {
                LocalizedText.ApplyFont(enemyNameText);
                enemyNameText.text = _enemyData.GetLocalizedName() ?? string.Empty;
            }

            if (enemyDescriptionText != null)
            {
                LocalizedText.ApplyFont(enemyDescriptionText);
                KeywordRichTextFormatter.ApplyTo(enemyDescriptionText, _enemyData.GetLocalizedDesc() ?? string.Empty);
            }

            if (categoryText != null)
            {
                LocalizedText.ApplyFont(categoryText);
                categoryText.text = _enemyData.GetLocalizedCategoryText() ?? string.Empty;
            }

            if (enemyIconImage != null)
            {
                Sprite icon = !string.IsNullOrEmpty(_enemyData.icon)
                    ? SpriteManager.Instance.LoadSprite(_enemyData.icon)
                    : null;
                enemyIconImage.sprite = icon;
                enemyIconImage.enabled = icon != null;
            }

            RefreshDropItems();
            RefreshAppearanceStages();
        }

        private void RefreshDropItems()
        {
            if (dropSectionRoot == null || dropSlotsContainer == null) return;

            CacheExistingDropSlotsIfNeeded();
            _previewDropIdsBuffer.Clear();
            if (_enemyData != null)
            {
                CollectPreviewDropItemIds(_enemyData.lootTable, _previewDropIdsBuffer, MaxPreviewDropCount);
            }

            int visibleCount = 0;
            for (int i = 0; i < _previewDropIdsBuffer.Count; i++)
            {
                int itemId = _previewDropIdsBuffer[i];
                ItemData itemData = DataManager.Instance.GetData<ItemData>("Item", itemId);
                if (itemData == null) continue;

                ItemSlotWrapper slot = GetOrCreateDropSlot(visibleCount);
                if (slot == null) break;

                Sprite icon = !string.IsNullOrEmpty(itemData.uiResource)
                    ? SpriteManager.Instance.LoadSprite(itemData.uiResource)
                    : null;
                slot.gameObject.SetActive(true);
                slot.SetIconOnlyData(icon, itemData.id);
                visibleCount++;
            }

            for (int i = visibleCount; i < _dropSlots.Count; i++)
            {
                if (_dropSlots[i] != null)
                {
                    _dropSlots[i].gameObject.SetActive(false);
                }
            }

            dropSectionRoot.SetActive(visibleCount > 0);
        }

        private void RefreshAppearanceStages()
        {
            if (locationSectionRoot == null || locationNodeTemplate == null) return;
            if (_locationNodes.Count == 0) _locationNodes.Add(locationNodeTemplate);

            _appearanceStagesBuffer.Clear();
            if (_enemyId > 0 && DataManager.Instance != null)
            {
                List<StageData> allStages = DataManager.Instance.GetAllData<StageData>("Stage");
                if (allStages != null)
                {
                    for (int i = 0; i < allStages.Count; i++)
                    {
                        StageData stage = allStages[i];
                        if (stage == null || stage.mainEnemies == null) continue;

                        for (int j = 0; j < stage.mainEnemies.Length; j++)
                        {
                            if (stage.mainEnemies[j] == _enemyId)
                            {
                                _appearanceStagesBuffer.Add(stage);
                                break;
                            }
                        }
                    }

                    _appearanceStagesBuffer.Sort((a, b) => a.id.CompareTo(b.id));
                }
            }

            int visibleCount = 0;
            for (int i = 0; i < _appearanceStagesBuffer.Count; i++)
            {
                if (visibleCount == _locationNodes.Count)
                {
                    _locationNodes.Add(Instantiate(locationNodeTemplate, locationNodeTemplate.transform.parent));
                }

                ItemInfoShortcutNode node = _locationNodes[visibleCount++];
                node.SetupStageAppearance(_appearanceStagesBuffer[i].id);
                node.gameObject.SetActive(true);
            }

            for (int i = visibleCount; i < _locationNodes.Count; i++)
            {
                if (_locationNodes[i] != null)
                {
                    _locationNodes[i].gameObject.SetActive(false);
                }
            }

            locationSectionRoot.SetActive(visibleCount > 0);
        }

        public static void CollectPreviewDropItemIds(int lootTableId, List<int> results, int maxCount)
        {
            results.Clear();
            if (lootTableId <= 0 || maxCount <= 0 || DataManager.Instance == null) return;

            LootData lootData = DataManager.Instance.GetData<LootData>("Loot", lootTableId);
            if (lootData == null || lootData.itemRef == null) return;

            HashSet<int> seenIds = new HashSet<int>();
            List<string> uniqueTags = new List<string>();
            HashSet<string> seenTags = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            // Pass 1: 확정/직접 지정 아이템 ID 우선 추가
            for (int i = 0; i < lootData.itemRef.Length; i++)
            {
                string refValue = lootData.itemRef[i]?.Trim();
                if (string.IsNullOrEmpty(refValue) || refValue == "0") continue;

                if (int.TryParse(refValue, out int itemId))
                {
                    if (itemId > 0
                        && seenIds.Add(itemId)
                        && DataManager.Instance.GetData<ItemData>("Item", itemId) != null)
                    {
                        results.Add(itemId);
                        if (results.Count >= maxCount) return;
                    }
                }
                else if (seenTags.Add(refValue))
                {
                    uniqueTags.Add(refValue);
                }
            }

            if (uniqueTags.Count == 0 || results.Count >= maxCount) return;

            // Pass 2: 태그 기반 드롭은 각 태그의 대표 아이템을 라운드로빈으로 수집
            List<List<ItemData>> tagItemLists = new List<List<ItemData>>(uniqueTags.Count);
            int maxTagListCount = 0;
            for (int i = 0; i < uniqueTags.Count; i++)
            {
                List<ItemData> tagItems = DataManager.Instance.GetItemsByTag(uniqueTags[i]);
                if (tagItems != null && tagItems.Count > 0)
                {
                    tagItemLists.Add(tagItems);
                    if (tagItems.Count > maxTagListCount) maxTagListCount = tagItems.Count;
                }
            }

            for (int itemIdx = 0; itemIdx < maxTagListCount && results.Count < maxCount; itemIdx++)
            {
                for (int tagIdx = 0; tagIdx < tagItemLists.Count && results.Count < maxCount; tagIdx++)
                {
                    List<ItemData> tagItems = tagItemLists[tagIdx];
                    if (itemIdx >= tagItems.Count) continue;

                    ItemData candidate = tagItems[itemIdx];
                    if (candidate == null || candidate.id <= 0) continue;
                    if (!seenIds.Add(candidate.id)) continue;

                    results.Add(candidate.id);
                }
            }
        }

        private void CacheExistingDropSlotsIfNeeded()
        {
            _dropSlots.RemoveAll(s => s == null);
            if (_dropSlots.Count > 0 || dropSlotsContainer == null) return;

            for (int i = 0; i < dropSlotsContainer.childCount; i++)
            {
                ItemSlotWrapper slot = dropSlotsContainer.GetChild(i).GetComponent<ItemSlotWrapper>();
                if (slot != null)
                {
                    ConfigureDropSlotSize(slot);
                    _dropSlots.Add(slot);
                }
            }
        }

        private ItemSlotWrapper GetOrCreateDropSlot(int index)
        {
            if (index < _dropSlots.Count && _dropSlots[index] != null)
            {
                return _dropSlots[index];
            }

            if (dropSlotPrefab == null)
            {
                dropSlotPrefab = Resources.Load<ItemSlotWrapper>("UIPrefabs/Node/ItemSlotWrapper");
                if (dropSlotPrefab == null) return null;
            }

            ItemSlotWrapper inst = Instantiate(dropSlotPrefab, dropSlotsContainer);
            inst.name = $"DropSlot ({index})";
            ConfigureDropSlotSize(inst);
            _dropSlots.Add(inst);
            return inst;
        }

        private static void ConfigureDropSlotSize(ItemSlotWrapper slot)
        {
            if (slot == null) return;

            if (slot.transform is RectTransform rt)
            {
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(DropSlotSize, DropSlotSize);
            }

            LayoutElement le = slot.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.preferredWidth = DropSlotSize;
                le.preferredHeight = DropSlotSize;
                le.minWidth = DropSlotSize;
                le.minHeight = DropSlotSize;
            }
        }

        private IEnumerator WaitForData()
        {
            while (DataManager.Instance == null || !DataManager.Instance.IsDataLoaded)
            {
                yield return null;
            }

            _loadingRoutine = null;
            RefreshUI();
        }

        private void StopWaitingForData()
        {
            if (_loadingRoutine == null) return;
            StopCoroutine(_loadingRoutine);
            _loadingRoutine = null;
        }

        private void EnsureIconFrame()
        {
            if (enemyIconFrame == null && enemyIconImage != null && enemyIconImage.transform.parent != null)
            {
                enemyIconFrame = enemyIconImage.transform.parent.GetComponent<FigmaImage>();
            }
            _iconFrameBackup.CaptureIfNeeded(enemyIconFrame);
        }

        private void ApplyBossFrameVisual(bool isBoss)
        {
            EnsureIconFrame();
            if (enemyIconFrame == null) return;

            _iconFrameBackup.CaptureIfNeeded(enemyIconFrame);
            if (!isBoss)
            {
                enemyIconFrame.StrokeColor = _iconFrameBackup.StrokeColor;
                enemyIconFrame.FillColor = _iconFrameBackup.FillColor;
                enemyIconFrame.StrokeWidth = _iconFrameBackup.StrokeWidth;
                return;
            }

            enemyIconFrame.StrokeColor = BossBorderColor;
            Color blended = Color.Lerp(_iconFrameBackup.FillColor, BossTintColor, PopupFillTintStrength);
            blended.a = _iconFrameBackup.FillColor.a;
            enemyIconFrame.FillColor = blended;
            enemyIconFrame.StrokeWidth = Mathf.Max(_iconFrameBackup.StrokeWidth, PopupAccentedStrokeWidth);
        }

        private void ClearDisplay()
        {
            _enemyData = null;
            ApplyBossFrameVisual(false);
            RefreshDropItems();
            RefreshAppearanceStages();
            if (enemyNameText != null) enemyNameText.text = string.Empty;
            if (enemyDescriptionText != null) enemyDescriptionText.text = string.Empty;
            if (categoryText != null) categoryText.text = string.Empty;
            if (enemyIconImage != null)
            {
                enemyIconImage.sprite = null;
                enemyIconImage.enabled = false;
            }
            if (enemyInfoRoot != null) enemyInfoRoot.SetActive(false);
        }
    }
}
