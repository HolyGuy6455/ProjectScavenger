using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Fullscreen clipboard/notebook Friend Management panel view.
    /// Pure presentation & user-input events; network logic is wired externally.
    /// </summary>
    public class FriendPanelView : MonoBehaviour
    {
        [Header("Header")]
        [SerializeField] private TextMeshProUGUI myUidText;
        [SerializeField] private Button copyMyUidButton;
        [SerializeField] private TextMeshProUGUI copyMyUidButtonLabel;

        [Header("Notebook Index Tabs")]
        [SerializeField] private Button friendsTabButton;
        [SerializeField] private Image friendsTabBg;
        [SerializeField] private TextMeshProUGUI friendsTabLabel;
        [SerializeField] private GameObject friendsTabAccent;

        [SerializeField] private Button requestsTabButton;
        [SerializeField] private Image requestsTabBg;
        [SerializeField] private TextMeshProUGUI requestsTabLabel;
        [SerializeField] private GameObject requestsTabAccent;
        [SerializeField] private GameObject requestsBadgeRoot;
        [SerializeField] private TextMeshProUGUI requestsBadgeText;

        [SerializeField] private Button addTabButton;
        [SerializeField] private Image addTabBg;
        [SerializeField] private TextMeshProUGUI addTabLabel;
        [SerializeField] private GameObject addTabAccent;

        [Header("Tab Content Roots")]
        [SerializeField] private GameObject friendsTabRoot;
        [SerializeField] private GameObject requestsTabRoot;
        [SerializeField] private GameObject addTabRoot;

        [Header("Friends Tab")]
        [SerializeField] private TextMeshProUGUI friendsSummaryText;
        [SerializeField] private Button refreshFriendsButton;
        [SerializeField] private ScrollRect friendsScrollRect;
        [SerializeField] private RectTransform friendsGridRoot;
        [SerializeField] private GameObject friendsEmptyRoot;

        [Header("Requests Tab")]
        [SerializeField] private TextMeshProUGUI requestsSummaryText;
        [SerializeField] private Button refreshRequestsButton;
        [SerializeField] private ScrollRect requestsScrollRect;
        [SerializeField] private TextMeshProUGUI incomingSectionHeaderText;
        [SerializeField] private RectTransform incomingGridRoot;
        [SerializeField] private GameObject incomingEmptyRoot;
        [SerializeField] private TextMeshProUGUI outgoingSectionHeaderText;
        [SerializeField] private RectTransform outgoingGridRoot;
        [SerializeField] private GameObject outgoingEmptyRoot;

        [Header("Add Tab")]
        [SerializeField] private TMP_InputField uidSearchInput;
        [SerializeField] private Button searchUidButton;
        [SerializeField] private Button clearSearchButton;
        [SerializeField] private GameObject searchResultRoot;
        [SerializeField] private RectTransform searchResultCardSlot;
        [SerializeField] private GameObject searchNotFoundRoot;
        [SerializeField] private TextMeshProUGUI searchNotFoundText;
        [SerializeField] private Button refreshRecommendationsButton;
        [SerializeField] private ScrollRect recommendationsScrollRect;
        [SerializeField] private RectTransform recommendationsGridRoot;
        [SerializeField] private GameObject recommendationsEmptyRoot;

        [Header("Shared Card Prefab")]
        [SerializeField] private FriendCardView cardPrefab;

        public event Action<FriendTabType> OnTabChanged;
        public event Action OnCopyMyUidClicked;
        public event Action OnRefreshFriendsClicked;
        public event Action OnRefreshRequestsClicked;
        public event Action<string> OnSearchUidSubmitted;
        public event Action OnClearSearchClicked;
        public event Action OnRefreshRecommendationsClicked;

        public event Action<int> OnProfileClicked;
        public event Action<int> OnRemoveFriendClicked;
        public event Action<int> OnAcceptRequestClicked;
        public event Action<int> OnRejectRequestClicked;
        public event Action<int> OnCancelRequestClicked;
        public event Action<int> OnSendRequestClicked;

        private static readonly Color TabActiveBg = new Color(0.988f, 0.976f, 0.953f, 1f);
        private static readonly Color TabInactiveBg = new Color(0.886f, 0.839f, 0.753f, 1f);
        private static readonly Color TabActiveText = new Color(0.169f, 0.125f, 0.090f, 1f);
        private static readonly Color TabInactiveText = new Color(0.420f, 0.357f, 0.306f, 1f);

        private readonly List<FriendCardView> _spawnedFriends = new List<FriendCardView>();
        private readonly List<FriendCardView> _spawnedIncoming = new List<FriendCardView>();
        private readonly List<FriendCardView> _spawnedOutgoing = new List<FriendCardView>();
        private readonly List<FriendCardView> _spawnedRecommendations = new List<FriendCardView>();
        private FriendCardView _spawnedSearchCard;

        private FriendTabType _activeTab = FriendTabType.Friends;
        private bool _listenersBound;

        public FriendTabType ActiveTab => _activeTab;

        public void BindReferences(
            TextMeshProUGUI myUidLbl,
            Button copyUidBtn,
            TextMeshProUGUI copyUidLbl,
            Button fTabBtn, Image fTabBg, TextMeshProUGUI fTabLbl, GameObject fTabAccent,
            Button rTabBtn, Image rTabBg, TextMeshProUGUI rTabLbl, GameObject rTabAccent,
            GameObject rBadgeRoot, TextMeshProUGUI rBadgeText,
            Button aTabBtn, Image aTabBg, TextMeshProUGUI aTabLbl, GameObject aTabAccent,
            GameObject fRoot, GameObject rRoot, GameObject aRoot,
            TextMeshProUGUI fSummary, Button fRefreshBtn, ScrollRect fScroll, RectTransform fGrid, GameObject fEmpty,
            TextMeshProUGUI rSummary, Button rRefreshBtn, ScrollRect rScroll,
            TextMeshProUGUI inHeader, RectTransform inGrid, GameObject inEmpty,
            TextMeshProUGUI outHeader, RectTransform outGrid, GameObject outEmpty,
            TMP_InputField searchInput, Button searchBtn, Button clearBtn,
            GameObject searchResRoot, RectTransform searchCardSlot,
            GameObject notFoundRoot, TextMeshProUGUI notFoundTxt,
            Button recRefreshBtn, ScrollRect recScroll, RectTransform recGrid, GameObject recEmpty,
            FriendCardView cardViewPrefab)
        {
            myUidText = myUidLbl;
            copyMyUidButton = copyUidBtn;
            copyMyUidButtonLabel = copyUidLbl;
            friendsTabButton = fTabBtn;
            friendsTabBg = fTabBg;
            friendsTabLabel = fTabLbl;
            friendsTabAccent = fTabAccent;
            requestsTabButton = rTabBtn;
            requestsTabBg = rTabBg;
            requestsTabLabel = rTabLbl;
            requestsTabAccent = rTabAccent;
            requestsBadgeRoot = rBadgeRoot;
            requestsBadgeText = rBadgeText;
            addTabButton = aTabBtn;
            addTabBg = aTabBg;
            addTabLabel = aTabLbl;
            addTabAccent = aTabAccent;
            friendsTabRoot = fRoot;
            requestsTabRoot = rRoot;
            addTabRoot = aRoot;
            friendsSummaryText = fSummary;
            refreshFriendsButton = fRefreshBtn;
            friendsScrollRect = fScroll;
            friendsGridRoot = fGrid;
            friendsEmptyRoot = fEmpty;
            requestsSummaryText = rSummary;
            refreshRequestsButton = rRefreshBtn;
            requestsScrollRect = rScroll;
            incomingSectionHeaderText = inHeader;
            incomingGridRoot = inGrid;
            incomingEmptyRoot = inEmpty;
            outgoingSectionHeaderText = outHeader;
            outgoingGridRoot = outGrid;
            outgoingEmptyRoot = outEmpty;
            uidSearchInput = searchInput;
            searchUidButton = searchBtn;
            clearSearchButton = clearBtn;
            searchResultRoot = searchResRoot;
            searchResultCardSlot = searchCardSlot;
            searchNotFoundRoot = notFoundRoot;
            searchNotFoundText = notFoundTxt;
            refreshRecommendationsButton = recRefreshBtn;
            recommendationsScrollRect = recScroll;
            recommendationsGridRoot = recGrid;
            recommendationsEmptyRoot = recEmpty;
            cardPrefab = cardViewPrefab;
        }

        private void Awake()
        {
            EnsureListeners();
            ApplyTabVisuals();
        }

        public void SetMyUid(int uid)
        {
            if (myUidText != null)
            {
                LocalizedText.ApplyFont(myUidText);
                myUidText.text = uid > 0
                    ? LocalizationManager.Get("UI_FRIEND_MY_UID_FORMAT", uid)
                    : LocalizationManager.Get("UI_FRIEND_MY_UID_EMPTY");
            }
        }

        public void SetActiveTab(FriendTabType tab)
        {
            _activeTab = tab;
            ApplyTabVisuals();
            OnTabChanged?.Invoke(tab);
        }

        public void RenderFriends(IReadOnlyList<FriendCardViewModel> friends, int maxFriends)
        {
            int total = friends?.Count ?? 0;
            int onlineCount = 0;
            if (friends != null)
            {
                for (int i = 0; i < friends.Count; i++)
                {
                    if (friends[i] != null && friends[i].IsOnline) onlineCount++;
                }
            }

            if (friendsSummaryText != null)
            {
                LocalizedText.ApplyFont(friendsSummaryText);
                friendsSummaryText.text = LocalizationManager.Get("UI_FRIEND_SUMMARY_FORMAT", total, Mathf.Max(1, maxFriends), onlineCount);
            }

            PopulateGrid(friendsGridRoot, _spawnedFriends, friends);
            if (friendsEmptyRoot != null) friendsEmptyRoot.SetActive(total == 0);
            if (friendsScrollRect != null) friendsScrollRect.verticalNormalizedPosition = 1f;
        }

        public void RenderRequests(
            IReadOnlyList<FriendCardViewModel> incoming,
            IReadOnlyList<FriendCardViewModel> outgoing,
            int maxPending)
        {
            int inCount = incoming?.Count ?? 0;
            int outCount = outgoing?.Count ?? 0;

            if (requestsSummaryText != null)
            {
                LocalizedText.ApplyFont(requestsSummaryText);
                requestsSummaryText.text = LocalizationManager.Get("UI_FRIEND_REQUESTS_SUMMARY_FORMAT", inCount, outCount, Mathf.Max(1, maxPending));
            }

            if (incomingSectionHeaderText != null)
            {
                LocalizedText.ApplyFont(incomingSectionHeaderText);
                incomingSectionHeaderText.text = LocalizationManager.Get("UI_FRIEND_INCOMING_HEADER", inCount);
            }

            if (outgoingSectionHeaderText != null)
            {
                LocalizedText.ApplyFont(outgoingSectionHeaderText);
                outgoingSectionHeaderText.text = LocalizationManager.Get("UI_FRIEND_OUTGOING_HEADER", outCount);
            }

            if (requestsBadgeRoot != null)
            {
                requestsBadgeRoot.SetActive(inCount > 0);
            }

            if (requestsBadgeText != null)
            {
                LocalizedText.ApplyFont(requestsBadgeText);
                requestsBadgeText.text = inCount > 99 ? "99+" : inCount.ToString();
            }

            PopulateGrid(incomingGridRoot, _spawnedIncoming, incoming);
            if (incomingEmptyRoot != null) incomingEmptyRoot.SetActive(inCount == 0);

            PopulateGrid(outgoingGridRoot, _spawnedOutgoing, outgoing);
            if (outgoingEmptyRoot != null) outgoingEmptyRoot.SetActive(outCount == 0);

            if (requestsScrollRect != null) requestsScrollRect.verticalNormalizedPosition = 1f;
        }

        public void SetSearchResult(FriendCardViewModel result)
        {
            ClearSearchCard();
            if (result == null)
            {
                SetSearchNotFound(LocalizationManager.Get("UI_FRIEND_SEARCH_ERROR"));
                return;
            }

            if (searchResultRoot != null) searchResultRoot.SetActive(true);
            if (searchNotFoundRoot != null) searchNotFoundRoot.SetActive(false);

            if (searchResultCardSlot != null && cardPrefab != null)
            {
                _spawnedSearchCard = CreateCard(searchResultCardSlot, result);
            }
        }

        public void SetSearchNotFound(string message)
        {
            ClearSearchCard();
            if (searchResultRoot != null) searchResultRoot.SetActive(true);
            if (searchNotFoundRoot != null) searchNotFoundRoot.SetActive(true);
            if (searchNotFoundText != null)
            {
                LocalizedText.ApplyFont(searchNotFoundText);
                searchNotFoundText.text = string.IsNullOrEmpty(message)
                    ? LocalizationManager.Get("UI_FRIEND_SEARCH_NOT_FOUND")
                    : message;
            }
        }

        public void ClearSearchResult()
        {
            ClearSearchCard();
            if (searchResultRoot != null) searchResultRoot.SetActive(false);
            if (searchNotFoundRoot != null) searchNotFoundRoot.SetActive(false);
        }

        public void SetSearchInputText(string rawUid)
        {
            if (uidSearchInput != null)
            {
                string safe = rawUid ?? string.Empty;
                uidSearchInput.SetTextWithoutNotify(safe);
                if (uidSearchInput.placeholder != null)
                {
                    uidSearchInput.placeholder.gameObject.SetActive(string.IsNullOrEmpty(safe));
                }
                if (uidSearchInput.textComponent != null)
                {
                    uidSearchInput.textComponent.text = safe;
                    uidSearchInput.textComponent.SetAllDirty();
                }
            }
        }

        public void RenderRecommendations(IReadOnlyList<FriendCardViewModel> recommendations)
        {
            int count = recommendations?.Count ?? 0;
            PopulateGrid(recommendationsGridRoot, _spawnedRecommendations, recommendations);
            if (recommendationsEmptyRoot != null) recommendationsEmptyRoot.SetActive(count == 0);
            if (recommendationsScrollRect != null) recommendationsScrollRect.verticalNormalizedPosition = 1f;
        }

        private void ApplyTabVisuals()
        {
            SetTabState(friendsTabBg, friendsTabLabel, friendsTabAccent, friendsTabRoot, _activeTab == FriendTabType.Friends);
            SetTabState(requestsTabBg, requestsTabLabel, requestsTabAccent, requestsTabRoot, _activeTab == FriendTabType.Requests);
            SetTabState(addTabBg, addTabLabel, addTabAccent, addTabRoot, _activeTab == FriendTabType.Add);
        }

        private static void SetTabState(
            Image bg,
            TextMeshProUGUI label,
            GameObject accent,
            GameObject contentRoot,
            bool active)
        {
            if (bg != null) bg.color = active ? TabActiveBg : TabInactiveBg;
            if (label != null) label.color = active ? TabActiveText : TabInactiveText;
            if (accent != null) accent.SetActive(active);
            if (contentRoot != null) contentRoot.SetActive(active);
        }

        private void PopulateGrid(
            RectTransform container,
            List<FriendCardView> pool,
            IReadOnlyList<FriendCardViewModel> items)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null) DestroySafe(pool[i].gameObject);
            }
            pool.Clear();

            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    DestroySafe(container.GetChild(i).gameObject);
                }
            }

            if (container == null || cardPrefab == null || items == null) return;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] == null) continue;
                FriendCardView card = CreateCard(container, items[i]);
                if (card != null) pool.Add(card);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(container);
        }

        private FriendCardView CreateCard(RectTransform parent, FriendCardViewModel vm)
        {
            FriendCardView card = Instantiate(cardPrefab, parent, false);
            card.OnProfileClicked += HandleCardProfileClicked;
            card.OnPrimaryActionClicked += HandleCardPrimaryAction;
            card.OnSecondaryActionClicked += HandleCardSecondaryAction;
            card.Setup(vm);
            return card;
        }

        private void ClearSearchCard()
        {
            if (_spawnedSearchCard != null)
            {
                DestroySafe(_spawnedSearchCard.gameObject);
                _spawnedSearchCard = null;
            }

            if (searchResultCardSlot != null)
            {
                for (int i = searchResultCardSlot.childCount - 1; i >= 0; i--)
                {
                    DestroySafe(searchResultCardSlot.GetChild(i).gameObject);
                }
            }
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private void HandleCardProfileClicked(int userId) => OnProfileClicked?.Invoke(userId);

        private void HandleCardPrimaryAction(int userId, FriendCardMode mode)
        {
            switch (mode)
            {
                case FriendCardMode.Friend:
                    OnProfileClicked?.Invoke(userId);
                    break;
                case FriendCardMode.IncomingRequest:
                    OnAcceptRequestClicked?.Invoke(userId);
                    break;
                case FriendCardMode.OutgoingRequest:
                    OnCancelRequestClicked?.Invoke(userId);
                    break;
                case FriendCardMode.Addable:
                    OnSendRequestClicked?.Invoke(userId);
                    break;
            }
        }

        private void HandleCardSecondaryAction(int userId, FriendCardMode mode)
        {
            switch (mode)
            {
                case FriendCardMode.Friend:
                    OnRemoveFriendClicked?.Invoke(userId);
                    break;
                case FriendCardMode.IncomingRequest:
                    OnRejectRequestClicked?.Invoke(userId);
                    break;
            }
        }

        private void EnsureListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            if (copyMyUidButton != null)
                copyMyUidButton.onClick.AddListener(() => OnCopyMyUidClicked?.Invoke());

            if (friendsTabButton != null)
                friendsTabButton.onClick.AddListener(() => SetActiveTab(FriendTabType.Friends));

            if (requestsTabButton != null)
                requestsTabButton.onClick.AddListener(() => SetActiveTab(FriendTabType.Requests));

            if (addTabButton != null)
                addTabButton.onClick.AddListener(() => SetActiveTab(FriendTabType.Add));

            if (refreshFriendsButton != null)
                refreshFriendsButton.onClick.AddListener(() => OnRefreshFriendsClicked?.Invoke());

            if (refreshRequestsButton != null)
                refreshRequestsButton.onClick.AddListener(() => OnRefreshRequestsClicked?.Invoke());

            if (searchUidButton != null)
                searchUidButton.onClick.AddListener(SubmitUidSearch);

            if (uidSearchInput != null)
                uidSearchInput.onSubmit.AddListener(_ => SubmitUidSearch());

            if (clearSearchButton != null)
                clearSearchButton.onClick.AddListener(() =>
                {
                    if (uidSearchInput != null) uidSearchInput.text = string.Empty;
                    ClearSearchResult();
                    OnClearSearchClicked?.Invoke();
                });

            if (refreshRecommendationsButton != null)
                refreshRecommendationsButton.onClick.AddListener(() => OnRefreshRecommendationsClicked?.Invoke());
        }

        private void SubmitUidSearch()
        {
            string raw = uidSearchInput != null ? uidSearchInput.text : string.Empty;
            OnSearchUidSubmitted?.Invoke(raw);
        }
    }
}
