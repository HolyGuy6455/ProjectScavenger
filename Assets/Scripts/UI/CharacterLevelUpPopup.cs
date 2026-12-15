using System.Collections.Generic;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class CharacterLevelUpPopup : MonoBehaviour, IOutGameBackHandler
    {
        private const string TitleKey = "UI_CHAR_LEVELUP_POPUP_TITLE";
        private const string TitleFallback = "캐릭터 레벨업";
        private const string ReqLabelKey = "UI_CHAR_LEVELUP_POPUP_REQ_LABEL";
        private const string ReqLabelFallback = "필요한 지도서";
        private const string HpLabelKey = "UI_STAT_HP";
        private const string HpLabelFallback = "체력";
        private const string AtkLabelKey = "UI_STAT_ATK";
        private const string AtkLabelFallback = "공격력";
        private const string LevelUpBtnKey = "UI_TRAIN_BTN_LEVELUP";
        private const string LevelUpBtnFallback = "레벨업";
        private const string MaxBtnKey = "UI_COMMON_MAX";
        private const string MaxBtnFallback = "MAX";
        private const float ZeroCostSlotAlpha = 0.38f;

        [Header("Close Controls")]
        [SerializeField] private Button backdropCloseButton;
        [SerializeField] private Button closeButton;

        [Header("Header")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI charNameText;

        [Header("Manual Slots (Fixed 4)")]
        [SerializeField] private TextMeshProUGUI reqLabelText;
        [SerializeField] private Transform itemsRow;
        [SerializeField] private GameObject itemSlotPrefab;

        [Header("Preview")]
        [SerializeField] private TextMeshProUGUI levelTransitionText;
        [SerializeField] private TextMeshProUGUI hpChangeText;
        [SerializeField] private TextMeshProUGUI atkChangeText;

        [Header("Level Selector")]
        [SerializeField] private Slider levelSlider;
        [SerializeField] private TextMeshProUGUI minLevelText;
        [SerializeField] private TextMeshProUGUI maxLevelText;
        [SerializeField] private Button decrementButton;
        [SerializeField] private Button incrementButton;
        [SerializeField] private Button maxButton;
        [SerializeField] private TextMeshProUGUI maxButtonText;

        [Header("Confirm")]
        [SerializeField] private Button confirmButton;
        [SerializeField] private TextMeshProUGUI confirmButtonText;

        private readonly List<(int itemId, ItemSlotWrapper slot, CanvasGroup canvasGroup)> _manualSlots =
            new List<(int, ItemSlotWrapper, CanvasGroup)>();

        private int _charId;
        private int _minTargetLevel;
        private int _maxTargetLevel;
        private int _targetLevel;
        private int _viewVersion;
        private bool _isRequestInFlight;
        private bool _isPreviewMode;

        private void Awake()
        {
            if (backdropCloseButton != null)
            {
                backdropCloseButton.onClick.AddListener(ClosePopup);
            }
            if (closeButton != null)
            {
                closeButton.onClick.AddListener(ClosePopup);
            }
            if (levelSlider != null)
            {
                levelSlider.onValueChanged.AddListener(OnSliderValueChanged);
            }
            if (decrementButton != null)
            {
                decrementButton.onClick.AddListener(OnDecrementClicked);
            }
            if (incrementButton != null)
            {
                incrementButton.onClick.AddListener(OnIncrementClicked);
            }
            if (maxButton != null)
            {
                maxButton.onClick.AddListener(OnMaxClicked);
            }
            if (confirmButton != null)
            {
                confirmButton.onClick.AddListener(OnConfirmClicked);
            }
        }

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged += HandleExternalStateChanged;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated += HandleExternalStateChanged;
                UserDataManager.Instance.OnCharacterDataUpdated += HandleExternalStateChanged;
            }

            if (!_isPreviewMode && _charId > 0)
            {
                RefreshLocalizedTexts();
                RefreshPreview();
            }
        }

        private void OnDisable()
        {
            _viewVersion++;
            _isRequestInFlight = false;
            LocalizationManager.OnLanguageChanged -= HandleExternalStateChanged;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated -= HandleExternalStateChanged;
                UserDataManager.Instance.OnCharacterDataUpdated -= HandleExternalStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (backdropCloseButton != null) backdropCloseButton.onClick.RemoveListener(ClosePopup);
            if (closeButton != null) closeButton.onClick.RemoveListener(ClosePopup);
            if (levelSlider != null) levelSlider.onValueChanged.RemoveListener(OnSliderValueChanged);
            if (decrementButton != null) decrementButton.onClick.RemoveListener(OnDecrementClicked);
            if (incrementButton != null) incrementButton.onClick.RemoveListener(OnIncrementClicked);
            if (maxButton != null) maxButton.onClick.RemoveListener(OnMaxClicked);
            if (confirmButton != null) confirmButton.onClick.RemoveListener(OnConfirmClicked);
        }

        public void Open(int charId)
        {
            _viewVersion++;
            _isPreviewMode = false;
            _isRequestInFlight = false;
            _charId = charId;

            var userChar = UserDataManager.Instance != null ? UserDataManager.Instance.GetCharacter(charId) : null;
            var charData = DataManager.Instance != null ? DataManager.Instance.GetData<CharData>("Char", charId) : null;
            int maxLevel = DataManager.Instance != null ? DataManager.Instance.GetCharMaxLevel(charId) : 40;

            if (userChar == null || charData == null || userChar.level >= maxLevel)
            {
                ClosePopup();
                return;
            }

            _minTargetLevel = Mathf.Min(maxLevel, userChar.level + 1);
            _maxTargetLevel = maxLevel;
            _targetLevel = _minTargetLevel;

            if (levelSlider != null)
            {
                levelSlider.wholeNumbers = true;
                levelSlider.minValue = _minTargetLevel;
                levelSlider.maxValue = _maxTargetLevel;
                levelSlider.interactable = _maxTargetLevel > _minTargetLevel;
                levelSlider.SetValueWithoutNotify(_targetLevel);
            }

            EnsureManualSlots();
            RefreshLocalizedTexts();
            RefreshPreview();

            gameObject.SetActive(true);
        }

        public void ApplyPreview(string charName, int currentLevel, int targetLevel, int maxLevel,
            int curHp, int nextHp, int curAtk, int nextAtk,
            int[] itemIds, int[] requiredAmounts, int[] ownedAmounts, Sprite[] icons, string[] itemNames)
        {
            _isPreviewMode = true;
            _minTargetLevel = Mathf.Min(maxLevel, currentLevel + 1);
            _maxTargetLevel = maxLevel;
            _targetLevel = Mathf.Clamp(targetLevel, _minTargetLevel, _maxTargetLevel);

            if (titleText != null) titleText.text = TitleFallback;
            if (reqLabelText != null) reqLabelText.text = ReqLabelFallback;
            if (charNameText != null) charNameText.text = charName ?? string.Empty;
            if (confirmButtonText != null) confirmButtonText.text = LevelUpBtnFallback;
            if (maxButtonText != null) maxButtonText.text = MaxBtnFallback;

            if (levelTransitionText != null)
                levelTransitionText.text = $"Lv.{currentLevel}  →  <color=#C84B31>Lv.{_targetLevel}</color>";

            if (hpChangeText != null)
                hpChangeText.text = FormatStatDelta(HpLabelFallback, curHp, nextHp);
            if (atkChangeText != null)
                atkChangeText.text = FormatStatDelta(AtkLabelFallback, curAtk, nextAtk);

            if (minLevelText != null) minLevelText.text = _minTargetLevel.ToString();
            if (maxLevelText != null) maxLevelText.text = _maxTargetLevel.ToString();

            if (levelSlider != null)
            {
                levelSlider.wholeNumbers = true;
                levelSlider.minValue = _minTargetLevel;
                levelSlider.maxValue = _maxTargetLevel;
                levelSlider.interactable = _maxTargetLevel > _minTargetLevel;
                levelSlider.SetValueWithoutNotify(_targetLevel);
            }

            if (decrementButton != null) decrementButton.interactable = _targetLevel > _minTargetLevel;
            if (incrementButton != null) incrementButton.interactable = _targetLevel < _maxTargetLevel;
            if (maxButton != null) maxButton.interactable = true;

            if (itemsRow != null && itemSlotPrefab != null && itemIds != null)
            {
                for (int i = itemsRow.childCount - 1; i >= 0; i--)
                {
                    DestroyImmediate(itemsRow.GetChild(i).gameObject);
                }
                _manualSlots.Clear();

                bool canAfford = true;
                for (int i = 0; i < itemIds.Length; i++)
                {
                    var slotGo = Instantiate(itemSlotPrefab, itemsRow);
                    var wrapper = slotGo.GetComponent<ItemSlotWrapper>();
                    var cg = slotGo.GetComponent<CanvasGroup>();
                    if (cg == null) cg = slotGo.AddComponent<CanvasGroup>();

                    int req = requiredAmounts != null && i < requiredAmounts.Length ? requiredAmounts[i] : 0;
                    int owned = ownedAmounts != null && i < ownedAmounts.Length ? ownedAmounts[i] : 0;
                    Sprite icon = icons != null && i < icons.Length ? icons[i] : null;
                    string itemName = itemNames != null && i < itemNames.Length ? itemNames[i] : $"Item {itemIds[i]}";

                    if (req > 0 && owned < req) canAfford = false;
                    if (wrapper != null) wrapper.SetData(icon, itemName, req, owned, itemIds[i]);
                    cg.alpha = req > 0 ? 1f : ZeroCostSlotAlpha;
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }

                if (confirmButton != null) confirmButton.interactable = canAfford;
            }
        }

        public void HandleBack()
        {
            if (_isRequestInFlight) return;
            ClosePopup();
        }

        private void ClosePopup()
        {
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.ClosePopup(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private void HandleExternalStateChanged()
        {
            if (_isPreviewMode || _charId <= 0) return;
            RefreshLocalizedTexts();
            RefreshPreview();
        }

        private void EnsureManualSlots()
        {
            if (itemsRow == null || itemSlotPrefab == null) return;

            int[] itemIds = CharacterLevelUpCostCalculator.GetOrderedExpBookItemIds();
            if (_manualSlots.Count == itemIds.Length)
            {
                bool matches = true;
                for (int i = 0; i < itemIds.Length; i++)
                {
                    if (_manualSlots[i].itemId != itemIds[i] || _manualSlots[i].slot == null)
                    {
                        matches = false;
                        break;
                    }
                }
                if (matches) return;
            }

            foreach (Transform child in itemsRow)
            {
                Destroy(child.gameObject);
            }
            _manualSlots.Clear();

            for (int i = 0; i < itemIds.Length; i++)
            {
                var slotGo = Instantiate(itemSlotPrefab, itemsRow);
                var wrapper = slotGo.GetComponent<ItemSlotWrapper>();
                var cg = slotGo.GetComponent<CanvasGroup>();
                if (cg == null) cg = slotGo.AddComponent<CanvasGroup>();
                _manualSlots.Add((itemIds[i], wrapper, cg));
            }
        }

        private void RefreshLocalizedTexts()
        {
            if (titleText != null)
            {
                LocalizedText.ApplyFont(titleText);
                titleText.text = ResolveLocalized(TitleKey, TitleFallback);
            }
            if (reqLabelText != null)
            {
                LocalizedText.ApplyFont(reqLabelText);
                reqLabelText.text = ResolveLocalized(ReqLabelKey, ReqLabelFallback);
            }
            if (confirmButtonText != null)
            {
                LocalizedText.ApplyFont(confirmButtonText);
                confirmButtonText.text = ResolveLocalized(LevelUpBtnKey, LevelUpBtnFallback);
            }
            if (maxButtonText != null)
            {
                LocalizedText.ApplyFont(maxButtonText);
                maxButtonText.text = ResolveLocalized(MaxBtnKey, MaxBtnFallback);
            }

            var charData = DataManager.Instance != null ? DataManager.Instance.GetData<CharData>("Char", _charId) : null;
            if (charNameText != null && charData != null)
            {
                LocalizedText.ApplyFont(charNameText);
                charNameText.text = charData.GetLocalizedName();
            }
        }

        private void RefreshPreview()
        {
            var userChar = UserDataManager.Instance != null ? UserDataManager.Instance.GetCharacter(_charId) : null;
            if (userChar == null || DataManager.Instance == null) return;

            int maxLevel = DataManager.Instance.GetCharMaxLevel(_charId);
            if (userChar.level >= maxLevel)
            {
                ClosePopup();
                return;
            }

            _minTargetLevel = Mathf.Min(maxLevel, userChar.level + 1);
            _maxTargetLevel = maxLevel;
            _targetLevel = Mathf.Clamp(_targetLevel, _minTargetLevel, _maxTargetLevel);

            if (levelSlider != null)
            {
                levelSlider.minValue = _minTargetLevel;
                levelSlider.maxValue = _maxTargetLevel;
                levelSlider.interactable = _maxTargetLevel > _minTargetLevel;
                levelSlider.SetValueWithoutNotify(_targetLevel);
            }

            if (minLevelText != null) minLevelText.text = _minTargetLevel.ToString();
            if (maxLevelText != null) maxLevelText.text = _maxTargetLevel.ToString();

            if (levelTransitionText != null)
            {
                LocalizedText.ApplyFont(levelTransitionText);
                levelTransitionText.text = $"Lv.{userChar.level}  →  <color=#C84B31>Lv.{_targetLevel}</color>";
            }

            var curStat = DataManager.Instance.GetCharLvlData(_charId, userChar.level);
            var nextStat = DataManager.Instance.GetCharLvlData(_charId, _targetLevel);

            if (hpChangeText != null)
            {
                LocalizedText.ApplyFont(hpChangeText);
                string hpLabel = ResolveLocalized(HpLabelKey, HpLabelFallback);
                hpChangeText.text = curStat != null && nextStat != null
                    ? FormatStatDelta(hpLabel, curStat.hp, nextStat.hp)
                    : $"{hpLabel} -";
            }

            if (atkChangeText != null)
            {
                LocalizedText.ApplyFont(atkChangeText);
                string atkLabel = ResolveLocalized(AtkLabelKey, AtkLabelFallback);
                atkChangeText.text = curStat != null && nextStat != null
                    ? FormatStatDelta(atkLabel, curStat.atk, nextStat.atk)
                    : $"{atkLabel} -";
            }

            var costs = CharacterLevelUpCostCalculator.CalculateCosts(userChar.level, userChar.exp, _targetLevel);
            EnsureManualSlots();

            for (int i = 0; i < _manualSlots.Count; i++)
            {
                var (itemId, slot, cg) = _manualSlots[i];
                if (slot == null) continue;

                int req = costs.TryGetValue(itemId, out int amount) ? amount : 0;
                int owned = UserDataManager.Instance != null ? UserDataManager.Instance.GetGameItemAmount(itemId) : 0;

                var itemData = DataManager.Instance.GetData<ItemData>("Item", itemId);
                string itemName = itemData != null ? itemData.GetLocalizedName() : $"Item {itemId}";
                Sprite icon = itemData != null && !string.IsNullOrEmpty(itemData.uiResource) && SpriteManager.Instance != null
                    ? SpriteManager.Instance.LoadSprite(itemData.uiResource)
                    : null;

                slot.SetData(icon, itemName, req, owned, itemId);
                if (cg != null)
                {
                    cg.alpha = req > 0 ? 1f : ZeroCostSlotAlpha;
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
            }

            if (decrementButton != null) decrementButton.interactable = _targetLevel > _minTargetLevel;
            if (incrementButton != null) incrementButton.interactable = _targetLevel < _maxTargetLevel;

            int affordableMax = CharacterLevelUpCostCalculator.CalculateMaxAffordableLevel(userChar.level, userChar.exp, _maxTargetLevel);
            if (maxButton != null)
            {
                maxButton.interactable = affordableMax > userChar.level && _targetLevel != affordableMax;
            }

            if (confirmButton != null)
            {
                confirmButton.interactable = !_isRequestInFlight && CharacterLevelUpCostCalculator.CanAfford(costs);
            }
        }

        private static string FormatStatDelta(string label, int curVal, int nextVal)
        {
            int delta = nextVal - curVal;
            return delta > 0
                ? $"{label}  {curVal:N0} → {nextVal:N0} <color=#2E7D32>(+{delta:N0})</color>"
                : $"{label}  {curVal:N0} → {nextVal:N0}";
        }

        private static string ResolveLocalized(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }

        private void OnSliderValueChanged(float value)
        {
            int nextTarget = Mathf.Clamp(Mathf.RoundToInt(value), _minTargetLevel, _maxTargetLevel);
            if (nextTarget == _targetLevel) return;
            _targetLevel = nextTarget;
            RefreshPreview();
        }

        private void OnDecrementClicked()
        {
            if (_targetLevel <= _minTargetLevel) return;
            _targetLevel--;
            RefreshPreview();
        }

        private void OnIncrementClicked()
        {
            if (_targetLevel >= _maxTargetLevel) return;
            _targetLevel++;
            RefreshPreview();
        }

        private void OnMaxClicked()
        {
            var userChar = UserDataManager.Instance != null ? UserDataManager.Instance.GetCharacter(_charId) : null;
            if (userChar == null) return;

            int affordableMax = CharacterLevelUpCostCalculator.CalculateMaxAffordableLevel(userChar.level, userChar.exp, _maxTargetLevel);
            if (affordableMax <= userChar.level || affordableMax == _targetLevel) return;

            _targetLevel = affordableMax;
            RefreshPreview();
        }

        private void OnConfirmClicked()
        {
            if (_isRequestInFlight || _isPreviewMode) return;

            var auth = NetworkAuthManager.Instance;
            var userData = UserDataManager.Instance;
            if (auth == null || userData == null) return;

            var userChar = userData.GetCharacter(_charId);
            if (userChar == null || _targetLevel <= userChar.level) return;

            var costs = CharacterLevelUpCostCalculator.CalculateCosts(userChar.level, userChar.exp, _targetLevel);
            if (!CharacterLevelUpCostCalculator.CanAfford(costs)) return;

            int charId = _charId;
            int targetLevel = _targetLevel;
            int previousLevel = userChar.level;
            int version = _viewVersion;
            string token = auth.AuthToken;

            _isRequestInFlight = true;
            if (confirmButton != null) confirmButton.interactable = false;

            var request = NetworkRequestManager.CreateJsonRequest(
                auth.ServerUrl + "/api/game/levelup-character",
                "POST",
                JsonUtility.ToJson(new LevelUpCharacterRequest { charId = charId, targetLevel = targetLevel }),
                token);

            NetworkRequestManager.Instance.Send<LevelUpCharacterResponse>(
                request,
                response =>
                {
                    if (userData == null || auth == null || auth.AuthToken != token) return;

                    var updatedChar = userData.GetCharacter(charId);
                    if (updatedChar != null)
                    {
                        updatedChar.level = response.level;
                        updatedChar.exp = response.exp;
                    }
                    userData.UpdateGameItems(response.updatedGameItems);
                    userData.FetchCharacterList(false, false);

                    if (this == null || !isActiveAndEnabled || version != _viewVersion) return;

                    _isRequestInFlight = false;
                    ClosePopup();

                    if (OutGameUIManager.Instance == null) return;
                    var celebration = OutGameUIManager.Instance.ShowPopup<CharacterLevelUpCelebrationPopup>(
                        OutGamePopupType.CharacterLevelUpCelebration);
                    if (celebration != null && DataManager.Instance != null)
                    {
                        celebration.Open(
                            response.level,
                            DataManager.Instance.GetData<CharData>("Char", charId),
                            null,
                            previousLevel);
                    }
                },
                new NetworkRequestOptions
                {
                    Name = "LevelUpCharacter",
                    DuplicateKey = $"{auth.Username}:LevelUpCharacter:{charId}",
                    DuplicatePolicy = DuplicateRequestPolicy.Reject
                },
                onFailure: _ =>
                {
                    if (this != null && version == _viewVersion)
                    {
                        _isRequestInFlight = false;
                        RefreshPreview();
                    }
                    if (userData != null && auth != null && auth.AuthToken == token)
                    {
                        userData.FetchCharacterList(false, false);
                        userData.FetchItemList(false, false);
                    }
                },
                validateResponse: response => response.level >= targetLevel);
        }
    }
}
