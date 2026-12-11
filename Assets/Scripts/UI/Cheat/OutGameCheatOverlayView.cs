#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Scavenger.Network;
using Scavenger.Network.DTOs;
using Scavenger.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public sealed class OutGameCheatOverlayView : MonoBehaviour
    {
        private static readonly Color BackdropColor = new Color(0.05f, 0.07f, 0.10f, 0.55f);
        private static readonly Color PanelColor = new Color(0.11f, 0.14f, 0.18f, 0.96f);
        private static readonly Color HeaderColor = new Color(0.16f, 0.20f, 0.26f, 1f);
        private static readonly Color SectionColor = new Color(0.18f, 0.24f, 0.31f, 1f);
        private static readonly Color RowColor = new Color(0.15f, 0.18f, 0.23f, 0.96f);
        private static readonly Color InputBgColor = new Color(0.08f, 0.10f, 0.13f, 1f);
        private static readonly Color PrimaryBtnColor = new Color(0.24f, 0.52f, 0.40f, 1f);
        private static readonly Color SecondaryBtnColor = new Color(0.25f, 0.31f, 0.40f, 1f);
        private static readonly Color DangerBtnColor = new Color(0.56f, 0.25f, 0.25f, 1f);
        private static readonly Color TextPrimaryColor = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMutedColor = new Color(0.68f, 0.73f, 0.80f, 1f);
        private static readonly Color SuccessColor = new Color(0.45f, 0.90f, 0.60f, 1f);
        private static readonly Color ErrorColor = new Color(1.00f, 0.48f, 0.48f, 1f);

        private sealed class ItemChoice
        {
            public int id;
            public string label;
        }

        private sealed class CharChoice
        {
            public int charId;
            public string label;
        }

        private TMP_FontAsset _font;
        private GameObject _rootCanvasObj;
        private TMP_Text _headerMetaText;
        private TMP_Text _statusText;

        private readonly List<ItemChoice> _itemChoices = new List<ItemChoice>();
        private int _selectedItemIndex;
        private TMP_Text _itemSelectorText;
        private TMP_InputField _itemAmountInput;
        private TMP_InputField _allItemAmountInput;

        private TMP_InputField _accountLevelInput;

        private readonly List<CharChoice> _charChoices = new List<CharChoice>();
        private readonly List<CharChoice> _allCharChoices = new List<CharChoice>();
        private int _selectedGrantCharIndex;
        private TMP_Text _grantCharSelectorText;

        private int _selectedLevelCharIndex;
        private TMP_Text _levelCharSelectorText;
        private TMP_InputField _charLevelInput;

        private int _selectedSkillCharIndex;
        private TMP_Text _skillCharSelectorText;

        private Image _networkLogToggleBg;
        private TMP_Text _networkLogToggleLabel;
        private Image _soundLogToggleBg;
        private TMP_Text _soundLogToggleLabel;

        private const string DevTestStoryScriptId = "story_dev_test";
        private GameObject _testStoryCanvasObj;
        private GameObject _testStoryPlayerInstance;
        private bool _isLoadingTestStory;

        public bool IsVisible => _rootCanvasObj != null && _rootCanvasObj.activeSelf;

        private void OnEnable()
        {
            BindUserDataEvents(true);
            DevDebugLogOverlay.OnSettingsChanged -= HandleDebugLogSettingsChanged;
            DevDebugLogOverlay.OnSettingsChanged += HandleDebugLogSettingsChanged;
        }

        private void OnDisable()
        {
            BindUserDataEvents(false);
            DevDebugLogOverlay.OnSettingsChanged -= HandleDebugLogSettingsChanged;
        }

        private void OnDestroy()
        {
            BindUserDataEvents(false);
            DevDebugLogOverlay.OnSettingsChanged -= HandleDebugLogSettingsChanged;
            if (_rootCanvasObj != null)
            {
                Destroy(_rootCanvasObj);
                _rootCanvasObj = null;
            }
            if (_testStoryCanvasObj != null)
            {
                Destroy(_testStoryCanvasObj);
                _testStoryCanvasObj = null;
                _testStoryPlayerInstance = null;
            }
        }

        public void Show()
        {
            EnsureBuilt();
            RefreshDynamicData();
            _rootCanvasObj.SetActive(true);
            _rootCanvasObj.transform.SetAsLastSibling();
        }

        public void Hide()
        {
            if (_rootCanvasObj != null)
            {
                _rootCanvasObj.SetActive(false);
            }
        }

        public void Toggle()
        {
            if (IsVisible) Hide();
            else Show();
        }

        private void BindUserDataEvents(bool bind)
        {
            var userData = UserDataManager.Instance;
            if (userData == null) return;

            userData.OnCharacterDataUpdated -= HandleUserDataUpdated;
            userData.OnProfileUpdated -= HandleUserDataUpdated;
            if (bind)
            {
                userData.OnCharacterDataUpdated += HandleUserDataUpdated;
                userData.OnProfileUpdated += HandleUserDataUpdated;
            }
        }

        private void HandleUserDataUpdated()
        {
            if (IsVisible)
            {
                RefreshDynamicData();
            }
        }

        private void EnsureBuilt()
        {
            if (_rootCanvasObj != null) return;

            ResolveFont();

            _rootCanvasObj = new GameObject("OutGameDevCheatCanvas");
            Canvas canvas = _rootCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5000;

            CanvasScaler scaler = _rootCanvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _rootCanvasObj.AddComponent<GraphicRaycaster>();

            GameObject backdropObj = CreateUiObject("Backdrop", _rootCanvasObj.transform);
            StretchFull(backdropObj.GetComponent<RectTransform>());
            Image backdropImage = backdropObj.AddComponent<Image>();
            backdropImage.color = BackdropColor;
            backdropImage.raycastTarget = true;

            GameObject cardObj = CreateUiObject("PanelCard", backdropObj.transform);
            RectTransform cardRect = cardObj.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0f);
            cardRect.anchorMax = new Vector2(1f, 1f);
            cardRect.pivot = new Vector2(1f, 0.5f);
            cardRect.offsetMin = Vector2.zero;
            cardRect.offsetMax = Vector2.zero;
            cardObj.AddComponent<Image>().color = PanelColor;

            VerticalLayoutGroup cardLayout = cardObj.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(16, 16, 12, 12);
            cardLayout.spacing = 8f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;

            BuildHeader(cardObj.transform);
            Transform content = BuildScrollBody(cardObj.transform);
            BuildCheatRows(content);
            BuildStatusBar(cardObj.transform);

            _rootCanvasObj.SetActive(false);
        }

        private void BuildHeader(Transform parent)
        {
            GameObject headerObj = CreateUiObject("Header", parent);
            headerObj.AddComponent<Image>().color = HeaderColor;
            AddLayoutElement(headerObj, preferredHeight: 62f);

            HorizontalLayoutGroup layout = headerObj.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 8, 8);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            GameObject leftCol = CreateUiObject("TitleGroup", headerObj.transform);
            AddLayoutElement(leftCol, flexibleWidth: 1f);
            VerticalLayoutGroup leftLayout = leftCol.AddComponent<VerticalLayoutGroup>();
            leftLayout.spacing = 2f;
            leftLayout.childControlWidth = true;
            leftLayout.childControlHeight = true;
            leftLayout.childForceExpandWidth = true;
            leftLayout.childForceExpandHeight = false;

            CreateText("Title", leftCol.transform, "DEV CHEAT MENU", 21f, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, 26f);
            _headerMetaText = CreateText("Meta", leftCol.transform, string.Empty, 14f, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.MidlineLeft, 18f);
            _headerMetaText.overflowMode = TextOverflowModes.Ellipsis;

            CreateButton("CloseBtn", headerObj.transform, "닫기 (F4)", SecondaryBtnColor, 116f, 38f, Hide, 15f);
        }

        private Transform BuildScrollBody(Transform parent)
        {
            GameObject scrollObj = CreateUiObject("ScrollView", parent);
            AddLayoutElement(scrollObj, flexibleHeight: 1f, minHeight: 160f);
            scrollObj.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.15f);

            ScrollRect scrollRect = scrollObj.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;

            GameObject viewportObj = CreateUiObject("Viewport", scrollObj.transform);
            StretchFull(viewportObj.GetComponent<RectTransform>());
            viewportObj.AddComponent<RectMask2D>();

            GameObject contentObj = CreateUiObject("Content", viewportObj.transform);
            RectTransform contentRect = contentObj.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;

            VerticalLayoutGroup contentLayout = contentObj.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(10, 10, 10, 10);
            contentLayout.spacing = 8f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = contentObj.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewportObj.GetComponent<RectTransform>();
            scrollRect.content = contentRect;
            return contentObj.transform;
        }

        private void BuildCheatRows(Transform content)
        {
            BuildSectionHeader(content, "화면 / 데이터");
            Transform refreshRow = BuildRow(content, "데이터 & UI 리프레시", "서버 재조회 + 화면/레드닷 리프레시");
            CreateButton("RefreshBtn", refreshRow, "리프레시", PrimaryBtnColor, 116f, 40f, OnClickRefreshDataAndUI, 16f);

            Transform redDotResetRow = BuildRow(content, "레드닷 확인 기록 초기화", "서버에 저장된 내 레드닷 확인 기록 초기화");
            CreateButton("RedDotResetBtn", redDotResetRow, "초기화", DangerBtnColor, 116f, 40f, OnClickResetRedDotSeenStates, 16f);

            BuildSectionHeader(content, "재화 (UserCurrency)");
            Transform paidGemRow = BuildRow(content, "유료재화 지급", "PaidGem (ID: 1) 100개 지급");
            CreateButton("GrantPaidGemBtn", paidGemRow, "+100", PrimaryBtnColor, 116f, 40f, OnClickGrantPaidGem, 16f);

            Transform cashRow = BuildRow(content, "캐쉬 지급", "Cash (ID: 3) 10,000개 지급");
            CreateButton("GrantCashBtn", cashRow, "+10,000", PrimaryBtnColor, 116f, 40f, OnClickGrantCash, 16f);

            BuildSectionHeader(content, "아이템 (GameItem)");
            Transform specificItemRow = BuildRow(content, "특정 아이템 지급", "선택한 GameItem을 지정 수량만큼 지급");
            _itemSelectorText = CreateStepper(specificItemRow, 230f, () => StepItem(-1), () => StepItem(1));
            _itemAmountInput = CreateIntegerInput(specificItemRow, "10", 76f);
            CreateButton("GrantItemBtn", specificItemRow, "지급", PrimaryBtnColor, 92f, 40f, OnClickGrantSelectedItem, 16f);

            Transform allItemsRow = BuildRow(content, "모든 아이템 일괄 지급", "마스터 테이블의 모든 GameItem 일괄 지급");
            _allItemAmountInput = CreateIntegerInput(allItemsRow, "10", 88f);
            CreateButton("GrantAllBtn", allItemsRow, "일괄 지급", PrimaryBtnColor, 116f, 40f, OnClickGrantAllItems, 16f);

            BuildSectionHeader(content, "계정 & 캐릭터");
            Transform accountLvlRow = BuildRow(content, "계정 레벨 변경", "목표 계정 레벨로 즉시 변경 (Exp=0)");
            _accountLevelInput = CreateIntegerInput(accountLvlRow, "10", 88f);
            CreateButton("SetAccLvlBtn", accountLvlRow, "변경", PrimaryBtnColor, 108f, 40f, OnClickSetAccountLevel, 16f);

            Transform grantCharRow = BuildRow(content, "캐릭터 지급", "선택한 캐릭터 지급 (연동 프로필 아이콘 포함)");
            _grantCharSelectorText = CreateStepper(grantCharRow, 224f, () => StepGrantChar(-1), () => StepGrantChar(1));
            CreateButton("GrantCharBtn", grantCharRow, "지급", PrimaryBtnColor, 108f, 40f, OnClickGrantCharacter, 16f);

            Transform charLvlRow = BuildRow(content, "캐릭터 레벨 변경", "보유 캐릭터의 목표 레벨 즉시 변경");
            _levelCharSelectorText = CreateStepper(charLvlRow, 224f, () => StepLevelChar(-1), () => StepLevelChar(1));
            _charLevelInput = CreateIntegerInput(charLvlRow, "10", 76f);
            CreateButton("SetCharLvlBtn", charLvlRow, "변경", PrimaryBtnColor, 92f, 40f, OnClickSetCharacterLevel, 16f);

            Transform charSkillRow = BuildRow(content, "캐릭터 스킬 초기화", "초기 지급 스킬만 남기고 모두 잊기");
            _skillCharSelectorText = CreateStepper(charSkillRow, 224f, () => StepSkillChar(-1), () => StepSkillChar(1));
            CreateButton("ResetSkillBtn", charSkillRow, "초기화", DangerBtnColor, 108f, 40f, OnClickResetCharacterSkills, 16f);

            BuildSectionHeader(content, "스토리");
            Transform storyReadRow = BuildRow(content, "스토리 전부 읽음 처리", "모든 스토리를 해금/열람/보상완료 상태로 변경");
            CreateButton("StoryReadAllBtn", storyReadRow, "전체 읽음", PrimaryBtnColor, 116f, 40f, OnClickMarkAllStoriesRead, 16f);

            Transform storyResetRow = BuildRow(content, "스토리 전부 안 읽음 처리", "내 스토리 진행도 및 미수령 스토리 보상 초기화");
            CreateButton("StoryResetAllBtn", storyResetRow, "전체 초기화", DangerBtnColor, 116f, 40f, OnClickResetAllStoriesUnread, 16f);

            Transform storyTestRow = BuildRow(content, "테스트 스토리 재생", "숨겨진 테스트 스토리(story_dev_test) 즉시 재생 (서버 기록 없음)");
            CreateButton("StoryPlayDevTestBtn", storyTestRow, "재생", SecondaryBtnColor, 116f, 40f, OnClickPlayDevTestStory, 16f);

            BuildSectionHeader(content, "로컬 디버그");
            BuildToggleRow(
                content,
                "네트워크 통신 로그 표시",
                "NetworkRequestManager 요청/응답 띠를 좌상단에 표시 (설정 유지)",
                "NetworkLogToggleBtn",
                OnClickToggleNetworkLog,
                out _networkLogToggleBg,
                out _networkLogToggleLabel);
            BuildToggleRow(
                content,
                "사운드 로그 표시",
                "SoundManager 사운드 재생/실패 띠를 좌상단에 표시 (설정 유지)",
                "SoundLogToggleBtn",
                OnClickToggleSoundLog,
                out _soundLogToggleBg,
                out _soundLogToggleLabel);
        }

        private void BuildStatusBar(Transform parent)
        {
            GameObject statusObj = CreateUiObject("StatusBar", parent);
            statusObj.AddComponent<Image>().color = HeaderColor;
            AddLayoutElement(statusObj, preferredHeight: 36f);

            HorizontalLayoutGroup layout = statusObj.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 4, 4);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _statusText = CreateText("StatusText", statusObj.transform, "준비 완료", 15f, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.MidlineLeft, 28f);
            _statusText.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void BuildSectionHeader(Transform parent, string title)
        {
            GameObject obj = CreateUiObject($"Section_{title}", parent);
            obj.AddComponent<Image>().color = SectionColor;
            AddLayoutElement(obj, preferredHeight: 32f);

            HorizontalLayoutGroup layout = obj.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 3, 3);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreateText("Label", obj.transform, title, 16f, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, 26f);
        }

        private Transform BuildRow(Transform parent, string title, string subtitle)
        {
            GameObject rowObj = CreateUiObject($"Row_{title}", parent);
            rowObj.AddComponent<Image>().color = RowColor;
            AddLayoutElement(rowObj, preferredHeight: 62f);

            HorizontalLayoutGroup layout = rowObj.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            GameObject textCol = CreateUiObject("Labels", rowObj.transform);
            AddLayoutElement(textCol, flexibleWidth: 1f);
            VerticalLayoutGroup textLayout = textCol.AddComponent<VerticalLayoutGroup>();
            textLayout.spacing = 2f;
            textLayout.childControlWidth = true;
            textLayout.childControlHeight = true;
            textLayout.childForceExpandWidth = true;
            textLayout.childForceExpandHeight = false;

            TMP_Text titleText = CreateText("Title", textCol.transform, title, 17f, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, 24f);
            titleText.overflowMode = TextOverflowModes.Ellipsis;
            TMP_Text subText = CreateText("Subtitle", textCol.transform, subtitle, 13f, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.MidlineLeft, 18f);
            subText.overflowMode = TextOverflowModes.Ellipsis;

            return rowObj.transform;
        }

        private void BuildToggleRow(
            Transform parent,
            string title,
            string subtitle,
            string buttonName,
            Action onClick,
            out Image bgImage,
            out TMP_Text labelText)
        {
            Transform row = BuildRow(parent, title, subtitle);
            CreateButton(buttonName, row, "OFF", SecondaryBtnColor, 100f, 38f, onClick, 15f, out bgImage, out labelText);
        }

        private TMP_Text CreateStepper(Transform parent, float totalWidth, Action onPrev, Action onNext)
        {
            GameObject box = CreateUiObject("Stepper", parent);
            AddLayoutElement(box, preferredWidth: totalWidth, preferredHeight: 40f);

            HorizontalLayoutGroup layout = box.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            CreateButton("PrevBtn", box.transform, "<", SecondaryBtnColor, 36f, 40f, onPrev, 16f);

            GameObject labelBg = CreateUiObject("ValueBox", box.transform);
            AddLayoutElement(labelBg, preferredHeight: 40f, flexibleWidth: 1f);
            labelBg.AddComponent<Image>().color = InputBgColor;
            HorizontalLayoutGroup labelLayout = labelBg.AddComponent<HorizontalLayoutGroup>();
            labelLayout.padding = new RectOffset(6, 6, 4, 4);
            labelLayout.childAlignment = TextAnchor.MiddleCenter;
            labelLayout.childControlWidth = true;
            labelLayout.childControlHeight = true;
            labelLayout.childForceExpandWidth = true;
            labelLayout.childForceExpandHeight = false;

            TMP_Text valueText = CreateText("Value", labelBg.transform, "-", 15f, FontStyles.Normal, TextPrimaryColor, TextAlignmentOptions.Center, 30f);
            valueText.overflowMode = TextOverflowModes.Ellipsis;

            CreateButton("NextBtn", box.transform, ">", SecondaryBtnColor, 36f, 40f, onNext, 16f);
            return valueText;
        }

        private TMP_InputField CreateIntegerInput(Transform parent, string defaultValue, float width)
        {
            GameObject inputObj = CreateUiObject("NumberInput", parent);
            AddLayoutElement(inputObj, preferredWidth: width, preferredHeight: 40f);
            inputObj.AddComponent<Image>().color = InputBgColor;

            GameObject textArea = CreateUiObject("TextArea", inputObj.transform);
            RectTransform areaRect = textArea.GetComponent<RectTransform>();
            StretchFull(areaRect, 6f, 4f);
            textArea.AddComponent<RectMask2D>();

            TMP_Text textComponent = CreateText("Text", textArea.transform, string.Empty, 16f, FontStyles.Normal, TextPrimaryColor, TextAlignmentOptions.Center, 30f);
            StretchFull(textComponent.rectTransform);

            TMP_InputField inputField = inputObj.AddComponent<TMP_InputField>();
            inputField.textViewport = areaRect;
            inputField.textComponent = textComponent;
            inputField.contentType = TMP_InputField.ContentType.IntegerNumber;
            inputField.characterLimit = 7;
            inputField.text = defaultValue;
            return inputField;
        }

        private void CreateButton(string name, Transform parent, string label, Color bgColor, float width, float height, Action onClick, float fontSize = 16f)
        {
            CreateButton(name, parent, label, bgColor, width, height, onClick, fontSize, out _, out _);
        }

        private void CreateButton(
            string name,
            Transform parent,
            string label,
            Color bgColor,
            float width,
            float height,
            Action onClick,
            float fontSize,
            out Image bgImage,
            out TMP_Text labelText)
        {
            GameObject btnObj = CreateUiObject(name, parent);
            AddLayoutElement(btnObj, preferredWidth: width, preferredHeight: height);
            bgImage = btnObj.AddComponent<Image>();
            bgImage.color = bgColor;

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = bgImage;
            if (onClick != null)
            {
                btn.onClick.AddListener(() => onClick());
            }

            HorizontalLayoutGroup layout = btnObj.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            labelText = CreateText("Label", btnObj.transform, label, fontSize, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.Center, height - 8f);
        }

        private TMP_Text CreateText(
            string name,
            Transform parent,
            string content,
            float fontSize,
            FontStyles fontStyle,
            Color color,
            TextAlignmentOptions alignment,
            float preferredHeight)
        {
            GameObject obj = CreateUiObject(name, parent);
            if (preferredHeight > 0f)
            {
                AddLayoutElement(obj, preferredHeight: preferredHeight);
            }

            TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = fontStyle;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.text = content;
            return tmp;
        }

        private void RefreshDynamicData()
        {
            var auth = NetworkAuthManager.Instance;
            var userData = UserDataManager.Instance;
            var profile = userData != null ? userData.MyProfile : null;

            string userInfo = auth != null && !string.IsNullOrEmpty(auth.AuthToken)
                ? $"UserId: {auth.UserId} | Nick: {auth.Username}"
                : "미로그인";
            string levelInfo = profile != null ? $"Lv.{profile.level}" : "Lv.?";
            string serverInfo = auth != null ? auth.ServerUrl : "-";
            if (_headerMetaText != null)
            {
                _headerMetaText.text = $"{userInfo} | {levelInfo} | {serverInfo}";
            }

            RebuildItemChoices();
            RebuildCharacterChoices();
            UpdateSelectorLabels();
            UpdateDebugLogToggleVisuals();
        }

        private void RebuildItemChoices()
        {
            int previousId = _selectedItemIndex >= 0 && _selectedItemIndex < _itemChoices.Count
                ? _itemChoices[_selectedItemIndex].id
                : -1;

            _itemChoices.Clear();
            if (DataManager.Instance != null)
            {
                List<ItemData> allItems = DataManager.Instance.GetAllData<ItemData>("Item");
                if (allItems != null)
                {
                    allItems.Sort((a, b) => a.id.CompareTo(b.id));
                    for (int i = 0; i < allItems.Count; i++)
                    {
                        ItemData item = allItems[i];
                        if (item == null || item.id <= 0) continue;
                        string locName = item.GetLocalizedName();
                        string display = string.IsNullOrEmpty(locName) || locName == item.name
                            ? $"#{item.id}"
                            : $"#{item.id} {locName}";
                        _itemChoices.Add(new ItemChoice { id = item.id, label = display });
                    }
                }
            }

            _selectedItemIndex = 0;
            if (previousId > 0)
            {
                int found = _itemChoices.FindIndex(x => x.id == previousId);
                if (found >= 0) _selectedItemIndex = found;
            }
        }

        private void RebuildCharacterChoices()
        {
            int prevGrantCharId = _selectedGrantCharIndex >= 0 && _selectedGrantCharIndex < _allCharChoices.Count
                ? _allCharChoices[_selectedGrantCharIndex].charId
                : -1;
            int prevLevelCharId = _selectedLevelCharIndex >= 0 && _selectedLevelCharIndex < _charChoices.Count
                ? _charChoices[_selectedLevelCharIndex].charId
                : -1;
            int prevSkillCharId = _selectedSkillCharIndex >= 0 && _selectedSkillCharIndex < _charChoices.Count
                ? _charChoices[_selectedSkillCharIndex].charId
                : -1;

            _charChoices.Clear();
            _allCharChoices.Clear();
            var ownedCharIds = new HashSet<int>();
            var userData = UserDataManager.Instance;
            if (userData != null && userData.OwnedCharacters != null)
            {
                var sorted = new List<UserCharacterDto>(userData.OwnedCharacters);
                sorted.Sort((a, b) => a.charId.CompareTo(b.charId));

                for (int i = 0; i < sorted.Count; i++)
                {
                    UserCharacterDto ch = sorted[i];
                    if (ch == null || ch.charId <= 0) continue;
                    ownedCharIds.Add(ch.charId);

                    string charName = GetLocalizedCharName(ch.charId);
                    string label = string.IsNullOrEmpty(charName)
                        ? $"Char #{ch.charId} (Lv.{ch.level})"
                        : $"#{ch.charId} {charName} (Lv.{ch.level})";
                    _charChoices.Add(new CharChoice { charId = ch.charId, label = label });
                }
            }

            if (DataManager.Instance != null)
            {
                List<CharData> allChars = DataManager.Instance.GetAllData<CharData>("Char");
                if (allChars != null)
                {
                    allChars.Sort((a, b) => a.id.CompareTo(b.id));
                    for (int i = 0; i < allChars.Count; i++)
                    {
                        CharData ch = allChars[i];
                        if (ch == null || ch.id <= 0) continue;

                        string charName = ch.GetLocalizedName();
                        string baseLabel = string.IsNullOrEmpty(charName) || charName == ch.name
                            ? $"#{ch.id}"
                            : $"#{ch.id} {charName}";
                        if (ownedCharIds.Contains(ch.id))
                        {
                            baseLabel += " [보유]";
                        }
                        _allCharChoices.Add(new CharChoice { charId = ch.id, label = baseLabel });
                    }
                }
            }

            _selectedGrantCharIndex = 0;
            _selectedLevelCharIndex = 0;
            _selectedSkillCharIndex = 0;
            if (prevGrantCharId > 0)
            {
                int idx = _allCharChoices.FindIndex(c => c.charId == prevGrantCharId);
                if (idx >= 0) _selectedGrantCharIndex = idx;
            }
            if (prevLevelCharId > 0)
            {
                int idx = _charChoices.FindIndex(c => c.charId == prevLevelCharId);
                if (idx >= 0) _selectedLevelCharIndex = idx;
            }
            if (prevSkillCharId > 0)
            {
                int idx = _charChoices.FindIndex(c => c.charId == prevSkillCharId);
                if (idx >= 0) _selectedSkillCharIndex = idx;
            }
        }

        private static string GetLocalizedCharName(int charId)
        {
            if (DataManager.Instance == null) return null;
            CharData data = DataManager.Instance.GetData<CharData>("Char", charId);
            return data != null ? data.GetLocalizedName() : null;
        }

        private void UpdateSelectorLabels()
        {
            if (_itemSelectorText != null)
            {
                _itemSelectorText.text = _itemChoices.Count > 0
                    ? _itemChoices[_selectedItemIndex].label
                    : "아이템 데이터 없음";
            }

            if (_grantCharSelectorText != null)
            {
                _grantCharSelectorText.text = _allCharChoices.Count > 0
                    ? _allCharChoices[_selectedGrantCharIndex].label
                    : "캐릭터 데이터 없음";
            }

            if (_levelCharSelectorText != null)
            {
                _levelCharSelectorText.text = _charChoices.Count > 0
                    ? _charChoices[_selectedLevelCharIndex].label
                    : "보유 캐릭터 없음";
            }

            if (_skillCharSelectorText != null)
            {
                _skillCharSelectorText.text = _charChoices.Count > 0
                    ? _charChoices[_selectedSkillCharIndex].label
                    : "보유 캐릭터 없음";
            }
        }

        private void StepItem(int delta)
        {
            if (_itemChoices.Count == 0) return;
            _selectedItemIndex = WrapIndex(_selectedItemIndex + delta, _itemChoices.Count);
            UpdateSelectorLabels();
        }

        private void StepGrantChar(int delta)
        {
            if (_allCharChoices.Count == 0) return;
            _selectedGrantCharIndex = WrapIndex(_selectedGrantCharIndex + delta, _allCharChoices.Count);
            UpdateSelectorLabels();
        }

        private void StepLevelChar(int delta)
        {
            if (_charChoices.Count == 0) return;
            _selectedLevelCharIndex = WrapIndex(_selectedLevelCharIndex + delta, _charChoices.Count);
            UpdateSelectorLabels();
        }

        private void StepSkillChar(int delta)
        {
            if (_charChoices.Count == 0) return;
            _selectedSkillCharIndex = WrapIndex(_selectedSkillCharIndex + delta, _charChoices.Count);
            UpdateSelectorLabels();
        }

        private static int WrapIndex(int index, int count)
        {
            if (count <= 0) return 0;
            int r = index % count;
            return r < 0 ? r + count : r;
        }

        private void OnClickRefreshDataAndUI()
        {
            SetStatus("데이터 및 UI 리프레시 중...", isPending: true);
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.RefreshOutGameDataAndUI(
                    showLoading: true,
                    showErrorToast: false,
                    onComplete: success =>
                    {
                        RefreshDynamicData();
                        SetStatus(success ? "데이터 및 UI 리프레시 완료" : "일부 데이터 리프레시 실패", isSuccess: success);
                    });
            }
            else if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.RefreshAllOutGameData(
                    showLoading: true,
                    showErrorToast: false,
                    onComplete: success =>
                    {
                        RefreshDynamicData();
                        SetStatus(success ? "데이터 리프레시 완료" : "일부 데이터 리프레시 실패", isSuccess: success);
                    });
            }
            else
            {
                SetStatus("UserDataManager / OutGameUIManager 없음", isSuccess: false);
            }
        }

        private void OnClickGrantSelectedItem()
        {
            if (_itemChoices.Count == 0)
            {
                SetStatus("선택할 아이템 데이터가 없습니다.", isSuccess: false);
                return;
            }

            if (!TryParsePositiveInt(_itemAmountInput, out int amount))
            {
                SetStatus("지급 수량은 1 이상의 정수여야 합니다.", isSuccess: false);
                return;
            }

            int itemId = _itemChoices[_selectedItemIndex].id;
            SetStatus($"아이템 #{itemId} x{amount} 요청 중...", isPending: true);
            OutGameCheatService.GrantGameItem(itemId, amount, HandleCheatResult);
        }

        private void OnClickGrantAllItems()
        {
            if (!TryParsePositiveInt(_allItemAmountInput, out int amount))
            {
                SetStatus("일괄 지급 수량은 1 이상의 정수여야 합니다.", isSuccess: false);
                return;
            }

            SetStatus($"전체 아이템 x{amount} 요청 중...", isPending: true);
            OutGameCheatService.GrantAllGameItems(amount, HandleCheatResult);
        }

        private void OnClickSetAccountLevel()
        {
            if (!TryParsePositiveInt(_accountLevelInput, out int targetLevel))
            {
                SetStatus("계정 레벨은 1 이상의 정수여야 합니다.", isSuccess: false);
                return;
            }

            SetStatus($"계정 레벨 {targetLevel} 변경 요청 중...", isPending: true);
            OutGameCheatService.SetAccountLevel(targetLevel, HandleCheatResult);
        }

        private void OnClickSetCharacterLevel()
        {
            if (_charChoices.Count == 0)
            {
                SetStatus("보유 캐릭터가 없습니다.", isSuccess: false);
                return;
            }

            if (!TryParsePositiveInt(_charLevelInput, out int targetLevel))
            {
                SetStatus("캐릭터 레벨은 1 이상의 정수여야 합니다.", isSuccess: false);
                return;
            }

            int charId = _charChoices[_selectedLevelCharIndex].charId;
            SetStatus($"캐릭터 #{charId} 레벨 {targetLevel} 변경 요청 중...", isPending: true);
            OutGameCheatService.SetCharacterLevel(charId, targetLevel, HandleCheatResult);
        }

        private void OnClickResetCharacterSkills()
        {
            if (_charChoices.Count == 0)
            {
                SetStatus("보유 캐릭터가 없습니다.", isSuccess: false);
                return;
            }

            int charId = _charChoices[_selectedSkillCharIndex].charId;
            SetStatus($"캐릭터 #{charId} 스킬 초기화 요청 중...", isPending: true);
            OutGameCheatService.ResetCharacterSkills(charId, HandleCheatResult);
        }

        private void OnClickGrantCharacter()
        {
            if (_allCharChoices.Count == 0)
            {
                SetStatus("캐릭터 데이터가 없습니다.", isSuccess: false);
                return;
            }

            int charId = _allCharChoices[_selectedGrantCharIndex].charId;
            SetStatus($"캐릭터 #{charId} 지급 요청 중...", isPending: true);
            OutGameCheatService.GrantCharacter(charId, HandleCheatResult);
        }

        private void OnClickMarkAllStoriesRead()
        {
            SetStatus("스토리 전체 읽음 처리 요청 중...", isPending: true);
            OutGameCheatService.MarkAllStoriesRead(HandleCheatResult);
        }

        private void OnClickResetAllStoriesUnread()
        {
            SetStatus("스토리 전체 미읽음 초기화 요청 중...", isPending: true);
            OutGameCheatService.ResetAllStoriesUnread(HandleCheatResult);
        }

        private void OnClickPlayDevTestStory()
        {
            if (_isLoadingTestStory) return;
            _ = PlayDevTestStoryAsync();
        }

        private async Awaitable PlayDevTestStoryAsync()
        {
            if (DataManager.Instance == null)
            {
                SetStatus("DataManager를 찾을 수 없습니다.", isSuccess: false);
                return;
            }

            _isLoadingTestStory = true;
            SetStatus("테스트 스토리(story_dev_test) 로딩 중...", isPending: true);

            StoryScriptData script;
            try
            {
                script = await DataManager.Instance.LoadStoryScriptAsync(DevTestStoryScriptId, destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null)
                {
                    SetStatus($"테스트 스토리 로딩 오류: {e.Message}", isSuccess: false);
                }
                return;
            }
            finally
            {
                _isLoadingTestStory = false;
            }

            if (this == null) return;
            if (script == null)
            {
                SetStatus("테스트 스토리(story_dev_test)를 불러오지 못했습니다.", isSuccess: false);
                return;
            }

            if (_testStoryCanvasObj == null)
            {
                _testStoryCanvasObj = new GameObject("OutGameDevTestStoryCanvas");
                Canvas canvas = _testStoryCanvasObj.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 5001;

                CanvasScaler scaler = _testStoryCanvasObj.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                _testStoryCanvasObj.AddComponent<GraphicRaycaster>();
            }

            if (_testStoryPlayerInstance == null)
            {
                GameObject prefab = Resources.Load<GameObject>("UIPrefabs/Panels/StoryPlayerPanel");
                if (prefab == null)
                {
                    SetStatus("StoryPlayerPanel 프리팹을 찾을 수 없습니다.", isSuccess: false);
                    return;
                }

                _testStoryPlayerInstance = Instantiate(prefab, _testStoryCanvasObj.transform, false);
            }

            StoryPlayerController controller = _testStoryPlayerInstance.GetComponent<StoryPlayerController>();
            if (controller == null)
            {
                _testStoryPlayerInstance.SetActive(false);
                _testStoryCanvasObj.SetActive(false);
                SetStatus("StoryPlayerController를 찾을 수 없습니다.", isSuccess: false);
                return;
            }

            Hide();
            _testStoryCanvasObj.SetActive(true);
            _testStoryPlayerInstance.SetActive(true);
            _testStoryCanvasObj.transform.SetAsLastSibling();
            _testStoryPlayerInstance.transform.SetAsLastSibling();

            controller.PlayScript(script, 0, wasSkipped =>
            {
                if (_testStoryPlayerInstance != null) _testStoryPlayerInstance.SetActive(false);
                if (_testStoryCanvasObj != null) _testStoryCanvasObj.SetActive(false);
                if (this != null)
                {
                    SetStatus(wasSkipped ? "테스트 스토리 스킵 완료" : "테스트 스토리 재생 완료", isSuccess: true);
                }
            });
        }

        private void OnClickResetRedDotSeenStates()
        {
            SetStatus("레드닷 확인 기록 초기화 요청 중...", isPending: true);
            OutGameCheatService.ResetRedDotSeenStates(HandleCheatResult);
        }

        private void OnClickGrantPaidGem()
        {
            SetStatus("유료재화(PaidGem) +100 요청 중...", isPending: true);
            OutGameCheatService.GrantCurrency(1, 100, HandleCheatResult);
        }

        private void OnClickGrantCash()
        {
            SetStatus("캐쉬(Cash) +10,000 요청 중...", isPending: true);
            OutGameCheatService.GrantCurrency(3, 10000, HandleCheatResult);
        }

        private void OnClickToggleNetworkLog()
        {
            bool enabled = DevDebugLogOverlay.ToggleNetworkLog();
            SetStatus($"네트워크 통신 로그 표시: {(enabled ? "ON" : "OFF")}", isSuccess: true);
        }

        private void OnClickToggleSoundLog()
        {
            bool enabled = DevDebugLogOverlay.ToggleSoundLog();
            SetStatus($"사운드 로그 표시: {(enabled ? "ON" : "OFF")}", isSuccess: true);
        }

        private void HandleDebugLogSettingsChanged()
        {
            if (this == null) return;
            UpdateDebugLogToggleVisuals();
        }

        private void UpdateDebugLogToggleVisuals()
        {
            ApplyToggleVisual(_networkLogToggleBg, _networkLogToggleLabel, DevDebugLogOverlay.NetworkLogEnabled);
            ApplyToggleVisual(_soundLogToggleBg, _soundLogToggleLabel, DevDebugLogOverlay.SoundLogEnabled);
        }

        private static void ApplyToggleVisual(Image bg, TMP_Text label, bool isOn)
        {
            if (bg != null) bg.color = isOn ? PrimaryBtnColor : SecondaryBtnColor;
            if (label != null) label.text = isOn ? "ON" : "OFF";
        }

        private void HandleCheatResult(bool success, string message)
        {
            if (this == null) return;
            RefreshDynamicData();
            SetStatus(message, isSuccess: success);
            OutGameUIManager.Instance?.ShowToast(message);
        }

        private void SetStatus(string message, bool isSuccess = false, bool isPending = false)
        {
            if (_statusText == null) return;
            if (isPending)
            {
                _statusText.color = TextMutedColor;
                _statusText.text = "[...] " + message;
            }
            else if (isSuccess)
            {
                _statusText.color = SuccessColor;
                _statusText.text = "[OK] " + message;
            }
            else
            {
                _statusText.color = ErrorColor;
                _statusText.text = "[ERR] " + message;
            }
        }

        private static bool TryParsePositiveInt(TMP_InputField input, out int value)
        {
            value = 0;
            return input != null && int.TryParse(input.text, out value) && value > 0;
        }

        private void ResolveFont()
        {
            TMP_FontAsset baseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/NanumGothic SDF")
                ?? TMP_Settings.defaultFontAsset;
            TMP_FontAsset resolved = baseFont != null
                ? LocalizationManager.ResolveFont(baseFont, LocalizationManager.CurrentLanguage)
                : null;
            _font = resolved != null ? resolved : baseFont;
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private static void StretchFull(RectTransform rect, float padX = 0f, float padY = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padX, padY);
            rect.offsetMax = new Vector2(-padX, -padY);
        }

        private static void AddLayoutElement(
            GameObject obj,
            float preferredWidth = -1f,
            float preferredHeight = -1f,
            float flexibleWidth = -1f,
            float flexibleHeight = -1f,
            float minHeight = -1f)
        {
            LayoutElement le = obj.AddComponent<LayoutElement>();
            if (preferredWidth >= 0f)
            {
                le.preferredWidth = preferredWidth;
                le.minWidth = preferredWidth;
                le.flexibleWidth = flexibleWidth >= 0f ? flexibleWidth : 0f;
            }
            else if (flexibleWidth >= 0f)
            {
                le.flexibleWidth = flexibleWidth;
            }

            if (preferredHeight >= 0f)
            {
                le.preferredHeight = preferredHeight;
                le.minHeight = minHeight >= 0f ? minHeight : preferredHeight;
                le.flexibleHeight = flexibleHeight >= 0f ? flexibleHeight : 0f;
            }
            else
            {
                if (flexibleHeight >= 0f) le.flexibleHeight = flexibleHeight;
                if (minHeight >= 0f) le.minHeight = minHeight;
            }
        }
    }
}
#endif
