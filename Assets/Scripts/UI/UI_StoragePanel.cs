using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using System.Linq;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    public class UI_StoragePanel : MonoBehaviour
    {
        [Header("Grid Setup")]
        [SerializeField] private Transform contentParent; // inventory-slots-grid
        [SerializeField] private GameObject rowPrefab;    // StorageRow 프리팹

        [Header("Dossier Setup (우측 상세정보 영역)")]
        [SerializeField] private GameObject dossierPanel; // selected-item-dossier
        [SerializeField] private Image dossierIconImage;
        [SerializeField] private FigmaImage dossierRarityFrame;
        [SerializeField] private TextMeshProUGUI dossierNameText;
        [SerializeField] private TextMeshProUGUI dossierDescText;
        [SerializeField] private TextMeshProUGUI dossierAmountText;

        [Header("Acquisition Shortcuts (획득 경로)")]
        [SerializeField] private GameObject shortcutRoot;
        [SerializeField] private Transform shortcutListContainer;
        [SerializeField] private ItemInfoShortcutNode shortcutNodePrefab;
        [SerializeField] private ScrollRect shortcutScrollRect;

        private const float DossierAccentedStrokeWidth = 2.5f;
        private const float DossierFillTintStrength = 0.16f;
        private FigmaFrameVisualBackup _dossierRarityFrameBackup;

        [Header("Tabs Setup")]
        [SerializeField] private UI_StorageTab[] tabs;

        [Header("Category & Count")]
        [SerializeField] private TextMeshProUGUI categoryCountText;
        private int maxCapacity = 500;

        private List<GameObject> activeRows = new List<GameObject>();
        private List<UI_StorageItemSlot> allSlots = new List<UI_StorageItemSlot>();
        private readonly List<ItemInfoShortcutNode> _shortcutNodes = new List<ItemInfoShortcutNode>();
        
        private ItemCategory currentCategory = ItemCategory.All;
        private int currentSelectedItemId = 0;
        private ScrollRect _scrollRect;
        private Coroutine _layoutRebuildCoroutine;
        private bool _pendingResetScrollToTop;

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += RefreshUI;
            currentSelectedItemId = 0; // 패널을 처음 열 때 무조건 첫번째 아이템이 선택되도록 초기화
            _pendingResetScrollToTop = true;
            if (tabs != null)
            {
                foreach (var tab in tabs)
                {
                    if (tab != null) tab.Setup(OnTabSelected);
                }
            }

            OnTabSelected(ItemCategory.All); // 처음 열릴 때는 전체 탭 선택 및 초기화
            
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated += RefreshUI;
                UserDataManager.Instance.FetchItemList(); // 최신 아이템 데이터 로드
            }
        }

        private void OnDisable()
        {
            if (_layoutRebuildCoroutine != null)
            {
                StopCoroutine(_layoutRebuildCoroutine);
                _layoutRebuildCoroutine = null;
            }
            LocalizationManager.OnLanguageChanged -= RefreshUI;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated -= RefreshUI;
            }
        }

        public void RefreshUI()
        {
            if (UserDataManager.Instance == null) return;

            // 1. 기존 리스트 초기화
            activeRows.Clear();
            allSlots.Clear();

            // 2. 부모 오브젝트(contentParent)의 모든 자식 삭제 (에디터에 남아있던 더미 삭제)
            if (contentParent != null)
            {
                foreach (Transform child in contentParent)
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }

            // 3. 보유량이 1 이상이고, 현재 선택된 탭 카테고리에 맞는 아이템 리스트 추출
            var items = UserDataManager.Instance.OwnedGameItems
                .Where(kvp => kvp.Value > 0)
                .Where(kvp => 
                {
                    if (currentCategory == ItemCategory.All) return true;
                    ItemData data = DataManager.Instance.GetData<ItemData>("Item", kvp.Key);
                    return data != null && data.Category == currentCategory;
                })
                .ToList();

            if (categoryCountText != null)
            {
                LocalizedText.ApplyFont(categoryCountText);
                categoryCountText.text = $"{GetCategoryName(currentCategory)} ({items.Count} / {maxCapacity})";
            }

            int slotsPerRow = 6;
            int rowCount = Mathf.CeilToInt((float)items.Count / slotsPerRow);
            
            // 최소 1줄 이상 빈 칸이라도 보이게 하고 싶다면 rowCount를 조정 (예: rowCount = Mathf.Max(rowCount, 4))

            for (int i = 0; i < rowCount; i++)
            {
                if (rowPrefab == null || contentParent == null) break;

                GameObject rowObj = Instantiate(rowPrefab, contentParent);
                activeRows.Add(rowObj);

                // Row 프리팹 내부에 있는 5개의 슬롯 스크립트를 가져옵니다.
                UI_StorageItemSlot[] slotsInRow = rowObj.GetComponentsInChildren<UI_StorageItemSlot>(true);

                for (int j = 0; j < slotsPerRow; j++)
                {
                    if (j >= slotsInRow.Length) break;

                    int itemIndex = (i * slotsPerRow) + j;
                    if (itemIndex < items.Count)
                    {
                        slotsInRow[j].Setup(items[itemIndex].Key, items[itemIndex].Value, SelectSlot);
                    }
                    else
                    {
                        // 아이템이 꽉 차지 않은 나머지 슬롯은 빈 상태로 처리
                        slotsInRow[j].Setup(0, 0, null);
                    }
                    allSlots.Add(slotsInRow[j]);
                }
            }

            // 아이템이 있다면 첫번째 아이템 자동 선택 (또는 기존 선택 유지)
            if (items.Count > 0)
            {
                if (currentSelectedItemId == 0 || !items.Any(x => x.Key == currentSelectedItemId))
                {
                    SelectSlot(items[0].Key);
                }
                else
                {
                    SelectSlot(currentSelectedItemId);
                }
            }
            else
            {
                SelectSlot(0); // 표시할 아이템이 없으면 빈 화면
            }

            ScheduleScrollLayoutRebuild(_pendingResetScrollToTop);
            _pendingResetScrollToTop = false;
        }

        private void SelectSlot(int itemId)
        {
            currentSelectedItemId = itemId;

            // 모든 슬롯의 선택 상태 갱신
            foreach (var slot in allSlots)
            {
                if (slot != null)
                {
                    slot.SetSelected(itemId != 0 && slot.CurrentItemId == itemId);
                }
            }

            // 빈 슬롯 클릭 시
            if (itemId == 0)
            {
                ApplyDossierRarityVisual(null);
                RefreshShortcuts(null);
                if (dossierPanel != null) dossierPanel.SetActive(false);
                return;
            }

            ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
            if (data == null)
            {
                ApplyDossierRarityVisual(null);
                RefreshShortcuts(null);
                return;
            }

            if (dossierPanel != null) dossierPanel.SetActive(true);
            ApplyDossierRarityVisual(data.Rarity);

            if (dossierNameText != null)
            {
                LocalizedText.ApplyFont(dossierNameText);
                dossierNameText.text = data.GetLocalizedName();
            }
            
            if (dossierDescText != null)
            {
                LocalizedText.ApplyFont(dossierDescText);
                KeywordRichTextFormatter.ApplyTo(dossierDescText, data.GetLocalizedDesc() ?? string.Empty);
            }

            if (dossierAmountText != null)
            {
                int amount = UserDataManager.Instance.GetGameItemAmount(itemId);
                dossierAmountText.text = $"x{amount}";
            }

            if (dossierIconImage != null && !string.IsNullOrEmpty(data.uiResource))
            {
                Sprite sprite = SpriteManager.Instance.LoadSprite(data.uiResource);
                
                if (sprite != null)
                {
                    dossierIconImage.sprite = sprite;
                    dossierIconImage.enabled = true;
                }
                else
                {
                    dossierIconImage.enabled = false;
                }
            }

            RefreshShortcuts(data);
        }

        private void RefreshShortcuts(ItemData data)
        {
            if (shortcutRoot == null || shortcutListContainer == null || shortcutNodePrefab == null) return;

            int visibleCount = 0;
            if (data?.shortcut != null)
            {
                for (int i = 0; i < data.shortcut.Length; i++)
                {
                    string shortcut = data.shortcut[i];
                    if (string.IsNullOrWhiteSpace(shortcut)) continue;

                    if (visibleCount == _shortcutNodes.Count)
                    {
                        _shortcutNodes.Add(Instantiate(shortcutNodePrefab, shortcutListContainer));
                    }

                    string value = data.shortcut_value != null && i < data.shortcut_value.Length
                        ? data.shortcut_value[i]
                        : string.Empty;
                    ItemInfoShortcutNode node = _shortcutNodes[visibleCount++];
                    node.Setup(shortcut, value);
                    node.gameObject.SetActive(true);
                }
            }

            for (int i = visibleCount; i < _shortcutNodes.Count; i++)
            {
                _shortcutNodes[i].gameObject.SetActive(false);
            }

            shortcutRoot.SetActive(visibleCount > 0);

            if (visibleCount > 0)
            {
                RectTransform containerRt = shortcutListContainer as RectTransform;
                if (containerRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(containerRt);
                }

                if (shortcutScrollRect != null)
                {
                    shortcutScrollRect.verticalNormalizedPosition = 1f;
                }
            }
        }

        private void EnsureDossierRarityFrame()
        {
            if (dossierRarityFrame == null && dossierIconImage != null && dossierIconImage.transform.parent != null)
            {
                dossierRarityFrame = dossierIconImage.transform.parent.GetComponent<FigmaImage>();
            }
            _dossierRarityFrameBackup.CaptureIfNeeded(dossierRarityFrame);
        }

        private void ApplyDossierRarityVisual(ItemRarity? rarity)
        {
            EnsureDossierRarityFrame();
            ItemRarityPalette.ApplyToFigmaFrame(
                dossierRarityFrame,
                ref _dossierRarityFrameBackup,
                rarity,
                DossierAccentedStrokeWidth,
                DossierFillTintStrength);
        }

        private void OnTabSelected(ItemCategory category)
        {
            currentCategory = category;
            currentSelectedItemId = 0; // 탭을 바꿀 때도 첫번째 아이템이 선택되도록 초기화
            _pendingResetScrollToTop = true;
            
            if (tabs != null)
            {
                foreach (var tab in tabs)
                {
                    if (tab != null) tab.SetSelected(tab.TabCategory == category);
                }
            }

            RefreshUI();
        }

        private void EnsureScrollComponents()
        {
            if (contentParent == null) return;

            if (_scrollRect == null)
            {
                _scrollRect = contentParent.GetComponentInParent<ScrollRect>();
            }

            ContentSizeFitter fitter = contentParent.GetComponent<ContentSizeFitter>();
            if (fitter == null)
            {
                fitter = contentParent.gameObject.AddComponent<ContentSizeFitter>();
            }
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void ScheduleScrollLayoutRebuild(bool resetScrollToTop)
        {
            RebuildScrollLayoutImmediate(resetScrollToTop);

            if (!isActiveAndEnabled) return;

            if (_layoutRebuildCoroutine != null)
            {
                StopCoroutine(_layoutRebuildCoroutine);
            }
            _layoutRebuildCoroutine = StartCoroutine(DeferredRebuildScrollLayout(resetScrollToTop));
        }

        private System.Collections.IEnumerator DeferredRebuildScrollLayout(bool resetScrollToTop)
        {
            yield return null;
            _layoutRebuildCoroutine = null;
            RebuildScrollLayoutImmediate(resetScrollToTop);
        }

        private void RebuildScrollLayoutImmediate(bool resetScrollToTop)
        {
            RectTransform contentRect = contentParent as RectTransform;
            if (contentRect == null) return;

            EnsureScrollComponents();

            // AspectRatioFitter가 Content 폭 확정 후 높이를 계산하므로 2패스 강제 갱신
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);

            if (resetScrollToTop && _scrollRect != null)
            {
                _scrollRect.StopMovement();
                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        public void SetMaxCapacity(int capacity)
        {
            maxCapacity = capacity;
            RefreshUI();
        }

        private string GetCategoryName(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Important: return LocalizationManager.Get("UI_STORAGE_TAB_IMPORTANT");
                case ItemCategory.Food: return LocalizationManager.Get("UI_STORAGE_TAB_FOOD");
                case ItemCategory.Tool: return LocalizationManager.Get("UI_STORAGE_TAB_TOOL");
                case ItemCategory.Consumable: return LocalizationManager.Get("UI_STORAGE_TAB_CONSUMABLE");
                case ItemCategory.All:
                default: return LocalizationManager.Get("UI_STORAGE_TAB_ALL");
            }
        }
    }
}
