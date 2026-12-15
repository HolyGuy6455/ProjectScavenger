using System;
using System.Collections;
using System.Collections.Generic;
using Scavenger.Network.DTOs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 스토리, 로비 자동 수령, 이벤트, 퀘스트 등에서 공용으로 사용하는 화이트 와이드 보상 획득 팝업입니다.
    /// </summary>
    public class RewardClaimPopup : MonoBehaviour, IOutGameBackHandler
    {
        public void HandleBack() => Close();

        private const string DefaultTitleKey = "UI_REWARD_CLAIM_TITLE";
        private const string DefaultTitleFallback = "보상 획득";
        private const string MultiGroupDescKey = "UI_REWARD_CLAIM_MULTI_DESC";
        private const string MultiGroupDescFallback = "미수령 보상을 모두 수령했습니다.";
        private const string StoryFirstClearFallback = "스토리 최초 감상 보상을 획득했습니다.";
        private const string DefaultSingleDescFallback = "보상을 획득했습니다.";
        private const string TapToContinueKey = "UI_COMMON_TAP_TO_CONTINUE";
        private const string TapToContinueFallback = "화면을 터치하여 계속하기";
        private const float CloseInputGuardSeconds = 0.25f;

        [Header("텍스트")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI subtitleText;
        [SerializeField] private TextMeshProUGUI tapToContinueText;

        [Header("배경 및 연출")]
        [SerializeField] private Button backdropCloseButton;
        [SerializeField] private RectTransform bannerRect;
        [SerializeField] private RectTransform emblemRect;

        [Header("보상 목록")]
        [SerializeField] private ScrollRect rewardScrollRect;
        [SerializeField] private Graphic rewardViewportGraphic;
        [SerializeField] private RectTransform rewardContent;
        [SerializeField] private HorizontalLayoutGroup rewardLayoutGroup;
        [SerializeField] private ContentSizeFitter rewardContentSizeFitter;
        [SerializeField] private ItemSlotWrapper slotPrefab;
        [SerializeField, Min(1)] private int scrollThreshold = 5;
        [SerializeField] private Vector2 slotSize = new Vector2(144f, 252f);

        private readonly List<QuestRewardDto> _rewards = new List<QuestRewardDto>();
        private readonly List<ItemSlotWrapper> _slotPool = new List<ItemSlotWrapper>();

        private string _titleKeyOrText;
        private string _titleFallback;
        private string _subtitleKeyOrText;
        private string _subtitleFallback;
        private Action _onClose;
        private Coroutine _openAnimCoroutine;
        private float _interactableAfterTime;
        private bool _isOpen;
        private bool _isClosing;

        private void Awake()
        {
            if (backdropCloseButton != null)
            {
                backdropCloseButton.onClick.AddListener(HandleBackdropClicked);
            }
        }

        private void OnEnable()
        {
            _isOpen = true;
            _isClosing = false;
            _interactableAfterTime = Time.unscaledTime + CloseInputGuardSeconds;

            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
            RefreshLocalizedTexts();
            RefreshSlots();
            PlayOpenAnimation();
        }

        private void Update()
        {
            if (tapToContinueText == null || !isActiveAndEnabled) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.6f);
            Color c = tapToContinueText.color;
            c.a = Mathf.Lerp(0.55f, 1.0f, pulse);
            tapToContinueText.color = c;
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;

            if (_openAnimCoroutine != null)
            {
                StopCoroutine(_openAnimCoroutine);
                _openAnimCoroutine = null;
            }

            if (bannerRect != null) bannerRect.localScale = Vector3.one;
            if (emblemRect != null) emblemRect.localScale = Vector3.one;

            _isOpen = false;
            _isClosing = false;
        }

        private void OnDestroy()
        {
            if (backdropCloseButton != null)
            {
                backdropCloseButton.onClick.RemoveListener(HandleBackdropClicked);
            }
        }

        /// <summary>
        /// 서버 대기 보상 수령 응답을 바탕으로 팝업을 구성합니다.
        /// 단일 출처면 해당 출처 문구를, 복수 출처면 공용 문구와 합산 보상 목록을 표시합니다.
        /// </summary>
        public void Configure(ClaimPendingRewardsResponse response, Action onClose = null)
        {
            var rewards = ExtractRewards(response);
            ResolveGroupSubtitle(response, out string subtitleKeyOrText, out string subtitleFallback);

            _titleKeyOrText = DefaultTitleKey;
            _titleFallback = DefaultTitleFallback;
            _subtitleKeyOrText = subtitleKeyOrText;
            _subtitleFallback = subtitleFallback;
            _onClose = onClose;

            SetRewards(rewards);
            ApplyImmediateIfActive();
        }

        /// <summary>
        /// 임의의 보상 목록(퀘스트, 이벤트, 운영 지급 등)으로 팝업을 구성합니다.
        /// </summary>
        public void Configure(IReadOnlyList<QuestRewardDto> rewards, string title = null, string subtitle = null, Action onClose = null)
        {
            bool hasCustomTitle = !string.IsNullOrEmpty(title);
            _titleKeyOrText = hasCustomTitle ? title : DefaultTitleKey;
            _titleFallback = hasCustomTitle ? title : DefaultTitleFallback;
            _subtitleKeyOrText = subtitle ?? string.Empty;
            _subtitleFallback = subtitle ?? string.Empty;
            _onClose = onClose;

            SetRewards(rewards);
            ApplyImmediateIfActive();
        }

        public void Close()
        {
            if (!_isOpen || _isClosing) return;

            _isClosing = true;
            _isOpen = false;
            Action callback = _onClose;
            _onClose = null;

            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ClosePopup(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }

            callback?.Invoke();
        }

        /// <summary>
        /// 에디터 미리보기 또는 동적 테스트 시 강제로 표시 내용을 갱신합니다.
        /// </summary>
        public void ForceRefreshVisuals()
        {
            RefreshLocalizedTexts();
            RefreshSlots();
        }

        private void HandleBackdropClicked()
        {
            if (Time.unscaledTime < _interactableAfterTime) return;
            Close();
        }

        private void HandleLanguageChanged()
        {
            RefreshLocalizedTexts();
            RefreshSlots();
        }

        private void ApplyImmediateIfActive()
        {
            if (!isActiveAndEnabled) return;
            RefreshLocalizedTexts();
            RefreshSlots();
        }

        private void SetRewards(IReadOnlyList<QuestRewardDto> rewards)
        {
            _rewards.Clear();
            if (rewards == null) return;

            for (int i = 0; i < rewards.Count; i++)
            {
                var r = rewards[i];
                if (r == null || r.id <= 0 || r.count <= 0) continue;
                _rewards.Add(r);
            }
        }

        private static List<QuestRewardDto> ExtractRewards(ClaimPendingRewardsResponse response)
        {
            var result = new List<QuestRewardDto>();
            if (response == null) return result;

            if (response.grantedRewards != null && response.grantedRewards.Count > 0)
            {
                for (int i = 0; i < response.grantedRewards.Count; i++)
                {
                    var r = response.grantedRewards[i];
                    if (r != null && r.id > 0 && r.count > 0)
                    {
                        result.Add(r);
                    }
                }
                if (result.Count > 0) return result;
            }

            if (response.claimedGroups == null || response.claimedGroups.Count == 0) return result;

            var aggregated = new Dictionary<(string type, int id), QuestRewardDto>();
            var order = new List<(string type, int id)>();

            for (int g = 0; g < response.claimedGroups.Count; g++)
            {
                var group = response.claimedGroups[g];
                if (group == null || group.rewards == null) continue;

                for (int i = 0; i < group.rewards.Count; i++)
                {
                    var r = group.rewards[i];
                    if (r == null || r.id <= 0 || r.count <= 0) continue;

                    string type = r.type != null ? r.type.Trim() : string.Empty;
                    var key = (type, r.id);
                    if (aggregated.TryGetValue(key, out var existing))
                    {
                        existing.count += r.count;
                    }
                    else
                    {
                        var copy = new QuestRewardDto { type = type, id = r.id, count = r.count };
                        aggregated[key] = copy;
                        order.Add(key);
                    }
                }
            }

            for (int i = 0; i < order.Count; i++)
            {
                result.Add(aggregated[order[i]]);
            }

            return result;
        }

        private static void ResolveGroupSubtitle(ClaimPendingRewardsResponse response, out string keyOrText, out string fallback)
        {
            if (response == null || response.claimedGroups == null || response.claimedGroups.Count == 0)
            {
                keyOrText = string.Empty;
                fallback = string.Empty;
                return;
            }

            if (response.claimedGroups.Count == 1)
            {
                var group = response.claimedGroups[0];
                keyOrText = group != null ? group.messageKey : string.Empty;
                string sourceType = group != null && group.sourceType != null ? group.sourceType.Trim() : string.Empty;
                fallback = sourceType == "STORY_FIRST_CLEAR"
                    ? StoryFirstClearFallback
                    : DefaultSingleDescFallback;
                return;
            }

            keyOrText = MultiGroupDescKey;
            fallback = MultiGroupDescFallback;
        }

        private void RefreshLocalizedTexts()
        {
            if (titleText != null)
            {
                LocalizedText.ApplyFont(titleText);
                string titleKey = string.IsNullOrEmpty(_titleKeyOrText) ? DefaultTitleKey : _titleKeyOrText;
                string titleFallback = string.IsNullOrEmpty(_titleFallback) ? DefaultTitleFallback : _titleFallback;
                titleText.text = ResolveLocalized(titleKey, titleFallback);
            }

            if (subtitleText != null)
            {
                LocalizedText.ApplyFont(subtitleText);
                string resolvedSubtitle = string.IsNullOrEmpty(_subtitleKeyOrText)
                    ? _subtitleFallback
                    : ResolveLocalized(_subtitleKeyOrText, _subtitleFallback);
                bool hasSubtitle = !string.IsNullOrWhiteSpace(resolvedSubtitle);
                subtitleText.gameObject.SetActive(hasSubtitle);
                subtitleText.text = hasSubtitle ? resolvedSubtitle : string.Empty;
            }

            if (tapToContinueText != null)
            {
                LocalizedText.ApplyFont(tapToContinueText);
                tapToContinueText.text = ResolveLocalized(TapToContinueKey, TapToContinueFallback);
            }
        }

        private void RefreshSlots()
        {
            if (rewardContent == null) return;

            CacheExistingSlotsIfNeeded();

            int validCount = _rewards.Count;
            for (int i = 0; i < validCount; i++)
            {
                ItemSlotWrapper slot = GetOrCreateSlot(i);
                if (slot == null) continue;

                slot.gameObject.SetActive(true);
                ConfigureSlotSize(slot);
                BindRewardSlot(slot, _rewards[i]);
            }

            for (int i = validCount; i < _slotPool.Count; i++)
            {
                if (_slotPool[i] != null)
                {
                    _slotPool[i].gameObject.SetActive(false);
                }
            }

            float spacing = rewardLayoutGroup != null ? rewardLayoutGroup.spacing : 24f;
            float paddingX = rewardLayoutGroup != null ? rewardLayoutGroup.padding.left + rewardLayoutGroup.padding.right : 0f;
            float totalWidth = validCount > 0
                ? paddingX + validCount * slotSize.x + (validCount - 1) * spacing
                : 0f;
            float viewportWidth = rewardScrollRect != null && rewardScrollRect.viewport != null
                ? rewardScrollRect.viewport.rect.width
                : 0f;
            if (viewportWidth <= 1f && rewardScrollRect != null && rewardScrollRect.viewport != null)
            {
                Canvas.ForceUpdateCanvases();
                viewportWidth = rewardScrollRect.viewport.rect.width;
            }

            bool useScroll = viewportWidth > 1f
                ? totalWidth > viewportWidth
                : validCount > scrollThreshold;

            if (rewardViewportGraphic != null)
            {
                rewardViewportGraphic.raycastTarget = useScroll;
            }

            if (rewardScrollRect != null)
            {
                rewardScrollRect.enabled = useScroll;
            }

            if (rewardLayoutGroup != null)
            {
                rewardLayoutGroup.childAlignment = useScroll ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            }

            if (useScroll)
            {
                rewardContent.anchorMin = new Vector2(0f, 0.5f);
                rewardContent.anchorMax = new Vector2(0f, 0.5f);
                rewardContent.pivot = new Vector2(0f, 0.5f);
                rewardContent.anchoredPosition = Vector2.zero;
                rewardContent.sizeDelta = new Vector2(0f, slotSize.y);

                if (rewardContentSizeFitter != null)
                {
                    rewardContentSizeFitter.enabled = true;
                    rewardContentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                    rewardContentSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                }

                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(rewardContent);
                if (rewardScrollRect != null)
                {
                    rewardScrollRect.horizontalNormalizedPosition = 0f;
                }
            }
            else
            {
                if (rewardContentSizeFitter != null)
                {
                    rewardContentSizeFitter.enabled = false;
                }

                rewardContent.anchorMin = Vector2.zero;
                rewardContent.anchorMax = Vector2.one;
                rewardContent.pivot = new Vector2(0.5f, 0.5f);
                rewardContent.offsetMin = Vector2.zero;
                rewardContent.offsetMax = Vector2.zero;
                LayoutRebuilder.ForceRebuildLayoutImmediate(rewardContent);
            }
        }

        private void CacheExistingSlotsIfNeeded()
        {
            _slotPool.RemoveAll(s => s == null);
            if (_slotPool.Count > 0 || rewardContent == null) return;

            for (int i = 0; i < rewardContent.childCount; i++)
            {
                var slot = rewardContent.GetChild(i).GetComponent<ItemSlotWrapper>();
                if (slot != null)
                {
                    ConfigureSlotSize(slot);
                    _slotPool.Add(slot);
                }
            }
        }

        private ItemSlotWrapper GetOrCreateSlot(int index)
        {
            if (index < _slotPool.Count && _slotPool[index] != null)
            {
                return _slotPool[index];
            }

            if (slotPrefab == null)
            {
                slotPrefab = Resources.Load<ItemSlotWrapper>("UIPrefabs/Node/ItemSlotWrapper_Reward");
                if (slotPrefab == null)
                {
                    slotPrefab = Resources.Load<ItemSlotWrapper>("UIPrefabs/Node/ItemSlotWrapper");
                }
                if (slotPrefab == null) return null;
            }

            ItemSlotWrapper inst = Instantiate(slotPrefab, rewardContent, false);
            inst.name = $"RewardItemSlot ({index})";
            ConfigureSlotSize(inst);
            _slotPool.Add(inst);
            return inst;
        }

        private void ConfigureSlotSize(ItemSlotWrapper slot)
        {
            if (slot == null) return;

            if (slot.transform is RectTransform rt)
            {
                rt.localScale = Vector3.one;
                rt.sizeDelta = slotSize;
            }

            var le = slot.GetComponent<LayoutElement>();
            if (le == null)
            {
                le = slot.gameObject.AddComponent<LayoutElement>();
            }
            le.preferredWidth = slotSize.x;
            le.preferredHeight = slotSize.y;
            le.minWidth = slotSize.x;
            le.minHeight = slotSize.y;
        }

        private static void BindRewardSlot(ItemSlotWrapper slot, QuestRewardDto reward)
        {
            if (slot == null || reward == null) return;

            Sprite icon = null;
            string displayName = string.Empty;
            int itemInfoId = 0;

            string type = reward.type != null ? reward.type.Trim() : string.Empty;
            var dataManager = DataManager.Instance;
            var spriteManager = SpriteManager.Instance;

            if (type == "USER_ITEM")
            {
                var currency = dataManager != null ? dataManager.GetData<UserCurrencyData>("UserCurrency", reward.id) : null;
                if (currency != null)
                {
                    if (spriteManager != null && !string.IsNullOrEmpty(currency.ui_resources))
                    {
                        icon = spriteManager.LoadSprite(currency.ui_resources);
                    }
                    displayName = ResolveLocalized(currency.name, currency.name ?? string.Empty);
                }
            }
            else if (type == "ITEM")
            {
                var item = dataManager != null ? dataManager.GetData<ItemData>("Item", reward.id) : null;
                if (item != null)
                {
                    if (spriteManager != null && !string.IsNullOrEmpty(item.uiResource))
                    {
                        icon = spriteManager.LoadSprite(item.uiResource);
                    }
                    displayName = ResolveLocalized(item.name, item.name ?? string.Empty);
                    itemInfoId = item.id;
                }
            }

            slot.SetRewardData(icon, displayName, reward.count, itemInfoId);
        }

        private static string ResolveLocalized(string keyOrText, string fallback)
        {
            if (string.IsNullOrEmpty(keyOrText))
            {
                return fallback ?? string.Empty;
            }

            if (LocalizationManager.HasKey(keyOrText))
            {
                return LocalizationManager.Get(keyOrText);
            }

            return !string.IsNullOrEmpty(fallback) ? fallback : keyOrText;
        }

        private void PlayOpenAnimation()
        {
            if (!Application.isPlaying) return;

            if (_openAnimCoroutine != null)
            {
                StopCoroutine(_openAnimCoroutine);
            }
            _openAnimCoroutine = StartCoroutine(OpenAnimationRoutine());
        }

        private IEnumerator OpenAnimationRoutine()
        {
            const float duration = 0.20f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                if (bannerRect != null)
                {
                    bannerRect.localScale = new Vector3(1f, Mathf.Lerp(0.92f, 1f, ease), 1f);
                }

                if (emblemRect != null)
                {
                    float s = Mathf.Lerp(0.85f, 1f, ease);
                    emblemRect.localScale = new Vector3(s, s, 1f);
                }

                yield return null;
            }

            if (bannerRect != null) bannerRect.localScale = Vector3.one;
            if (emblemRect != null) emblemRect.localScale = Vector3.one;
            _openAnimCoroutine = null;
        }
    }
}
