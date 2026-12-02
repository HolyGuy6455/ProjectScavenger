using System;
using System.Collections.Generic;

namespace Scavenger.Network.DTOs
{
    [Serializable]
    public class ShopOfferDto
    {
        public int offerId;
        public string tradeType;
        public int itemId;
        public int itemCount;
        public int currencyId;
        public int currencyAmount;
        public int dailyLimit;
        public int usedCount;
        public bool isDayLimited;
        public int sortOrder;
    }

    [Serializable]
    public class ShopCatalogResponse
    {
        public string shopType;
        public string serverTimeUtc;
        public string nextResetAtUtc;
        public List<ShopOfferDto> offers;
    }

    [Serializable]
    public class ShopTradeItemRequest
    {
        public int offerId;
        public int count;
    }

    [Serializable]
    public class ShopTradeRequest
    {
        public List<ShopTradeItemRequest> items;
    }

    [Serializable]
    public class ShopOfferUsageDto
    {
        public int offerId;
        public int usedCount;
    }

    [Serializable]
    public class ShopTradeResponse
    {
        public string message;
        public string nextResetAtUtc;
        public List<ShopOfferUsageDto> updatedUsages;
        public List<UserCurrencyDto> updatedCurrencies;
        public List<UserCurrencyDto> updatedGameItems;
    }
}
