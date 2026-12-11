using UnityEngine;
using System.Collections.Generic;

namespace Scavenger.UI
{
    public class StageInfoPanel : MonoBehaviour
    {
        [Header("Member Cards")]
        [SerializeField] private MemberCard myMemberCard;
        [SerializeField] private List<MemberCard> partyMemberCards = new List<MemberCard>();

        [Header("UI Elements")]
        [SerializeField] private GameObject supportButtonObject;
        [SerializeField] private TMPro.TextMeshProUGUI stageTitleText;
        [SerializeField] private TMPro.TextMeshProUGUI stageDescriptionText;
        [SerializeField] private UnityEngine.UI.Image backgroundImage;
        [SerializeField] private Transform enemiesRowContainer;
        [SerializeField] private Transform rewardsRowContainer;
        [SerializeField] private ItemSlotWrapper slotPrefab;

        [Header("Stamina Cost Bubble")]
        [SerializeField] private GameObject staminaCostBubbleRoot;
        [SerializeField] private TMPro.TextMeshProUGUI staminaCostText;

        private static readonly Color StaminaSufficientTextColor = new Color(0.169f, 0.149f, 0.137f, 1f);
        private static readonly Color StaminaInsufficientTextColor = new Color(0.784f, 0.243f, 0.192f, 1f);

        private const float SLOT_SIZE = 88f;

        private int _currentStageId = 1;
        private bool _isMyReady = false;
        private bool _hasCachedSupportLayout = false;
        private Vector2 _supportButtonInitialPos;
        private float _supportButtonYOffsetFromFirstCard;
        private readonly List<ItemSlotWrapper> _enemySlots = new List<ItemSlotWrapper>();
        private readonly List<ItemSlotWrapper> _rewardSlots = new List<ItemSlotWrapper>();
        private readonly List<Scavenger.Network.UserInfo> _otherMembersBuffer = new List<Scavenger.Network.UserInfo>(3);

        public void SetMyReadyState(bool isReady)
        {
            _isMyReady = isReady;
            if (myMemberCard != null)
            {
                myMemberCard.SetReady(_isMyReady);
            }
        }

        public void SetStageForNextOpen(int stageId)
        {
            if (stageId > 0)
            {
                _currentStageId = stageId;
            }
        }

        private void Awake()
        {
            CacheSupportButtonLayoutIfNeeded();

            if (supportButtonObject != null)
            {
                var btn = supportButtonObject.GetComponentInChildren<UnityEngine.UI.Button>(true);
                if (btn != null)
                {
                    btn.onClick.RemoveListener(OnClickSupportButton);
                    btn.onClick.AddListener(OnClickSupportButton);
                }
            }
        }

        private void CacheSupportButtonLayoutIfNeeded()
        {
            if (_hasCachedSupportLayout || supportButtonObject == null) return;
            var supportRect = supportButtonObject.transform as RectTransform;
            if (supportRect == null) return;

            _supportButtonInitialPos = supportRect.anchoredPosition;
            _supportButtonYOffsetFromFirstCard = 0f;

            if (partyMemberCards != null && partyMemberCards.Count > 0 && partyMemberCards[0] != null)
            {
                var firstCardRect = partyMemberCards[0].transform as RectTransform;
                if (firstCardRect != null)
                {
                    _supportButtonYOffsetFromFirstCard = _supportButtonInitialPos.y - firstCardRect.anchoredPosition.y;
                }
            }

            _hasCachedSupportLayout = true;
        }

        private void OnClickSupportButton()
        {
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ShowPopup<InviteFriendPopup>(OutGamePopupType.InviteFriend);
            }
        }

        private void OnEnable()
        {
            _isMyReady = false;

            if (OutGameUIManager.Instance != null && OutGameUIManager.Instance.SelectedStageId > 0)
            {
                _currentStageId = OutGameUIManager.Instance.SelectedStageId;
            }

            LocalizationManager.OnLanguageChanged += RefreshUI;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnCurrencyDataUpdated -= RefreshStaminaCostBubble;
                UserDataManager.Instance.OnCurrencyDataUpdated += RefreshStaminaCostBubble;
            }

            var partyManager = Scavenger.Network.NetworkPartyManager.EnsureInstance();
            if (!partyManager.IsConnected)
            {
                partyManager.Connect();
            }

            partyManager.OnPartyMembersUpdated -= RefreshUI;
            partyManager.OnPartyMembersUpdated += RefreshUI;

