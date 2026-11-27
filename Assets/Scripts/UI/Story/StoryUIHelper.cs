using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Scavenger.Story;
using TMPro;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// 스토리 목록·상세 메모지·해금 승인 팝업이 공용으로 쓰는 아이템/재화 조회, 비용 슬롯 생성, 세로 제목 포맷 유틸리티입니다.
    /// </summary>
    public static class StoryUIHelper
    {
        public static string GetLocalized(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }

        public static string GetLocalizedFormat(string key, string fallbackFormat, params object[] args)
        {
            return LocalizationManager.HasKey(key)
                ? LocalizationManager.Get(key, args)
                : string.Format(fallbackFormat, args);
        }

        public static void ResolveTypedEntry(
            string type,
            int id,
            out Sprite icon,
            out string displayName,
            out int itemInfoId)
        {
            icon = null;
            displayName = id > 0 ? id.ToString() : string.Empty;
            itemInfoId = 0;

            string normalized = type != null ? type.Trim() : string.Empty;
            var dataMgr = DataManager.Instance;
            var spriteMgr = SpriteManager.Instance;

            if (normalized == "ITEM")
            {
                itemInfoId = id;
                ItemData itemData = dataMgr != null ? dataMgr.GetData<ItemData>("Item", id) : null;
                if (itemData != null)
                {
                    displayName = itemData.GetLocalizedName();
                    if (spriteMgr != null && !string.IsNullOrEmpty(itemData.uiResource))
                        icon = spriteMgr.LoadSprite(itemData.uiResource);
                }
                else
                {
                    displayName = $"Item {id}";
                }
            }
            else if (normalized == "USER_ITEM")
            {
                UserCurrencyData currencyData = dataMgr != null ? dataMgr.GetData<UserCurrencyData>("UserCurrency", id) : null;
                if (currencyData != null)
                {
                    displayName = LocalizationManager.HasKey(currencyData.name)
                        ? LocalizationManager.Get(currencyData.name)
                        : currencyData.name;
                    if (spriteMgr != null && !string.IsNullOrEmpty(currencyData.ui_resources))
                        icon = spriteMgr.LoadSprite(currencyData.ui_resources);
                }
                else
                {
                    displayName = $"Currency {id}";
                }
            }
        }

        public static void ClearChildrenImmediateSafe(Transform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                Transform child = container.GetChild(i);
                // Destroy()는 프레임 끝에 실행되므로 같은 프레임 LayoutRebuilder가 이전 자식을 잡지 않도록 먼저 분리합니다.
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                if (Application.isPlaying)
                    Object.Destroy(child.gameObject);
                else
                    Object.DestroyImmediate(child.gameObject);
            }
        }

        public static int PopulateCostSlots(
            Transform container,
            GameObject itemSlotPrefab,
            StoryUnlockCost[] costs,
            Vector2 slotSize,
            float nameFontSize,
            float amountFontSize)
        {
            ClearChildrenImmediateSafe(container);
            if (container == null || itemSlotPrefab == null || costs == null || costs.Length == 0)
                return 0;

            // 동일 (Type, Id)가 중복 기재된 경우 순서를 유지한 채 수량을 합산합니다.
            var aggregated = new List<StoryUnlockCost>();
            var indexByKey = new Dictionary<(string type, int id), int>();

            foreach (StoryUnlockCost cost in costs)
            {
                if (cost == null || cost.Id <= 0 || cost.Count <= 0) continue;
                string normalized = cost.Type != null ? cost.Type.Trim() : string.Empty;
                if (normalized != "ITEM" && normalized != "USER_ITEM") continue;

                var key = (normalized, cost.Id);
                if (indexByKey.TryGetValue(key, out int idx))
                {
                    aggregated[idx].Count += cost.Count;
                }
                else
                {
                    indexByKey[key] = aggregated.Count;
                    aggregated.Add(new StoryUnlockCost { Type = normalized, Id = cost.Id, Count = cost.Count });
                }
            }

            StoryProgressManager progressMgr = StoryProgressManager.Instance;
            foreach (StoryUnlockCost entry in aggregated)
            {
                ResolveTypedEntry(entry.Type, entry.Id, out Sprite icon, out string displayName, out int itemInfoId);
                int ownedAmount = progressMgr != null ? progressMgr.GetOwnedCostAmount(entry) : 0;

                GameObject slotGo = Object.Instantiate(itemSlotPrefab, container, false);
                RectTransform slotRt = slotGo.GetComponent<RectTransform>();
                if (slotRt != null) slotRt.sizeDelta = slotSize;

                UnityEngine.UI.LayoutElement slotLe = slotGo.GetComponent<UnityEngine.UI.LayoutElement>();
                if (slotLe != null)
                {
                    slotLe.minWidth = slotSize.x;
                    slotLe.preferredWidth = slotSize.x;
                    slotLe.minHeight = slotSize.y;
                    slotLe.preferredHeight = slotSize.y;
                    slotLe.flexibleHeight = 0f;
                }

                Transform itemNameTf = slotGo.transform.Find("ItemName");
                if (itemNameTf != null)
                {
                    LocalizedText loc = itemNameTf.GetComponent<LocalizedText>();
                    if (loc != null) loc.enabled = false;
                    TextMeshProUGUI nameTmp = itemNameTf.GetComponent<TextMeshProUGUI>();
                    if (nameTmp != null)
                    {
                        nameTmp.fontSizeMax = nameFontSize;
                        nameTmp.fontSizeMin = Mathf.Min(nameTmp.fontSizeMin, nameFontSize);
                        nameTmp.fontSize = nameFontSize;
                    }
                }

                Transform itemAmountTf = slotGo.transform.Find("ItemAmount");
                if (itemAmountTf != null)
                {
                    TextMeshProUGUI amtTmp = itemAmountTf.GetComponent<TextMeshProUGUI>();
                    if (amtTmp != null)
                    {
                        amtTmp.fontSizeMax = amountFontSize;
                        amtTmp.fontSizeMin = Mathf.Min(amtTmp.fontSizeMin, amountFontSize);
                        amtTmp.fontSize = amountFontSize;
                    }
                }

                ItemSlotWrapper wrapper = slotGo.GetComponent<ItemSlotWrapper>();
                if (wrapper != null)
                    wrapper.SetData(icon, displayName, entry.Count, ownedAmount, itemInfoId);
            }

            return aggregated.Count;
        }

        public static string FormatVerticalTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return string.Empty;

            var sb = new StringBuilder(title.Length * 2);
            TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(title);
            while (enumerator.MoveNext())
            {
                string elem = enumerator.GetTextElement();
                if (string.IsNullOrWhiteSpace(elem)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(elem);
            }
            return sb.ToString();
        }
    }
}
