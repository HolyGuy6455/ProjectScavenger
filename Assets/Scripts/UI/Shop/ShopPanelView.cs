using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Convenience Store Shop panel view: manages Sell/Buy tabs, sectioned 2-column offer scroll list,
    /// multi-item selection cart, clerk dialogue, and UI visibility toggle.
    /// </summary>
    public class ShopPanelView : MonoBehaviour
    {
        [Header("Top Bar")]
        [SerializeField] private UserCurrencyBadge coinCurrencyBadge;
        [SerializeField] private TextMeshProUGUI coinAmountText;
        [SerializeField] private Button toggleUiButton;
        [SerializeField] private TextMeshProUGUI toggleUiLabel;

        [Header("Overlay & NPC")]
        [SerializeField] private GameObject shopOverlayRoot;
        [SerializeField] private Button npcHitButton;
        [SerializeField] private CharacterPortraitView npcPortraitView;
        [SerializeField] private SpeechBubbleView speechBubble;

        [Header("Trade Tabs")]
        [SerializeField] private Button sellTabButton;
        [SerializeField] private Image sellTabBackground;
        [SerializeField] private TextMeshProUGUI sellTabLabel;
        [SerializeField] private GameObject sellTabAccentBar;
        [SerializeField] private Button buyTabButton;
        [SerializeField] private Image buyTabBackground;
        [SerializeField] private TextMeshProUGUI buyTabLabel;
        [SerializeField] private GameObject buyTabAccentBar;

        [Header("Scroll Content")]
        [SerializeField] private ScrollRect offerScrollRect;
        [SerializeField] private RectTransform offerContentRoot;
        [SerializeField] private ShopOfferCardView offerCardPrefab;
        [SerializeField] private TMP_FontAsset sectionHeaderFont;
        [SerializeField] private TMP_FontAsset emptyStateFont;
        [SerializeField] private Sprite clockIconSprite;
        [SerializeField] private Sprite pillSprite;
        [SerializeField] private TMP_FontAsset timerFont;

        [Header("Checkout Bar")]
        [SerializeField] private TextMeshProUGUI selectionSummaryText;
        [SerializeField] private TextMeshProUGUI selectionDetailText;
        [SerializeField] private TextMeshProUGUI resetTimerText;
        [SerializeField] private Button clearSelectionButton;
        [SerializeField] private Image totalCoinIcon;
        [SerializeField] private TextMeshProUGUI totalAmountText;
        [SerializeField] private Button checkoutButton;
        [SerializeField] private TextMeshProUGUI checkoutButtonLabel;

        public event Action<List<(int OfferId, int Count)>> OnTradeRequested;
        public event Action OnResetTimerExpired;

        private static readonly Color TabActiveBg = new Color(0.988f, 0.976f, 0.953f, 1f);
        private static readonly Color TabInactiveBg = new Color(0.886f, 0.839f, 0.753f, 1f);
        private static readonly Color TabActiveText = new Color(0.169f, 0.149f, 0.137f, 1f);
        private static readonly Color TabInactiveText = new Color(0.420f, 0.357f, 0.306f, 1f);
        private static readonly Color SectionSpecialColor = new Color(0.278f, 0.420f, 0.239f, 1f);
        private static readonly Color SectionTimerBgColor = new Color(0.890f, 0.925f, 0.851f, 1f);
        private static readonly Color SectionTimerOlive = new Color(0.247f, 0.380f, 0.204f, 1f);
        private static readonly Color SectionNormalColor = new Color(0.420f, 0.357f, 0.306f, 1f);
        private static readonly Color PositiveGreen = new Color(0.247f, 0.420f, 0.200f, 1f);
        private static readonly Color SpendEspresso = new Color(0.169f, 0.125f, 0.090f, 1f);
        private static readonly Color MutedText = new Color(0.557f, 0.486f, 0.420f, 1f);

        private readonly List<ShopOfferViewModel> _allOffers = new List<ShopOfferViewModel>();
        private readonly Dictionary<int, ShopOfferViewModel> _offersById = new Dictionary<int, ShopOfferViewModel>();
        private readonly Dictionary<int, int> _selectedCounts = new Dictionary<int, int>();
        private readonly List<GameObject> _spawnedContentObjects = new List<GameObject>();
        private readonly List<RectTransform> _spawnedSectionGrids = new List<RectTransform>();
        private readonly ShopClerkDialogueSelector _dialogueSelector = new ShopClerkDialogueSelector();

        private const float CardSquareSize = 244f;
        private const float CardSpacing = 14f;
        private const string ClerkProfileId = "npc_shop";
        private const string ClerkSpeakerNameKey = "SHOP_CLERK_NAME";
        private const string ClerkSpeakerNameFallback = "편의점 점장";
        private const float ClerkBubbleTailOffsetX = 100f;

        private TextMeshProUGUI _sectionTimerText;
        private ShopDialogueData _lastDialogueEntry;
        private bool _hasPlayedEnterDialogue;

        private ShopOfferTradeType _activeTab = ShopOfferTradeType.Buy;
        private DateTime _nextResetAtUtc;
        private int _currentCoinBalance;
        private Func<int, int> _getOwnedItemCount;
        private bool _uiHidden;
        private bool _isBusy;
        private bool _resetEventRaised;
        private int _lastDisplayedSeconds = -1;

        public void BindReferences(
            UserCurrencyBadge coinBadge,
            TextMeshProUGUI coinLbl,
            Button hideUiBtn,
            TextMeshProUGUI hideUiLbl,
            GameObject overlayRoot,
            Button npcBtn,
            CharacterPortraitView portraitView,
            SpeechBubbleView bubble,
            Button sellBtn,
            Image sellBg,
            TextMeshProUGUI sellLbl,
            GameObject sellAccent,
            Button buyBtn,
            Image buyBg,
            TextMeshProUGUI buyLbl,
            GameObject buyAccent,
            ScrollRect scrollRect,
            RectTransform contentRoot,
            ShopOfferCardView cardPrefab,
            TMP_FontAsset headerFont,
            TMP_FontAsset bodyFont,
            Sprite clockIcon,
            Sprite pillBgSprite,
            TMP_FontAsset tmrFont,
            TextMeshProUGUI summaryLbl,
            TextMeshProUGUI detailLbl,
            TextMeshProUGUI timerLbl,
            Button clearBtn,
            Image totalCoinImg,
            TextMeshProUGUI totalLbl,
            Button execBtn,
            TextMeshProUGUI execLbl)
        {
            coinCurrencyBadge = coinBadge;
            coinAmountText = coinLbl;
            toggleUiButton = hideUiBtn;
            toggleUiLabel = hideUiLbl;
            shopOverlayRoot = overlayRoot;
            npcHitButton = npcBtn;
            npcPortraitView = portraitView;
            speechBubble = bubble;
            sellTabButton = sellBtn;
            sellTabBackground = sellBg;
            sellTabLabel = sellLbl;
            sellTabAccentBar = sellAccent;
            buyTabButton = buyBtn;
            buyTabBackground = buyBg;
            buyTabLabel = buyLbl;
            buyTabAccentBar = buyAccent;
            offerScrollRect = scrollRect;
            offerContentRoot = contentRoot;
            offerCardPrefab = cardPrefab;
            sectionHeaderFont = headerFont;
            emptyStateFont = bodyFont;
            clockIconSprite = clockIcon;
            pillSprite = pillBgSprite;
            timerFont = tmrFont;
            selectionSummaryText = summaryLbl;
            selectionDetailText = detailLbl;
            resetTimerText = timerLbl;
            clearSelectionButton = clearBtn;
            totalCoinIcon = totalCoinImg;
            totalAmountText = totalLbl;
            checkoutButton = execBtn;
            checkoutButtonLabel = execLbl;
        }

        private void Awake()
        {
            if (UserDataManager.Instance == null)
            {
                foreach (UserCurrencyBadge badge in GetComponentsInChildren<UserCurrencyBadge>(true))
                    badge.enabled = false;
            }

            if (toggleUiButton != null)
                toggleUiButton.onClick.AddListener(HandleToggleUiClicked);

            if (npcHitButton != null)
                npcHitButton.onClick.AddListener(HandleNpcClicked);

            if (sellTabButton != null)
                sellTabButton.onClick.AddListener(() => SwitchTab(ShopOfferTradeType.Sell));

            if (buyTabButton != null)
                buyTabButton.onClick.AddListener(() => SwitchTab(ShopOfferTradeType.Buy));

            if (clearSelectionButton != null)
                clearSelectionButton.onClick.AddListener(ClearSelection);

            if (checkoutButton != null)
                checkoutButton.onClick.AddListener(HandleCheckoutClicked);
        }

        private void OnEnable()
        {
            _activeTab = ShopOfferTradeType.Buy;
            UpdateTabVisuals();
            _dialogueSelector.ResetSession();
            _hasPlayedEnterDialogue = false;
            _lastDialogueEntry = null;

            if (npcPortraitView != null)
            {
                Sprite standSprite = npcPortraitView.PortraitImage != null
                    ? npcPortraitView.PortraitImage.sprite
                    : null;
                npcPortraitView.SetPortrait(ClerkProfileId, standSprite, CharacterExpressionIds.Default);
            }
        }

        private void OnDisable()
        {
            _hasPlayedEnterDialogue = false;
            _lastDialogueEntry = null;
        }

        private void Update()
        {
            UpdateResetTimer();

            if (Application.isPlaying && !_uiHidden && !_isBusy && _dialogueSelector.TickIdle(Time.deltaTime))
                TriggerDialogue(ShopDialogueType.Idle);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled && _spawnedSectionGrids.Count > 0)
                RebuildGridLayouts();
        }

        public void SetCatalog(
            IReadOnlyList<ShopOfferViewModel> offers,
            DateTime nextResetAtUtc,
            int currentCoinBalance,
            Func<int, int> getOwnedItemCount)
        {
            _allOffers.Clear();
            _offersById.Clear();
            _selectedCounts.Clear();

            if (offers != null)
            {
                for (int i = 0; i < offers.Count; i++)
                {
                    ShopOfferViewModel offer = offers[i];
                    if (offer == null) continue;
                    _allOffers.Add(offer);
                    _offersById[offer.OfferId] = offer;
                }
            }

            _nextResetAtUtc = DateTime.SpecifyKind(nextResetAtUtc, DateTimeKind.Utc);
            _resetEventRaised = false;
            _lastDisplayedSeconds = -1;

            ApplyBalances(currentCoinBalance, getOwnedItemCount);
            UpdateTabVisuals();
            RebuildOfferList();
            UpdateCheckoutBar();
            UpdateResetTimer();

            if (!_hasPlayedEnterDialogue)
            {
                _hasPlayedEnterDialogue = true;
                TriggerDialogue(
                    ShopDialogueType.Enter,
                    playPopIn: Application.isPlaying,
                    fallbackMessage: LocalizationManager.Get("UI_SHOP_DIALOGUE_GREETING_FALLBACK"));
            }
        }

        public void RefreshBalances(int currentCoinBalance, Func<int, int> getOwnedItemCount)
        {
            ApplyBalances(currentCoinBalance, getOwnedItemCount);
            PruneOverflowSelections();
            RebuildOfferList();
            UpdateCheckoutBar();
            _lastDisplayedSeconds = -1;
            UpdateResetTimer();
            RefreshToggleUiLabel();
        }

        public void ApplyTradeSuccess(
            string message,
            DateTime nextResetAtUtc,
            IReadOnlyDictionary<int, int> updatedUsages,
            int currentCoinBalance,
            Func<int, int> getOwnedItemCount)
        {
            _selectedCounts.Clear();
            _nextResetAtUtc = DateTime.SpecifyKind(nextResetAtUtc, DateTimeKind.Utc);
            _resetEventRaised = false;
            _lastDisplayedSeconds = -1;

            if (updatedUsages != null)
            {
                foreach (var kv in updatedUsages)
                {
                    if (_offersById.TryGetValue(kv.Key, out var offer))
                        offer.UsedCount = kv.Value;
                }
            }

            ApplyBalances(currentCoinBalance, getOwnedItemCount);
            RebuildOfferList();
            UpdateCheckoutBar();
            UpdateResetTimer();

            ShopDialogueType doneType = _activeTab == ShopOfferTradeType.Buy
                ? ShopDialogueType.BuyComplete
                : ShopDialogueType.SellComplete;
            TriggerDialogue(
                doneType,
                playPopIn: Application.isPlaying,
                fallbackMessage: string.IsNullOrEmpty(message) ? LocalizationManager.Get("UI_SHOP_DIALOGUE_COMPLETE_FALLBACK") : message);
        }

        public void TriggerDialogue(ShopDialogueType type, bool playPopIn = true, string fallbackMessage = null)
        {
            ShopDialogueData entry = _dialogueSelector.Pick(type);
            string localized = entry != null ? entry.GetLocalizedText() : null;
            if (string.IsNullOrWhiteSpace(localized))
                localized = fallbackMessage;

            _lastDialogueEntry = entry;
            SetDialogue(localized, entry != null ? entry.expression : "default", playPopIn);
        }

        public void RefreshLocalizedDialogue()
        {
            if (_lastDialogueEntry == null) return;
            string localized = _lastDialogueEntry.GetLocalizedText();
            if (!string.IsNullOrWhiteSpace(localized))
                SetDialogue(localized, _lastDialogueEntry.expression, playPopIn: false);
        }

        public void SetDialogue(string message, bool playPopIn = true)
        {
            SetDialogue(message, "default", playPopIn);
        }

        public void SetDialogue(string message, string expression, bool playPopIn = true)
        {
            _dialogueSelector.ResetIdleTimer();
            ApplyExpression(expression);

            if (speechBubble == null) return;

            if (string.IsNullOrWhiteSpace(message))
            {
                speechBubble.Hide();
                return;
            }

            speechBubble.ShowImmediate(
                message,
                speakerName: ResolveClerkSpeakerName(),
                showNextIndicator: false,
                playPopIn: playPopIn && Application.isPlaying);
            speechBubble.SetTailVisible(true);
            speechBubble.SetTailOffsetX(ClerkBubbleTailOffsetX);
        }

        private static string ResolveClerkSpeakerName()
        {
            return LocalizationManager.HasKey(ClerkSpeakerNameKey)
                ? LocalizationManager.Get(ClerkSpeakerNameKey)
                : ClerkSpeakerNameFallback;
        }

        private void ApplyExpression(string expression)
        {
            if (npcPortraitView == null) return;

            string normalized = CharacterExpressionIds.Normalize(expression);
            if (string.IsNullOrEmpty(npcPortraitView.ProfileId))
            {
                Sprite standSprite = npcPortraitView.PortraitImage != null
                    ? npcPortraitView.PortraitImage.sprite
                    : null;
                npcPortraitView.SetPortrait(ClerkProfileId, standSprite, normalized);
            }
            else
            {
                npcPortraitView.SetExpression(normalized);
            }
        }

        public void SetBusy(bool busy)
        {
            _isBusy = busy;
            UpdateCheckoutBar();
        }

        public void SelectOfferForPreview(int offerId, int count)
        {
            if (!_offersById.TryGetValue(offerId, out var offer) || offer.TradeType != _activeTab || count <= 0)
                return;

            _selectedCounts[offerId] = count;
            RebuildOfferList();
            UpdateCheckoutBar();
        }

        private void ApplyBalances(int currentCoinBalance, Func<int, int> getOwnedItemCount)
        {
            _currentCoinBalance = Mathf.Max(0, currentCoinBalance);
            _getOwnedItemCount = getOwnedItemCount;

            for (int i = 0; i < _allOffers.Count; i++)
            {
                ShopOfferViewModel offer = _allOffers[i];
                offer.OwnedItemCount = _getOwnedItemCount != null ? Mathf.Max(0, _getOwnedItemCount(offer.ItemId)) : offer.OwnedItemCount;
            }

            if (UserDataManager.Instance != null && coinCurrencyBadge != null)
            {
                coinCurrencyBadge.SyncValue();
            }
            else if (coinAmountText != null)
            {
                coinAmountText.text = _currentCoinBalance.ToString("N0");
            }
        }

        private void SwitchTab(ShopOfferTradeType tab)
        {
            if (_activeTab == tab) return;
            _activeTab = tab;
            _selectedCounts.Clear();
            UpdateTabVisuals();
            RebuildOfferList();
            UpdateCheckoutBar();

            if (offerScrollRect != null)
                offerScrollRect.verticalNormalizedPosition = 1f;

            TriggerDialogue(_activeTab == ShopOfferTradeType.Buy
                ? ShopDialogueType.SelectBuyTab
                : ShopDialogueType.SelectSellTab);
        }

        private void UpdateTabVisuals()
        {
            bool isSell = _activeTab == ShopOfferTradeType.Sell;
            if (sellTabBackground != null) sellTabBackground.color = isSell ? TabActiveBg : TabInactiveBg;
            if (sellTabLabel != null) sellTabLabel.color = isSell ? TabActiveText : TabInactiveText;
            if (sellTabAccentBar != null) sellTabAccentBar.SetActive(isSell);
            if (buyTabBackground != null) buyTabBackground.color = !isSell ? TabActiveBg : TabInactiveBg;
            if (buyTabLabel != null) buyTabLabel.color = !isSell ? TabActiveText : TabInactiveText;
            if (buyTabAccentBar != null) buyTabAccentBar.SetActive(!isSell);

            if (sellTabButton != null)
            {
                RectTransform sellRt = sellTabButton.GetComponent<RectTransform>();
                sellRt.anchoredPosition = new Vector2(isSell ? -74f : -60f, sellRt.anchoredPosition.y);
                if (isSell) sellRt.SetAsLastSibling();
            }

            if (buyTabButton != null)
            {
                RectTransform buyRt = buyTabButton.GetComponent<RectTransform>();
                buyRt.anchoredPosition = new Vector2(!isSell ? -74f : -60f, buyRt.anchoredPosition.y);
                if (!isSell) buyRt.SetAsLastSibling();
            }
        }

        private void RebuildOfferList()
        {
            if (offerContentRoot == null || offerCardPrefab == null) return;

            for (int i = offerContentRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = offerContentRoot.GetChild(i).gameObject;
                if (Application.isPlaying)
                    Destroy(child);
                else
                    DestroyImmediate(child);
            }
            _spawnedContentObjects.Clear();
            _spawnedSectionGrids.Clear();
            _sectionTimerText = null;

            var specialOffers = new List<ShopOfferViewModel>();
            var normalOffers = new List<ShopOfferViewModel>();

            for (int i = 0; i < _allOffers.Count; i++)
            {
                ShopOfferViewModel offer = _allOffers[i];
                if (offer.TradeType != _activeTab) continue;

                if (_activeTab == ShopOfferTradeType.Sell && offer.IsDayLimited)
                    specialOffers.Add(offer);
                else
                    normalOffers.Add(offer);
            }

            specialOffers.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder) : a.OfferId.CompareTo(b.OfferId));
            normalOffers.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder) : a.OfferId.CompareTo(b.OfferId));

            if (_activeTab == ShopOfferTradeType.Sell)
            {
                if (specialOffers.Count > 0)
                    BuildSection(LocalizationManager.Get("UI_SHOP_SECTION_SPECIAL_SELL"), specialOffers, SectionSpecialColor, showResetTimer: true);

                if (normalOffers.Count > 0)
                    BuildSection(LocalizationManager.Get("UI_SHOP_SECTION_NORMAL_SELL"), normalOffers, SectionNormalColor);
            }
            else
            {
                if (normalOffers.Count > 0)
                    BuildSection(LocalizationManager.Get("UI_SHOP_SECTION_NORMAL_BUY"), normalOffers, SectionNormalColor);
            }

            if (specialOffers.Count == 0 && normalOffers.Count == 0)
                CreateEmptyLabel(LocalizationManager.Get("UI_SHOP_EMPTY_OFFERS"));

            RebuildGridLayouts();
            _lastDisplayedSeconds = -1;
            UpdateResetTimer();
        }

        private void BuildSection(string headerTitle, List<ShopOfferViewModel> offers, Color headerColor, bool showResetTimer = false)
        {
            CreateSectionHeader(headerTitle, headerColor, showResetTimer);

            GameObject gridGo = new GameObject("SectionGrid", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(offerContentRoot, false);
            _spawnedContentObjects.Add(gridGo);

            RectTransform gridRt = gridGo.GetComponent<RectTransform>();
            _spawnedSectionGrids.Add(gridRt);

            GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.Flexible;
            grid.cellSize = new Vector2(CardSquareSize, CardSquareSize);
            grid.spacing = new Vector2(CardSpacing, CardSpacing);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.childAlignment = TextAnchor.UpperLeft;

            for (int i = 0; i < offers.Count; i++)
            {
                ShopOfferViewModel offer = offers[i];
                ShopOfferCardView card = Instantiate(offerCardPrefab, gridRt, false);
                card.gameObject.SetActive(true);
                _selectedCounts.TryGetValue(offer.OfferId, out int selectedCount);
                card.Bind(offer, selectedCount, HandleIncrementOffer, HandleDecrementOffer);
            }
        }

        private void RebuildGridLayouts()
        {
            if (offerContentRoot == null) return;

            LayoutRebuilder.ForceRebuildLayoutImmediate(offerContentRoot);
            for (int i = 0; i < _spawnedSectionGrids.Count; i++)
            {
                if (_spawnedSectionGrids[i] != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(_spawnedSectionGrids[i]);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(offerContentRoot);
        }

        private void CreateSectionHeader(string title, Color textColor, bool showResetTimer)
        {
            GameObject headerGo = new GameObject("SectionHeader", typeof(RectTransform), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
            headerGo.transform.SetParent(offerContentRoot, false);
            _spawnedContentObjects.Add(headerGo);

            RectTransform headerRt = headerGo.GetComponent<RectTransform>();
            _spawnedSectionGrids.Add(headerRt);

            LayoutElement le = headerGo.GetComponent<LayoutElement>();
            le.preferredHeight = 38f;

            HorizontalLayoutGroup hlg = headerGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(headerRt, false);
            titleGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 38f);
            TextMeshProUGUI tmp = titleGo.GetComponent<TextMeshProUGUI>();
            if (sectionHeaderFont != null) tmp.font = sectionHeaderFont;
            tmp.fontSize = 20f;
            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            LocalizedText.ApplyFont(tmp);
            tmp.text = title;

            if (showResetTimer)
                CreateHeaderResetTimerPill(headerRt);
        }

        private void CreateHeaderResetTimerPill(RectTransform headerRt)
        {
            GameObject pillGo = new GameObject("TimerPill", typeof(RectTransform), typeof(LayoutElement), typeof(Image), typeof(Outline), typeof(HorizontalLayoutGroup));
            pillGo.transform.SetParent(headerRt, false);

            LayoutElement pillLe = pillGo.GetComponent<LayoutElement>();
            pillLe.preferredWidth = 148f;
            pillLe.minWidth = 148f;
            pillLe.preferredHeight = 32f;

            RectTransform pillRt = pillGo.GetComponent<RectTransform>();
            pillRt.sizeDelta = new Vector2(148f, 32f);

            Image pillBg = pillGo.GetComponent<Image>();
            if (pillSprite != null)
            {
                pillBg.sprite = pillSprite;
                pillBg.type = Image.Type.Sliced;
            }
            pillBg.color = SectionTimerBgColor;
            pillBg.raycastTarget = false;

            Outline outline = pillGo.GetComponent<Outline>();
            outline.effectColor = new Color(SectionTimerOlive.r, SectionTimerOlive.g, SectionTimerOlive.b, 0.35f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);

            HorizontalLayoutGroup hlg = pillGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(12, 12, 0, 0);
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject iconGo = new GameObject("ClockIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(pillRt, false);
            iconGo.GetComponent<RectTransform>().sizeDelta = new Vector2(20f, 20f);
            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = clockIconSprite;
            iconImg.color = SectionTimerOlive;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            GameObject timerTextGo = new GameObject("TimerText", typeof(RectTransform), typeof(TextMeshProUGUI));
            timerTextGo.transform.SetParent(pillRt, false);
            timerTextGo.GetComponent<RectTransform>().sizeDelta = new Vector2(96f, 26f);
            TextMeshProUGUI timerTmp = timerTextGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset chosenFont = timerFont != null ? timerFont : sectionHeaderFont;
            if (chosenFont != null) timerTmp.font = chosenFont;
            timerTmp.fontSize = 18f;
            timerTmp.color = SectionTimerOlive;
            timerTmp.alignment = TextAlignmentOptions.Center;
            timerTmp.textWrappingMode = TextWrappingModes.NoWrap;
            timerTmp.raycastTarget = false;
            timerTmp.text = "--:--:--";

            _sectionTimerText = timerTmp;
        }

        private void CreateEmptyLabel(string text)
        {
            GameObject emptyGo = new GameObject("EmptyLabel", typeof(RectTransform), typeof(LayoutElement));
            emptyGo.transform.SetParent(offerContentRoot, false);
            _spawnedContentObjects.Add(emptyGo);

            LayoutElement le = emptyGo.GetComponent<LayoutElement>();
            le.preferredHeight = 120f;

            TextMeshProUGUI tmp = emptyGo.AddComponent<TextMeshProUGUI>();
            if (emptyStateFont != null) tmp.font = emptyStateFont;
            tmp.fontSize = 20f;
            tmp.color = MutedText;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            LocalizedText.ApplyFont(tmp);
            tmp.text = text;
        }

        private void HandleIncrementOffer(int offerId)
        {
            if (_isBusy || !_offersById.TryGetValue(offerId, out var offer) || offer.TradeType != _activeTab)
                return;

            _selectedCounts.TryGetValue(offerId, out int current);

            if (offer.IsLimitExhausted)
            {
                SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_LIMIT_REACHED", offer.DisplayName), "troubled");
                return;
            }

            if (current >= offer.RemainingDailyLimit)
            {
                SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_LIMIT_MAX", offer.DisplayName, offer.RemainingDailyLimit), "troubled");
                return;
            }

            if (offer.TradeType == ShopOfferTradeType.Sell)
            {
                int maxByOwned = offer.ItemCount > 0 ? offer.OwnedItemCount / offer.ItemCount : 0;
                if (maxByOwned <= 0)
                {
                    SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_NO_OWNED", offer.DisplayName), "troubled");
                    return;
                }
                if (current >= maxByOwned)
                {
                    SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_ALL_OWNED_SELECTED", offer.DisplayName), "troubled");
                    return;
                }
            }
            else
            {
                int otherCost = CalculateTotalSelectedCurrency(excludeOfferId: offerId);
                int nextTotalCost = otherCost + (current + 1) * offer.CurrencyAmount;
                if (nextTotalCost > _currentCoinBalance)
                {
                    SetDialogue(LocalizationManager.Get("UI_SHOP_DIALOGUE_NOT_ENOUGH_COIN"), "sweats");
                    return;
                }
            }

            _selectedCounts[offerId] = current + 1;
            _dialogueSelector.ResetIdleTimer();
            RebuildOfferList();
            UpdateCheckoutBar();
        }

        private void HandleDecrementOffer(int offerId)
        {
            if (_isBusy || !_selectedCounts.TryGetValue(offerId, out int current) || current <= 0)
                return;

            if (current <= 1)
                _selectedCounts.Remove(offerId);
            else
                _selectedCounts[offerId] = current - 1;

            _dialogueSelector.ResetIdleTimer();
            RebuildOfferList();
            UpdateCheckoutBar();
        }

        private void ClearSelection()
        {
            if (_isBusy || _selectedCounts.Count == 0) return;
            _selectedCounts.Clear();
            _dialogueSelector.ResetIdleTimer();
            RebuildOfferList();
            UpdateCheckoutBar();
        }

        private void PruneOverflowSelections()
        {
            var keys = new List<int>(_selectedCounts.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                int offerId = keys[i];
                if (!_offersById.TryGetValue(offerId, out var offer) || offer.TradeType != _activeTab)
                {
                    _selectedCounts.Remove(offerId);
                    continue;
                }

                int cap = offer.RemainingDailyLimit;
                if (offer.TradeType == ShopOfferTradeType.Sell)
                    cap = Mathf.Min(cap, offer.ItemCount > 0 ? offer.OwnedItemCount / offer.ItemCount : 0);

                if (cap <= 0)
                    _selectedCounts.Remove(offerId);
                else if (_selectedCounts[offerId] > cap)
                    _selectedCounts[offerId] = cap;
            }
        }

        private int CalculateTotalSelectedCurrency(int excludeOfferId = 0)
        {
            int total = 0;
            foreach (var kv in _selectedCounts)
            {
                if (kv.Key == excludeOfferId || kv.Value <= 0) continue;
                if (_offersById.TryGetValue(kv.Key, out var offer))
                    total += offer.CurrencyAmount * kv.Value;
            }
            return total;
        }

        private void UpdateCheckoutBar()
        {
            int kindCount = 0;
            int totalTrades = 0;
            int totalCurrency = 0;
            var detailEntries = new List<string>();

            foreach (var kv in _selectedCounts)
            {
                if (kv.Value <= 0 || !_offersById.TryGetValue(kv.Key, out var offer)) continue;
                kindCount++;
                totalTrades += kv.Value;
                totalCurrency += offer.CurrencyAmount * kv.Value;
                detailEntries.Add($"{offer.DisplayName}x{kv.Value}");
            }

            if (selectionSummaryText != null)
            {
                LocalizedText.ApplyFont(selectionSummaryText);
                selectionSummaryText.text = kindCount > 0
                    ? LocalizationManager.Get("UI_SHOP_SELECT_SUMMARY_FORMAT", kindCount, totalTrades)
                    : LocalizationManager.Get("UI_SHOP_SELECT_PROMPT");
            }

            if (selectionDetailText != null)
            {
                LocalizedText.ApplyFont(selectionDetailText);
                selectionDetailText.text = detailEntries.Count > 0
                    ? string.Join(", ", detailEntries)
                    : LocalizationManager.Get("UI_SHOP_RECEIPT_HINT");
            }

            if (totalAmountText != null)
            {
                bool isSell = _activeTab == ShopOfferTradeType.Sell;
                if (totalCurrency > 0)
                {
                    totalAmountText.text = isSell ? $"+{totalCurrency:N0}" : $"-{totalCurrency:N0}";
                    totalAmountText.color = isSell ? PositiveGreen : SpendEspresso;
                }
                else
                {
                    totalAmountText.text = "0";
                    totalAmountText.color = MutedText;
                }
            }

            bool hasSelection = totalTrades > 0;
            if (clearSelectionButton != null)
                clearSelectionButton.interactable = !_isBusy && hasSelection;

            if (checkoutButton != null)
                checkoutButton.interactable = !_isBusy && hasSelection;

            if (checkoutButtonLabel != null)
            {
                LocalizedText.ApplyFont(checkoutButtonLabel);
                checkoutButtonLabel.text = _activeTab == ShopOfferTradeType.Sell
                    ? LocalizationManager.Get("UI_SHOP_BTN_SELL")
                    : LocalizationManager.Get("UI_SHOP_BTN_BUY");
            }
        }

        private void UpdateResetTimer()
        {
            if (_sectionTimerText == null && resetTimerText == null) return;

            if (_nextResetAtUtc == default)
            {
                ApplyTimerText("--:--:--");
                return;
            }

            TimeSpan remaining = _nextResetAtUtc - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                if (_lastDisplayedSeconds != 0)
                {
                    _lastDisplayedSeconds = 0;
                    ApplyTimerText("00:00:00");
                }

                if (!_resetEventRaised)
                {
                    _resetEventRaised = true;
                    OnResetTimerExpired?.Invoke();
                }
                return;
            }

            int totalSeconds = (int)remaining.TotalSeconds;
            if (totalSeconds == _lastDisplayedSeconds) return;
            _lastDisplayedSeconds = totalSeconds;

            int hours = (int)remaining.TotalHours;
            ApplyTimerText($"{hours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}");
        }

        private void ApplyTimerText(string hms)
        {
            if (_sectionTimerText != null)
                _sectionTimerText.text = hms;

            if (resetTimerText != null)
            {
                LocalizedText.ApplyFont(resetTimerText);
                resetTimerText.text = LocalizationManager.Get("UI_SHOP_RESET_TIMER_FORMAT", hms);
            }
        }

        private void HandleCheckoutClicked()
        {
            if (_isBusy || _selectedCounts.Count == 0) return;
            _dialogueSelector.ResetIdleTimer();

            var items = new List<(int OfferId, int Count)>(_selectedCounts.Count);
            foreach (var kv in _selectedCounts)
            {
                if (kv.Value > 0)
                    items.Add((kv.Key, kv.Value));
            }

            if (items.Count > 0)
                OnTradeRequested?.Invoke(items);
        }

        private void HandleNpcClicked()
        {
            TriggerDialogue(_dialogueSelector.RecordTouch());
        }

        private void HandleToggleUiClicked()
        {
            _uiHidden = !_uiHidden;
            if (shopOverlayRoot != null)
                shopOverlayRoot.SetActive(!_uiHidden);
            RefreshToggleUiLabel();
        }

        private void RefreshToggleUiLabel()
        {
            if (toggleUiLabel == null) return;
            LocalizedText.ApplyFont(toggleUiLabel);
            toggleUiLabel.text = _uiHidden
                ? LocalizationManager.Get("UI_SHOP_BTN_SHOW_UI")
                : LocalizationManager.Get("UI_SHOP_BTN_HIDE_UI");
        }
    }
}