            RefreshUI();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshUI;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnCurrencyDataUpdated -= RefreshStaminaCostBubble;
            }

            if (Scavenger.Network.NetworkPartyManager.Instance != null)
            {
                Scavenger.Network.NetworkPartyManager.Instance.OnPartyMembersUpdated -= RefreshUI;
            }
        }

        public void RefreshUI()
        {
            RefreshStageDetails();

            bool isMultiplay = Scavenger.Network.NetworkPartyManager.Instance != null && Scavenger.Network.NetworkPartyManager.Instance.IsMultiplay;

            // 1. 로컬 유저 본인의 덱 정보 갱신
            if (myMemberCard != null && UserDataManager.Instance != null)
            {
                // UserDataManager에서 저장된 4인 덱 정보를 가져와 카드에 세팅
                myMemberCard.SetDeck(UserDataManager.Instance.SelectedDeck);

                // 로컬 유저의 레디 상태 갱신
                bool isMyReady = _isMyReady;
                if (isMultiplay && Scavenger.Network.NetworkPartyManager.Instance.PartyMembers != null)
                {
                    var myInfo = Scavenger.Network.NetworkPartyManager.Instance.PartyMembers.Find(Scavenger.Network.NetworkPartyManager.IsLocalUser);
                    if (myInfo != null)
                    {
                        isMyReady = myInfo.isReady;
                        _isMyReady = isMyReady;
                    }
                }
                myMemberCard.SetReady(isMyReady);
            }

            var partyManager = Scavenger.Network.NetworkPartyManager.Instance;
            var partyMembers = isMultiplay && partyManager != null ? partyManager.PartyMembers : null;

            _otherMembersBuffer.Clear();
            if (partyMembers != null)
            {
                foreach (var m in partyMembers)
                {
                    if (!Scavenger.Network.NetworkPartyManager.IsLocalUser(m))
                    {
                        _otherMembersBuffer.Add(m);
                    }
                }
            }

            if (supportButtonObject != null)
            {
                CacheSupportButtonLayoutIfNeeded();

                int partyCount = partyMembers != null ? partyMembers.Count : 0;
                bool showSupport = partyCount < 4;
                supportButtonObject.SetActive(showSupport);

                if (showSupport && _hasCachedSupportLayout)
                {
                    var supportRect = supportButtonObject.transform as RectTransform;
                    if (supportRect != null)
                    {
                        int targetCardIndex = _otherMembersBuffer.Count;
                        if (targetCardIndex <= 0)
                        {
                            supportRect.anchoredPosition = _supportButtonInitialPos;
                        }
                        else if (partyMemberCards != null && targetCardIndex < partyMemberCards.Count && partyMemberCards[targetCardIndex] != null)
                        {
                            var targetCardRect = partyMemberCards[targetCardIndex].transform as RectTransform;
                            if (targetCardRect != null)
                            {
                                supportRect.anchoredPosition = new Vector2(
                                    _supportButtonInitialPos.x,
                                    targetCardRect.anchoredPosition.y + _supportButtonYOffsetFromFirstCard);
                            }
                        }
                    }
                }
            }

            // 2. 파티 멤버들의 덱 정보 갱신
            if (partyMemberCards != null)
            {
                for (int i = 0; i < partyMemberCards.Count; i++)
                {
                    if (partyMemberCards[i] == null) continue;

                    // 멀티플레이가 아니면 파티원 카드를 모두 끕니다.
                    if (!isMultiplay || partyMembers == null)
                    {
                        partyMemberCards[i].gameObject.SetActive(false);
                        continue;
                    }

                    if (i < _otherMembersBuffer.Count)
                    {
                        var member = _otherMembersBuffer[i];
                        partyMemberCards[i].gameObject.SetActive(true);
                        partyMemberCards[i].SetMemberName(member.username);
                        partyMemberCards[i].SetReady(member.isReady);

                        if (member.selectedCharIds != null)
                        {
                            partyMemberCards[i].SetDeck(member.selectedCharIds.ToArray());
                        }
                    }
                    else
                    {
                        partyMemberCards[i].gameObject.SetActive(false);
                    }
                }
            }
        }

        private void RefreshStageDetails()
        {
            if (DataManager.Instance == null) return;

            StageData stageData = DataManager.Instance.GetData<StageData>("Stage", _currentStageId);
            if (stageData == null) return;

            if (stageTitleText != null)
            {
                LocalizedText.ApplyFont(stageTitleText);
                stageTitleText.text = stageData.GetLocalizedName();
            }

            if (stageDescriptionText != null)
            {
                LocalizedText.ApplyFont(stageDescriptionText);
                stageDescriptionText.text = stageData.GetLocalizedDesc();
            }

            if (backgroundImage != null && !string.IsNullOrEmpty(stageData.bgIllustration))
            {
                Sprite sp = SpriteManager.Instance.LoadSprite(stageData.bgIllustration);
                if (sp != null)
                {
                    backgroundImage.sprite = sp;
                    var fitter = backgroundImage.GetComponent<UnityEngine.UI.AspectRatioFitter>();
                    if (fitter != null && sp.rect.height > 0f)
                    {
                        fitter.aspectRatio = sp.rect.width / sp.rect.height;
                    }
                }
            }

            RefreshEnemySlots(stageData);
            RefreshRewardSlots(stageData);
            RefreshStaminaCostBubble();
        }

        private void RefreshStaminaCostBubble()
        {
            StageData stageData = DataManager.Instance != null
                ? DataManager.Instance.GetData<StageData>("Stage", _currentStageId)
                : null;
            int cost = stageData != null ? Mathf.Max(0, stageData.staminaCost) : 10;

            if (staminaCostBubbleRoot != null)
            {
                staminaCostBubbleRoot.SetActive(cost > 0);
            }

            if (cost <= 0 || staminaCostText == null) return;

            LocalizedText.ApplyFont(staminaCostText);
            staminaCostText.text = LocalizationManager.HasKey("UI_STAGEINFO_STAMINA_COST_FORMAT")
                ? string.Format(LocalizationManager.Get("UI_STAGEINFO_STAMINA_COST_FORMAT"), cost)
                : $"피로도 -{cost}";

            bool insufficient = UserDataManager.Instance != null
                && UserDataManager.Instance.GetCurrentStamina() < cost;
            staminaCostText.color = insufficient ? StaminaInsufficientTextColor : StaminaSufficientTextColor;

            if (staminaCostBubbleRoot != null && staminaCostBubbleRoot.transform is RectTransform bubbleRt)
            {
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(bubbleRt);
            }
        }

        private void RefreshEnemySlots(StageData stageData)
        {
            if (enemiesRowContainer == null) return;

            CacheExistingSlotsIfNeeded(enemiesRowContainer, _enemySlots);

            int count = stageData.mainEnemies != null ? stageData.mainEnemies.Length : 0;
            int validIndex = 0;

            for (int i = 0; i < count; i++)
            {
                int enemyId = stageData.mainEnemies[i];
                if (enemyId <= 0) continue;

                EnemyData enemyData = DataManager.Instance.GetData<EnemyData>("Enemy", enemyId);
                if (enemyData == null) continue;

                Sprite icon = !string.IsNullOrEmpty(enemyData.icon)
                    ? SpriteManager.Instance.LoadSprite(enemyData.icon)
                    : null;

                ItemSlotWrapper slot = GetOrCreateSlot(enemiesRowContainer, _enemySlots, validIndex);
                if (slot != null)
                {
                    slot.gameObject.SetActive(true);
                    slot.SetEnemyIconData(icon, enemyData.id);
                    validIndex++;
                }
            }

            for (int i = validIndex; i < _enemySlots.Count; i++)
            {
                if (_enemySlots[i] != null)
                {
                    _enemySlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void RefreshRewardSlots(StageData stageData)
        {
            if (rewardsRowContainer == null) return;

            CacheExistingSlotsIfNeeded(rewardsRowContainer, _rewardSlots);

            int count = stageData.mainRewards != null ? stageData.mainRewards.Length : 0;
            int validIndex = 0;

            for (int i = 0; i < count; i++)
            {
                int itemId = stageData.mainRewards[i];
                if (itemId <= 0) continue;

                ItemData itemData = DataManager.Instance.GetData<ItemData>("Item", itemId);
                if (itemData == null) continue;

                Sprite icon = !string.IsNullOrEmpty(itemData.uiResource)
                    ? SpriteManager.Instance.LoadSprite(itemData.uiResource)
                    : null;

                ItemSlotWrapper slot = GetOrCreateSlot(rewardsRowContainer, _rewardSlots, validIndex);
                if (slot != null)
                {
                    slot.gameObject.SetActive(true);
                    slot.SetIconOnlyData(icon, itemData.id);
                    validIndex++;
                }
            }

            for (int i = validIndex; i < _rewardSlots.Count; i++)
            {
                if (_rewardSlots[i] != null)
                {
                    _rewardSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void CacheExistingSlotsIfNeeded(Transform container, List<ItemSlotWrapper> pool)
        {
            pool.RemoveAll(s => s == null);
            if (pool.Count > 0 || container == null) return;

            for (int i = 0; i < container.childCount; i++)
            {
                var slot = container.GetChild(i).GetComponent<ItemSlotWrapper>();
                if (slot != null)
                {
                    ConfigureSlotSize(slot);
                    pool.Add(slot);
                }
            }
        }

        private ItemSlotWrapper GetOrCreateSlot(Transform container, List<ItemSlotWrapper> pool, int index)
        {
            if (index < pool.Count && pool[index] != null)
            {
                return pool[index];
            }

            if (slotPrefab == null)
            {
                slotPrefab = Resources.Load<ItemSlotWrapper>("UIPrefabs/Node/ItemSlotWrapper");
                if (slotPrefab == null) return null;
            }

            ItemSlotWrapper inst = Instantiate(slotPrefab, container);
            inst.name = $"ItemSlotWrapper ({index})";
            ConfigureSlotSize(inst);
            pool.Add(inst);
            return inst;
        }

        private static void ConfigureSlotSize(ItemSlotWrapper slot)
        {
            if (slot == null) return;

            if (slot.transform is RectTransform rt)
            {
                rt.localScale = Vector3.one;
                rt.sizeDelta = new Vector2(SLOT_SIZE, SLOT_SIZE);
            }

            var le = slot.GetComponent<UnityEngine.UI.LayoutElement>();
            if (le != null)
            {
                le.preferredWidth = SLOT_SIZE;
                le.preferredHeight = SLOT_SIZE;
                le.minWidth = SLOT_SIZE;
                le.minHeight = SLOT_SIZE;
            }
        }
    }
}
