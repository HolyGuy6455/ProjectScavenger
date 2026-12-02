using UnityEngine;

namespace Scavenger.UI
{
    public enum ShopOfferTradeType
    {
        Sell,
        Buy
    }

    public sealed class ShopOfferViewModel
    {
        public int OfferId { get; set; }
        public ShopOfferTradeType TradeType { get; set; }
        public int ItemId { get; set; }
        public int ItemCount { get; set; }
        public int CurrencyId { get; set; }
        public int CurrencyAmount { get; set; }
        public int DailyLimit { get; set; }
        public int UsedCount { get; set; }
        public bool IsDayLimited { get; set; }
        public int SortOrder { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public string ItemIconPath { get; set; } = string.Empty;
        public string CurrencyIconPath { get; set; } = "UserCurrency/15_23";
        public int OwnedItemCount { get; set; }

        public int RemainingDailyLimit =>
            DailyLimit > 0 ? Mathf.Max(0, DailyLimit - UsedCount) : int.MaxValue;

        public bool IsLimitExhausted =>
            DailyLimit > 0 && UsedCount >= DailyLimit;
    }
}
