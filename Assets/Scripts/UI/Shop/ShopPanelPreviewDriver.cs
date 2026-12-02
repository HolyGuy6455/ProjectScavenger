using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Preview-only driver attached in ShopPreview.unity to test ShopPanelView interactively
    /// using local Shop.json / Item.json without server API calls.
    /// </summary>
    public class ShopPanelPreviewDriver : MonoBehaviour
    {
        [Serializable]
        private class ShopOfferJson
        {
            public int id;
            public string shopType;
            public string tradeType;
            public int itemId;
            public int itemCount;
            public int currencyId;
            public int currencyAmount;
            public int dailyLimit;
            public string[] availableDays;
            public int sortOrder;
        }

        [Serializable]
        private class ShopJsonList
        {
            public List<ShopOfferJson> offers = new List<ShopOfferJson>();
        }

        [Serializable]
        private class ItemJsonEntry
        {
            public int id;
            public string name;
            public string uiResource;
        }

        [Serializable]
        private class ItemJsonList
        {
            public List<ItemJsonEntry> items = new List<ItemJsonEntry>();
        }

        [SerializeField] private ShopPanelView panelView;
        [SerializeField] private DayOfWeek previewDayOfWeek = DayOfWeek.Monday;
        [SerializeField] private int initialCoins = 1500;
        [SerializeField] private bool preselectSampleInPreview = true;

        private readonly Dictionary<int, int> _mockInventory = new Dictionary<int, int>
        {
            [23] = 5, // 유리병
            [2] = 8,  // 감자
            [22] = 4, // 양파
            [9] = 3,  // 새고기
            [8] = 2,  // 짐승고기
            [15] = 4, // 줄자
            [14] = 3, // 니퍼
            [13] = 2, // 렌치
            [16] = 4, // 전동 드라이버
            [18] = 6, // 출혈 붕대
            [3] = 2,  // 카드
            [10] = 5, // 커피 원두
            [19] = 4, // 화상 연고
            [5] = 3,  // 중급지도서
            [4] = 2,  // 초급지도서
            [1] = 3   // 물
        };

        private readonly Dictionary<int, ShopOfferViewModel> _offersById = new Dictionary<int, ShopOfferViewModel>();
        private int _coins;

        public void BindPanel(ShopPanelView view)
        {
            panelView = view;
        }

        private void Awake()
        {
            _coins = initialCoins;
        }

        private void OnEnable()
        {
            if (panelView == null) return;
            panelView.OnTradeRequested += HandleMockTrade;
        }

        private void OnDisable()
        {
            if (panelView == null) return;
            panelView.OnTradeRequested -= HandleMockTrade;
        }

        private void Start()
        {
            PopulatePreview();
        }

        public void PopulatePreview()
        {
            if (panelView == null) return;

            _coins = initialCoins;
            List<ShopOfferViewModel> offers = LoadPreviewOffers();
            _offersById.Clear();
            foreach (var o in offers)
                _offersById[o.OfferId] = o;

            DateTime nextResetUtc = DateTime.UtcNow.AddHours(4).AddMinutes(21).AddSeconds(15);
            panelView.SetCatalog(offers, nextResetUtc, _coins, GetOwnedCount);
            if (preselectSampleInPreview)
                panelView.SelectOfferForPreview(1101, 1);
        }

        private int GetOwnedCount(int itemId)
        {
            return _mockInventory.TryGetValue(itemId, out int count) ? count : 0;
        }

        private void HandleMockTrade(List<(int OfferId, int Count)> items)
        {
            if (panelView == null || items == null || items.Count == 0) return;

            var usages = new Dictionary<int, int>();
            int coinDelta = 0;

            foreach (var (offerId, count) in items)
            {
                if (!_offersById.TryGetValue(offerId, out var offer) || count <= 0) continue;

                int itemQty = offer.ItemCount * count;
                int currQty = offer.CurrencyAmount * count;

                if (offer.TradeType == ShopOfferTradeType.Sell)
                {
                    _mockInventory[offer.ItemId] = Mathf.Max(0, GetOwnedCount(offer.ItemId) - itemQty);
                    coinDelta += currQty;
                }
                else
                {
                    _mockInventory[offer.ItemId] = GetOwnedCount(offer.ItemId) + itemQty;
                    coinDelta -= currQty;
                }

                if (offer.DailyLimit > 0)
                    usages[offerId] = Mathf.Min(offer.DailyLimit, offer.UsedCount + count);
            }

            _coins = Mathf.Max(0, _coins + coinDelta);
            DateTime nextResetUtc = DateTime.UtcNow.AddHours(4).AddMinutes(21).AddSeconds(15);
            string msg = coinDelta >= 0
                ? $"매각 완료! +{coinDelta:N0} 코인을 드렸어요."
                : $"구매 완료! {-coinDelta:N0} 코인으로 잘 챙겨드렸습니다.";

            panelView.ApplyTradeSuccess(msg, nextResetUtc, usages, _coins, GetOwnedCount);
        }

        private List<ShopOfferViewModel> LoadPreviewOffers()
        {
            var result = new List<ShopOfferViewModel>();
            var itemsById = LoadItemMeta();
            var koreanNames = LoadKoreanNamesFromTsv();

            string shopJsonPath = Path.Combine(Application.dataPath, "Data", "Json", "Shop.json");
            if (!File.Exists(shopJsonPath))
                return result;

            ShopJsonList list = JsonUtility.FromJson<ShopJsonList>(File.ReadAllText(shopJsonPath));
            if (list?.offers == null) return result;

            string dayToken = previewDayOfWeek.ToString();
            foreach (ShopOfferJson raw in list.offers)
            {
                if (!string.Equals(raw.shopType, "Convenience", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isDayLimited = raw.availableDays != null && raw.availableDays.Length > 0;
                if (isDayLimited && Array.IndexOf(raw.availableDays, dayToken) < 0)
                    continue;

                itemsById.TryGetValue(raw.itemId, out var meta);
                string displayName = koreanNames.TryGetValue(raw.itemId, out string koName)
                    ? koName
                    : (meta != null && !string.IsNullOrEmpty(meta.name) ? meta.name : $"아이템 #{raw.itemId}");

                result.Add(new ShopOfferViewModel
                {
                    OfferId = raw.id,
                    TradeType = string.Equals(raw.tradeType, "Buy", StringComparison.OrdinalIgnoreCase)
                        ? ShopOfferTradeType.Buy
                        : ShopOfferTradeType.Sell,
                    ItemId = raw.itemId,
                    ItemCount = raw.itemCount,
                    CurrencyId = raw.currencyId,
                    CurrencyAmount = raw.currencyAmount,
                    DailyLimit = raw.dailyLimit,
                    UsedCount = 0,
                    IsDayLimited = isDayLimited,
                    SortOrder = raw.sortOrder,
                    DisplayName = displayName,
                    ItemIconPath = meta != null ? meta.uiResource : string.Empty,
                    CurrencyIconPath = "UserCurrency/15_23",
                    OwnedItemCount = GetOwnedCount(raw.itemId)
                });
            }

            return result;
        }

        private static Dictionary<int, ItemJsonEntry> LoadItemMeta()
        {
            var dict = new Dictionary<int, ItemJsonEntry>();
            string path = Path.Combine(Application.dataPath, "Data", "Json", "Item.json");
            if (!File.Exists(path)) return dict;

            ItemJsonList list = JsonUtility.FromJson<ItemJsonList>(File.ReadAllText(path));
            if (list?.items == null) return dict;

            foreach (ItemJsonEntry item in list.items)
                dict[item.id] = item;

            return dict;
        }

        private static Dictionary<int, string> LoadKoreanNamesFromTsv()
        {
            var dict = new Dictionary<int, string>();
#if UNITY_EDITOR
            string tsvPath = Path.Combine(Application.dataPath, "Data", "Scavenger - Item.tsv");
            if (!File.Exists(tsvPath)) return dict;

            string[] lines = File.ReadAllLines(tsvPath);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('\t');
                if (cols.Length > 2 && int.TryParse(cols[0].Trim(), out int id) && id > 0)
                {
                    string ko = cols[2].Trim();
                    if (!string.IsNullOrEmpty(ko))
                        dict[id] = ko;
                }
            }
#endif
            return dict;
        }
    }
}
