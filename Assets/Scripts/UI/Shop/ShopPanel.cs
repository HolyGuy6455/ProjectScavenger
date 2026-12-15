using System;
using System.Collections.Generic;
using System.Globalization;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using Scavenger.RedDot;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Controls the Convenience Store shop panel: loads catalog from the server,
    /// executes batch Sell/Buy trades via NetworkRequestManager, and syncs local balances.
    /// </summary>
    public class ShopPanel : MonoBehaviour, IOutGameRefreshable
    {
        [SerializeField] private ShopPanelView view;
        [SerializeField] private string shopType = "Convenience";
        [SerializeField] private int primaryCurrencyId = 3;

        private readonly List<ShopOfferViewModel> _currentOffers = new List<ShopOfferViewModel>();
        private TimeSpan _serverClockOffset = TimeSpan.Zero;
        private int _catalogRequestVersion;
        private NetworkRequestHandle _catalogRequest;
        private bool _isFetchingCatalog;
        private bool _isTrading;
        private bool _suppressBalanceEventRefresh;

        public void BindView(ShopPanelView panelView)
        {
            view = panelView;
        }

        public void SetShopTypeForNextOpen(string nextShopType)
        {
            if (!string.IsNullOrWhiteSpace(nextShopType))
                shopType = nextShopType.Trim();
        }

        private void Awake()
        {
            if (view == null)
                view = GetComponent<ShopPanelView>();
        }

        private void OnEnable()
        {
            if (view != null)
            {
                view.OnTradeRequested += HandleTradeRequested;
                view.OnResetTimerExpired += HandleResetTimerExpired;
            }

            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated += HandleBalancesUpdated;
                UserDataManager.Instance.OnCurrencyDataUpdated += HandleBalancesUpdated;
            }

            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;

            if (NetworkAuthManager.Instance != null
                && !string.IsNullOrEmpty(NetworkAuthManager.Instance.AuthToken))
            {
                RedDotManager.Instance.MarkSeen(RedDotCategory.Shop, 0);
                if (!_isTrading)
                    FetchCatalog(showLoading: true);
            }
        }

        private void OnDisable()
        {
            if (view != null)
            {
                view.OnTradeRequested -= HandleTradeRequested;
                view.OnResetTimerExpired -= HandleResetTimerExpired;
            }

            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated -= HandleBalancesUpdated;
                UserDataManager.Instance.OnCurrencyDataUpdated -= HandleBalancesUpdated;
            }

            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;

            _catalogRequestVersion++;
            _catalogRequest?.Cancel();
            _catalogRequest = null;
            _isFetchingCatalog = false;
            SyncBusyState();
        }

        public void RefreshOutGameUI()
        {
            if (isActiveAndEnabled
                && NetworkAuthManager.Instance != null
                && !string.IsNullOrEmpty(NetworkAuthManager.Instance.AuthToken)
                && !_isTrading)
            {
                FetchCatalog(showLoading: false, showErrorToast: false);
            }
        }

        private void FetchCatalog(bool showLoading, bool showErrorToast = true)
        {
            var auth = NetworkAuthManager.Instance;
            if (view == null || auth == null || string.IsNullOrEmpty(auth.AuthToken))
                return;

            string token = auth.AuthToken;
            string effectiveShopType = string.IsNullOrWhiteSpace(shopType) ? "Convenience" : shopType;
            int version = ++_catalogRequestVersion;
            _catalogRequest?.Cancel();

            _isFetchingCatalog = true;
            SyncBusyState();

            string url = $"{auth.ServerUrl}/api/shop/{Uri.EscapeDataString(effectiveShopType)}";
            var request = NetworkRequestManager.CreateJsonRequest(url, "GET", authToken: token);
            _catalogRequest = NetworkRequestManager.Instance.Send<ShopCatalogResponse>(
                request,
                response =>
                {
                    if (this == null || !isActiveAndEnabled || auth == null || auth.AuthToken != token || version != _catalogRequestVersion)
                        return;

                    ApplyCatalogResponse(response);
                },
                new NetworkRequestOptions
                {
                    Name = "ShopCatalog",
                    Owner = this,
                    CancelWhenOwnerUnavailable = true,
                    ShowLoading = showLoading,
                    ShowErrorToast = showErrorToast
                },
                onFailure: _ =>
                {
                    if (this != null && isActiveAndEnabled && version == _catalogRequestVersion && view != null)
                        view.SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_LOAD_FAIL"));
                },
                validateResponse: response => response != null && response.offers != null,
                onFinished: _ =>
                {
                    if (this == null || version != _catalogRequestVersion)
                        return;

                    _isFetchingCatalog = false;
                    _catalogRequest = null;
                    SyncBusyState();
                });
        }

        private void ApplyCatalogResponse(ShopCatalogResponse response)
        {
            _serverClockOffset = TryParseUtc(response.serverTimeUtc, out DateTime serverNowUtc)
                ? serverNowUtc - DateTime.UtcNow
                : TimeSpan.Zero;

            DateTime adjustedResetUtc = ToLocalUtcResetTime(response.nextResetAtUtc);

            _currentOffers.Clear();
            if (response.offers != null)
            {
                for (int i = 0; i < response.offers.Count; i++)
                {
                    ShopOfferDto dto = response.offers[i];
                    if (dto == null || dto.offerId <= 0)
                        continue;

                    _currentOffers.Add(BuildOfferViewModel(dto));
                }
            }

            view.SetCatalog(_currentOffers, adjustedResetUtc, GetCoinBalance(), GetOwnedItemCount);

            if (NetworkAuthManager.Instance != null && !string.IsNullOrEmpty(NetworkAuthManager.Instance.AuthToken))
                RedDotManager.Instance.MarkSeen(RedDotCategory.Shop, 0);
        }

        private ShopOfferViewModel BuildOfferViewModel(ShopOfferDto dto)
        {
            ItemData itemData = DataManager.Instance != null
                ? DataManager.Instance.GetData<ItemData>("Item", dto.itemId)
                : null;
            UserCurrencyData currencyData = DataManager.Instance != null
                ? DataManager.Instance.GetData<UserCurrencyData>("UserCurrency", dto.currencyId)
                : null;

            string displayName = itemData != null ? itemData.GetLocalizedName() : null;
            if (string.IsNullOrEmpty(displayName))
                displayName = $"Item #{dto.itemId}";

            string itemIconPath = itemData != null && !string.IsNullOrEmpty(itemData.uiResource)
                ? itemData.uiResource
                : string.Empty;

            string currencyIconPath = currencyData != null && !string.IsNullOrEmpty(currencyData.ui_resources)
                ? currencyData.ui_resources
                : "UserCurrency/15_23";

            return new ShopOfferViewModel
            {
                OfferId = dto.offerId,
                TradeType = string.Equals(dto.tradeType, "Buy", StringComparison.OrdinalIgnoreCase)
                    ? ShopOfferTradeType.Buy
                    : ShopOfferTradeType.Sell,
                ItemId = dto.itemId,
                ItemCount = dto.itemCount,
                CurrencyId = dto.currencyId,
                CurrencyAmount = dto.currencyAmount,
                DailyLimit = dto.dailyLimit,
                UsedCount = dto.usedCount,
                IsDayLimited = dto.isDayLimited,
                SortOrder = dto.sortOrder,
                DisplayName = displayName,
                ItemIconPath = itemIconPath,
                CurrencyIconPath = currencyIconPath,
                OwnedItemCount = GetOwnedItemCount(dto.itemId)
            };
        }

        private void HandleTradeRequested(List<(int OfferId, int Count)> items)
        {
            if (_isTrading || _isFetchingCatalog || view == null || items == null || items.Count == 0)
                return;

            var auth = NetworkAuthManager.Instance;
            var userData = UserDataManager.Instance;
            if (auth == null || string.IsNullOrEmpty(auth.AuthToken) || userData == null)
                return;

            string token = auth.AuthToken;
            int version = _catalogRequestVersion;

            var payload = new ShopTradeRequest
            {
                items = new List<ShopTradeItemRequest>(items.Count)
            };
            for (int i = 0; i < items.Count; i++)
            {
                var entry = items[i];
                if (entry.OfferId > 0 && entry.Count > 0)
                    payload.items.Add(new ShopTradeItemRequest { offerId = entry.OfferId, count = entry.Count });
            }

            if (payload.items.Count == 0)
                return;

            _isTrading = true;
            SyncBusyState();

            string json = JsonUtility.ToJson(payload);
            var request = NetworkRequestManager.CreateJsonRequest(auth.ServerUrl + "/api/shop/trade", "POST", json, token);
            NetworkRequestManager.Instance.Send<ShopTradeResponse>(
                request,
                response =>
                {
                    if (auth == null || auth.AuthToken != token)
                        return;

                    _suppressBalanceEventRefresh = true;
                    try
                    {
                        userData.ApplyBalanceUpdates(response.updatedCurrencies, response.updatedGameItems);
                    }
                    finally
                    {
                        _suppressBalanceEventRefresh = false;
                    }

                    if (this != null && isActiveAndEnabled && version == _catalogRequestVersion && view != null)
                    {
                        var usages = new Dictionary<int, int>();
                        if (response.updatedUsages != null)
                        {
                            for (int i = 0; i < response.updatedUsages.Count; i++)
                            {
                                ShopOfferUsageDto usage = response.updatedUsages[i];
                                if (usage != null)
                                    usages[usage.offerId] = usage.usedCount;
                            }
                        }

                        DateTime adjustedResetUtc = ToLocalUtcResetTime(response.nextResetAtUtc);
                        view.ApplyTradeSuccess(response.message, adjustedResetUtc, usages, GetCoinBalance(), GetOwnedItemCount);
                    }
                },
                new NetworkRequestOptions
                {
                    Name = "ShopTrade",
                    DuplicateKey = auth.UserId + ":ShopTrade",
                    DuplicatePolicy = DuplicateRequestPolicy.Reject,
                    ShowLoading = true,
                    ShowErrorToast = true
                },
                onFailure: error =>
                {
                    if (userData != null && auth != null && auth.AuthToken == token)
                        userData.FetchItemList(showLoading: false, showErrorToast: false);

                    if (this != null && isActiveAndEnabled && view != null)
                    {
                        string msg = error != null && !string.IsNullOrEmpty(error.DefaultMessage)
                            ? error.DefaultMessage
                            : LocalizationManager.Get("UI_SHOP_DIALOGUE_TRADE_FAIL");
                        view.SetDialogue(msg);
                    }
                },
                validateResponse: response => response != null,
                onFinished: handle =>
                {
                    if (this == null)
                        return;

                    _isTrading = false;
                    SyncBusyState();

                    if (isActiveAndEnabled && (handle.Status == NetworkRequestStatus.Failed || version != _catalogRequestVersion))
                        FetchCatalog(showLoading: false, showErrorToast: false);
                });
        }

        private void HandleResetTimerExpired()
        {
            if (!_isFetchingCatalog && !_isTrading)
                FetchCatalog(showLoading: false, showErrorToast: true);
        }

        private void HandleBalancesUpdated()
        {
            if (!_suppressBalanceEventRefresh && !_isTrading && view != null && _currentOffers.Count > 0)
                view.RefreshBalances(GetCoinBalance(), GetOwnedItemCount);
            view.RefreshLocalizedDialogue();
        }

        private void HandleLanguageChanged()
        {
            if (view == null || _currentOffers.Count == 0 || DataManager.Instance == null)
                return;

            for (int i = 0; i < _currentOffers.Count; i++)
            {
                ShopOfferViewModel offer = _currentOffers[i];
                ItemData itemData = DataManager.Instance.GetData<ItemData>("Item", offer.ItemId);
                string localized = itemData != null ? itemData.GetLocalizedName() : null;
                if (!string.IsNullOrEmpty(localized))
                    offer.DisplayName = localized;
            }

            view.RefreshBalances(GetCoinBalance(), GetOwnedItemCount);
            view.RefreshLocalizedDialogue();
        }

        private void SyncBusyState()
        {
            if (view != null)
                view.SetBusy(_isFetchingCatalog || _isTrading);
        }

        private int GetCoinBalance()
        {
            return UserDataManager.Instance != null
                ? UserDataManager.Instance.GetUserCurrencyAmount(primaryCurrencyId)
                : 0;
        }

        private static int GetOwnedItemCount(int itemId)
        {
            return UserDataManager.Instance != null
                ? UserDataManager.Instance.GetGameItemAmount(itemId)
                : 0;
        }

        private DateTime ToLocalUtcResetTime(string nextResetAtUtcIso)
        {
            return TryParseUtc(nextResetAtUtcIso, out DateTime serverResetUtc)
                ? serverResetUtc - _serverClockOffset
                : default;
        }

        private static bool TryParseUtc(string iso, out DateTime utc)
        {
            if (string.IsNullOrWhiteSpace(iso))
            {
                utc = default;
                return false;
            }

            return DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out utc);
        }
    }
}
