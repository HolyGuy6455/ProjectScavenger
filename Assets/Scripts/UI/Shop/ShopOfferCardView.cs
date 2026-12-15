using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Individual shop offer card: clicking increments selection (+1);
    /// top-right '-' button decrements (-1) and is hidden along with the border when count == 0.
    /// </summary>
    public class ShopOfferCardView : MonoBehaviour
    {
        [Header("Core Interactive")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image cardBackground;
        [SerializeField] private Button cardButton;
        [SerializeField] private Button decrementButton;
        [SerializeField] private GameObject selectionBorder;
        [SerializeField] private Image accentStripe;

        [Header("Item Info")]
        [SerializeField] private Image iconImage;
        [SerializeField] private UI_ItemInfoButton itemInfoButton;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI ownedText;
        [SerializeField] private Image coinIconImage;
        [SerializeField] private TextMeshProUGUI priceText;

        [Header("Bottom Quantity Bar")]
        [SerializeField] private Image quantityBarBackground;
        [SerializeField] private TextMeshProUGUI quantityText;

        private static readonly Color AccentSpecial = new Color(0.831f, 0.635f, 0.298f, 1f);
        private static readonly Color AccentNormalSell = new Color(0.318f, 0.467f, 0.267f, 1f);
        private static readonly Color AccentBuy = new Color(0.306f, 0.431f, 0.541f, 1f);

        private static readonly Color BadgeSpecialBg = new Color(0.275f, 0.235f, 0.204f, 1f);
        private static readonly Color BadgeSpecialText = new Color(0.980f, 0.965f, 0.933f, 1f);
        private static readonly Color BadgeExhaustedBg = new Color(0.988f, 0.914f, 0.914f, 1f);
        private static readonly Color BadgeExhaustedText = new Color(0.698f, 0.278f, 0.278f, 1f);

        private static readonly Color CardIdleBg = new Color(0.957f, 0.929f, 0.878f, 1f);
        private static readonly Color CardSelectedBg = new Color(1f, 0.992f, 0.973f, 1f);

        private static readonly Color QtyIdleBg = new Color(0.910f, 0.875f, 0.808f, 1f);
        private static readonly Color QtySelectedBg = new Color(0.318f, 0.467f, 0.267f, 1f);
        private static readonly Color QtyIdleText = new Color(0.420f, 0.357f, 0.306f, 1f);
        private static readonly Color QtySelectedText = new Color(0.980f, 0.965f, 0.933f, 1f);

        private int _offerId;
        private Action<int> _onIncrement;
        private Action<int> _onDecrement;

        public void BindReferences(
            CanvasGroup cg,
            Image cardBg,
            Button mainBtn,
            Button decBtn,
            GameObject border,
            Image stripe,
            Image itemIcon,
            UI_ItemInfoButton infoBtn,
            TextMeshProUGUI titleLbl,
            TextMeshProUGUI ownedLbl,
            Image coinIcon,
            TextMeshProUGUI priceLbl,
            Image qtyBarBg,
            TextMeshProUGUI qtyLbl)
        {
            canvasGroup = cg;
            cardBackground = cardBg;
            cardButton = mainBtn;
            decrementButton = decBtn;
            selectionBorder = border;
            accentStripe = stripe;
            iconImage = itemIcon;
            itemInfoButton = infoBtn;
            titleText = titleLbl;
            ownedText = ownedLbl;
            coinIconImage = coinIcon;
            priceText = priceLbl;
            quantityBarBackground = qtyBarBg;
            quantityText = qtyLbl;
        }

        private void Awake()
        {
            if (cardButton != null)
                cardButton.onClick.AddListener(HandleCardClicked);

            if (decrementButton != null)
                decrementButton.onClick.AddListener(HandleDecrementClicked);
        }

        public void Bind(
            ShopOfferViewModel offer,
            int selectedCount,
            Action<int> onIncrement,
            Action<int> onDecrement)
        {
            _offerId = offer.OfferId;
            _onIncrement = onIncrement;
            _onDecrement = onDecrement;

            if (itemInfoButton != null)
                itemInfoButton.SetItemId(offer.ItemId);

            if (titleText != null)
            {
                titleText.text = offer.ItemCount > 1
                    ? $"{offer.DisplayName} x{offer.ItemCount}"
                    : offer.DisplayName;
            }

            if (ownedText != null)
            {
                LocalizedText.ApplyFont(ownedText);
                ownedText.text = LocalizationManager.Get("UI_SHOP_CARD_OWNED_FORMAT", $"{offer.OwnedItemCount:N0}");
            }

            if (priceText != null)
                priceText.text = offer.CurrencyAmount.ToString("N0");

            ApplySprite(iconImage, offer.ItemIconPath);
            ApplySprite(coinIconImage, string.IsNullOrEmpty(offer.CurrencyIconPath) ? "UserCurrency/15_23" : offer.CurrencyIconPath);

            if (accentStripe != null)
            {
                if (offer.TradeType == ShopOfferTradeType.Buy)
                    accentStripe.color = AccentBuy;
                else
                    accentStripe.color = offer.IsDayLimited ? AccentSpecial : AccentNormalSell;
            }

            bool limitExhausted = offer.IsLimitExhausted;
            bool sellNoStock = offer.TradeType == ShopOfferTradeType.Sell && offer.OwnedItemCount < offer.ItemCount;
            bool isAvailable = !limitExhausted && !sellNoStock;

            if (canvasGroup != null)
                canvasGroup.alpha = isAvailable ? 1f : 0.52f;

            UpdateSelectionVisual(selectedCount, offer);
        }

        private void UpdateSelectionVisual(int selectedCount, ShopOfferViewModel offer)
        {
            bool isSelected = selectedCount > 0;

            if (cardBackground != null)
                cardBackground.color = isSelected ? CardSelectedBg : CardIdleBg;

            if (selectionBorder != null)
                selectionBorder.SetActive(isSelected);

            if (decrementButton != null)
                decrementButton.gameObject.SetActive(isSelected);

            bool sellNoStock = offer.TradeType == ShopOfferTradeType.Sell && offer.OwnedItemCount < offer.ItemCount;
            bool hasIdleLimitBadge = !isSelected && !offer.IsLimitExhausted && !sellNoStock && offer.DailyLimit > 0;
            bool showQtyBar = isSelected || offer.IsLimitExhausted || sellNoStock || hasIdleLimitBadge;

            if (quantityBarBackground != null)
                quantityBarBackground.gameObject.SetActive(showQtyBar);

            if (!showQtyBar) return;

            if (isSelected)
            {
                if (quantityBarBackground != null)
                    quantityBarBackground.color = QtySelectedBg;

                if (quantityText != null)
                {
                    LocalizedText.ApplyFont(quantityText);
                    quantityText.color = QtySelectedText;
                    quantityText.text = offer.DailyLimit > 0
                        ? LocalizationManager.Get("UI_SHOP_CARD_SELECTED_LIMIT_FORMAT", $"{selectedCount:N0}", $"{offer.RemainingDailyLimit:N0}")
                        : LocalizationManager.Get("UI_SHOP_CARD_SELECTED_FORMAT", $"{selectedCount:N0}");
                }
            }
            else if (offer.IsLimitExhausted)
            {
                if (quantityBarBackground != null)
                    quantityBarBackground.color = BadgeExhaustedBg;

                if (quantityText != null)
                {
                    LocalizedText.ApplyFont(quantityText);
                    quantityText.color = BadgeExhaustedText;
                    quantityText.text = LocalizationManager.Get("UI_SHOP_CARD_SOLD_OUT");
                }
            }
            else if (sellNoStock)
            {
                if (quantityBarBackground != null)
                    quantityBarBackground.color = QtyIdleBg;

                if (quantityText != null)
                {
                    LocalizedText.ApplyFont(quantityText);
                    quantityText.color = QtyIdleText;
                    quantityText.text = LocalizationManager.Get("UI_SHOP_CARD_NO_STOCK");
                }
            }
            else
            {
                if (quantityBarBackground != null)
                    quantityBarBackground.color = BadgeSpecialBg;

                if (quantityText != null)
                {
                    LocalizedText.ApplyFont(quantityText);
                    quantityText.color = BadgeSpecialText;
                    quantityText.text = LocalizationManager.Get("UI_SHOP_CARD_LIMITED_FORMAT", $"{offer.RemainingDailyLimit:N0}");
                }
            }
        }

        private static void ApplySprite(Image target, string resourcePath)
        {
            if (target == null) return;

            Sprite sprite = null;
            if (!string.IsNullOrEmpty(resourcePath))
            {
                sprite = SpriteManager.Instance != null
                    ? SpriteManager.Instance.LoadSprite(resourcePath)
                    : Resources.Load<Sprite>(resourcePath);
            }

            target.sprite = sprite;
            target.enabled = sprite != null;
        }

        private void HandleCardClicked()
        {
            _onIncrement?.Invoke(_offerId);
        }

        private void HandleDecrementClicked()
        {
            _onDecrement?.Invoke(_offerId);
        }
    }
}
