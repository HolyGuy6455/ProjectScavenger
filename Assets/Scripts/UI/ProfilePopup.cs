using System;
using System.Globalization;
using Scavenger.Network.DTOs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class ProfilePopup : MonoBehaviour
    {
        [Header("헤더")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private GameObject subtitleDivider;
        [SerializeField] private GameObject subtitleTextObj;

        [Header("스탠딩 전시 (4슬롯)")]
        [SerializeField] private Image[] showcaseImages;
        [SerializeField] private Button[] showcaseSlotButtons;
        [SerializeField] private Button[] showcaseClearButtons;
        [SerializeField] private GameObject[] showcaseClearButtonObjs;
        [SerializeField] private GameObject[] showcaseEmptyIndicators;

        [Header("신원 정보")]
        [SerializeField] private Image profileAvatarImage;
        [SerializeField] private TextMeshProUGUI playerNameText;
        [SerializeField] private GameObject titleMottoObj;
        [SerializeField] private TextMeshProUGUI currentLevelText;
        [SerializeField] private TextMeshProUGUI nextLevelText;
        [SerializeField] private RectTransform expFillRect;
        [SerializeField] private TextMeshProUGUI expValueText;

        [Header("탐사 기록")]
        [SerializeField] private TextMeshProUGUI ownedCharValueText;
        [SerializeField] private TextMeshProUGUI stageClearValueText;
        [SerializeField] private TextMeshProUGUI killMonsterValueText;
        [SerializeField] private TextMeshProUGUI readStoryValueText;

        [Header("하단 정보")]
        [SerializeField] private TextMeshProUGUI uidValueText;
        [SerializeField] private Button copyUidButton;
        [SerializeField] private TextMeshProUGUI issuedDateValueText;

        [Header("편집 버튼 (본인 전용)")]
        [SerializeField] private GameObject editAvatarButtonObj;
        [SerializeField] private GameObject editNicknameButtonObj;
        [SerializeField] private Button editAvatarButton;
        [SerializeField] private Button editNicknameButton;

        private const int ShowcaseSlotCount = 4;

        private bool _isSelfMode = true;
        private int _targetUserId;
        private int _requestVersion;
        private ProfileResponse _currentProfile;
        private readonly int[] _savedShowcaseCharIds = new int[ShowcaseSlotCount];
        private readonly int[] _workingShowcaseCharIds = new int[ShowcaseSlotCount];
        private bool _hasShowcaseSnapshot;
        private bool _isShowcaseDirty;

        private void Awake()
        {
            if (copyUidButton != null)
            {
                copyUidButton.onClick.RemoveListener(OnClickCopyUid);
                copyUidButton.onClick.AddListener(OnClickCopyUid);
            }

            if (editAvatarButton != null)
            {
                editAvatarButton.onClick.RemoveListener(OnClickEditAvatar);
                editAvatarButton.onClick.AddListener(OnClickEditAvatar);
            }

            if (editNicknameButton != null)
            {
                editNicknameButton.onClick.RemoveListener(OnClickEditNickname);
                editNicknameButton.onClick.AddListener(OnClickEditNickname);
            }

            if (showcaseSlotButtons != null)
            {
                for (int i = 0; i < showcaseSlotButtons.Length; i++)
                {
                    Button btn = showcaseSlotButtons[i];
                    if (btn == null) continue;
                    int index = i;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnClickShowcaseSlot(index));
                }
            }

            if (showcaseClearButtons != null)
            {
                for (int i = 0; i < showcaseClearButtons.Length; i++)
                {
                    Button btn = showcaseClearButtons[i];
                    if (btn == null) continue;
                    int index = i;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnClickClearShowcaseSlot(index));
                }
            }
        }

        public void ConfigureForSelf()
        {
            _isSelfMode = true;
            _targetUserId = 0;
        }

        public void ConfigureForUser(int userId)
        {
            _isSelfMode = false;
            _targetUserId = userId;
        }

        private void OnEnable()
        {
            // 칭호와 헤더 부제목은 명칭 확정 전까지 숨깁니다.
            if (titleMottoObj != null) titleMottoObj.SetActive(false);
            if (subtitleDivider != null) subtitleDivider.SetActive(false);
            if (subtitleTextObj != null) subtitleTextObj.SetActive(false);

            if (editAvatarButtonObj != null) editAvatarButtonObj.SetActive(_isSelfMode);
            if (editNicknameButtonObj != null) editNicknameButtonObj.SetActive(_isSelfMode);

            _hasShowcaseSnapshot = false;
            _isShowcaseDirty = false;
            Array.Clear(_savedShowcaseCharIds, 0, ShowcaseSlotCount);
            Array.Clear(_workingShowcaseCharIds, 0, ShowcaseSlotCount);

            for (int i = 0; i < ShowcaseSlotCount; i++)
            {
                if (showcaseSlotButtons != null && i < showcaseSlotButtons.Length && showcaseSlotButtons[i] != null)
                    showcaseSlotButtons[i].interactable = _isSelfMode;
                SetShowcaseClearActive(i, false);
                if (showcaseEmptyIndicators != null && i < showcaseEmptyIndicators.Length && showcaseEmptyIndicators[i] != null)
                    showcaseEmptyIndicators[i].SetActive(false);
            }

            RefreshTitleText();
            LocalizationManager.OnLanguageChanged += RefreshLocalizedLabels;

            int version = ++_requestVersion;
            var dataManager = UserDataManager.Instance;
            if (dataManager == null) return;

            if (_isSelfMode)
            {
                dataManager.OnProfileUpdated -= HandleSelfProfileUpdated;
                dataManager.OnProfileUpdated += HandleSelfProfileUpdated;

                ProfileResponse cached = dataManager.MyProfile;
                if (cached != null)
                {
                    ApplyProfile(cached);
                }

                dataManager.FetchMyProfile(showLoading: cached == null, showErrorToast: true, onComplete: profile =>
                {
                    if (this == null || !isActiveAndEnabled || version != _requestVersion) return;
                    if (profile != null) ApplyProfile(profile);
                });
            }
            else
            {
                dataManager.FetchUserProfile(_targetUserId, profile =>
                {
                    if (this == null || !isActiveAndEnabled || version != _requestVersion) return;
                    if (profile != null) ApplyProfile(profile);
                });
            }
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshLocalizedLabels;
            FlushPendingShowcaseChanges();
            _requestVersion++;
            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnProfileUpdated -= HandleSelfProfileUpdated;
            }
        }

        private void RefreshTitleText()
        {
            if (titleText == null) return;
            LocalizedText.ApplyFont(titleText);
            titleText.text = LocalizationManager.Get(_isSelfMode ? "UI_PROFILE_TITLE_SELF" : "UI_PROFILE_TITLE_OTHER");
        }

        private void RefreshLocalizedLabels()
        {
            RefreshTitleText();
            if (_currentProfile != null) ApplyProfile(_currentProfile);
        }

        private void HandleSelfProfileUpdated()
        {
            if (!_isSelfMode || UserDataManager.Instance == null || UserDataManager.Instance.MyProfile == null) return;
            ApplyProfile(UserDataManager.Instance.MyProfile);
        }

        private void ApplyProfile(ProfileResponse profile)
        {
            if (profile == null) return;
            _currentProfile = profile;

            if (playerNameText != null)
                playerNameText.text = profile.username ?? string.Empty;

            int level = Mathf.Max(1, profile.level);
            int exp = Mathf.Max(0, profile.exp);
            int nextLevelExp = Mathf.Max(0, profile.nextLevelExp);

            if (currentLevelText != null)
                currentLevelText.text = $"Lv. {level}";

            if (nextLevelText != null)
            {
                LocalizedText.ApplyFont(nextLevelText);
                nextLevelText.text = nextLevelExp > 0
                    ? LocalizationManager.Get("UI_PROFILE_NEXT_LEVEL_FORMAT", level + 1)
                    : "MAX";
            }

            if (expFillRect != null)
            {
                float ratio = nextLevelExp > 0 ? Mathf.Clamp01((float)exp / nextLevelExp) : 1f;
                expFillRect.anchorMax = new Vector2(ratio, 1f);
            }

            if (expValueText != null)
                expValueText.text = nextLevelExp > 0 ? $"{exp:N0} / {nextLevelExp:N0}" : $"{exp:N0}";

            if (ownedCharValueText != null)
                ownedCharValueText.text = $"{profile.ownedCharCount} / {profile.totalCharCount}";

            if (stageClearValueText != null)
            {
                LocalizedText.ApplyFont(stageClearValueText);
                stageClearValueText.text = LocalizationManager.Get("UI_PROFILE_STAT_CLEAR_COUNT_FORMAT", $"{profile.stageClearCount:N0}");
            }

            if (killMonsterValueText != null)
                killMonsterValueText.text = $"{profile.killMonsterCount:N0}";

            if (readStoryValueText != null)
                readStoryValueText.text = $"{profile.readStoryCount} / {profile.totalStoryCount}";

            if (uidValueText != null)
                uidValueText.text = profile.userId.ToString();

            if (issuedDateValueText != null)
                issuedDateValueText.text = FormatIssuedDate(profile.createdAtUtc);

            if (profileAvatarImage != null)
            {
                Sprite avatar = ProfileIconHelper.LoadProfileIconSprite(profile.profileIconId);
                if (avatar != null)
                {
                    profileAvatarImage.sprite = avatar;
                    profileAvatarImage.enabled = true;
                }
            }

            for (int i = 0; i < ShowcaseSlotCount; i++)
            {
                _savedShowcaseCharIds[i] = (profile.showcaseCharIds != null && i < profile.showcaseCharIds.Length)
                    ? profile.showcaseCharIds[i]
                    : 0;
            }

            if (!_isSelfMode || !_isShowcaseDirty)
            {
                Array.Copy(_savedShowcaseCharIds, _workingShowcaseCharIds, ShowcaseSlotCount);
            }

            _hasShowcaseSnapshot = true;
            RefreshShowcaseSlots();
        }

        private void RefreshShowcaseSlots()
        {
            for (int i = 0; i < ShowcaseSlotCount; i++)
            {
                int charId = _workingShowcaseCharIds[i];

                if (showcaseImages != null && i < showcaseImages.Length && showcaseImages[i] != null)
                {
                    Image slotImg = showcaseImages[i];
                    Sprite stand = charId > 0 ? LoadCharacterSprite(charId, stand: true) : null;
                    if (stand != null)
                    {
                        slotImg.sprite = stand;
                        RectTransform rt = slotImg.rectTransform;
                        rt.anchoredPosition = new Vector2(charId == 1 ? -26f : 0f, -1f);
                        slotImg.gameObject.SetActive(true);
                    }
                    else
                    {
                        slotImg.gameObject.SetActive(false);
                    }
                }

                if (showcaseSlotButtons != null && i < showcaseSlotButtons.Length && showcaseSlotButtons[i] != null)
                {
                    showcaseSlotButtons[i].interactable = _isSelfMode;
                }

                SetShowcaseClearActive(i, _isSelfMode && charId > 0);

                if (showcaseEmptyIndicators != null && i < showcaseEmptyIndicators.Length && showcaseEmptyIndicators[i] != null)
                {
                    showcaseEmptyIndicators[i].SetActive(_isSelfMode && charId <= 0);
                }
            }
        }

        private void SetShowcaseClearActive(int index, bool active)
        {
            if (showcaseClearButtonObjs != null && index >= 0 && index < showcaseClearButtonObjs.Length && showcaseClearButtonObjs[index] != null)
            {
                showcaseClearButtonObjs[index].SetActive(active);
                return;
            }
            if (showcaseClearButtons != null && index >= 0 && index < showcaseClearButtons.Length && showcaseClearButtons[index] != null)
            {
                showcaseClearButtons[index].gameObject.SetActive(active);
            }
        }

        private void OnClickShowcaseSlot(int slotIndex)
        {
            if (!_isSelfMode || !_hasShowcaseSnapshot || slotIndex < 0 || slotIndex >= ShowcaseSlotCount || OutGameUIManager.Instance == null)
                return;

            var selectPopup = OutGameUIManager.Instance.ShowPopup<SelectCharacterPopup>(OutGamePopupType.SelectCharacter);
            if (selectPopup == null) return;

            selectPopup.Open(selectedData =>
            {
                if (this == null || !isActiveAndEnabled || selectedData == null) return;
                ApplyShowcaseSelection(slotIndex, selectedData.id);
            }, _workingShowcaseCharIds[slotIndex], _workingShowcaseCharIds);
        }

        private void ApplyShowcaseSelection(int slotIndex, int selectedCharId)
        {
            if (slotIndex < 0 || slotIndex >= ShowcaseSlotCount || selectedCharId <= 0)
                return;

            int prevCharId = _workingShowcaseCharIds[slotIndex];
            if (prevCharId == selectedCharId) return;

            for (int i = 0; i < ShowcaseSlotCount; i++)
            {
                if (i != slotIndex && _workingShowcaseCharIds[i] == selectedCharId)
                {
                    _workingShowcaseCharIds[i] = prevCharId;
                    break;
                }
            }

            _workingShowcaseCharIds[slotIndex] = selectedCharId;
            _isShowcaseDirty = HasShowcaseChanged();
            RefreshShowcaseSlots();
        }

        private void OnClickClearShowcaseSlot(int slotIndex)
        {
            if (!_isSelfMode || !_hasShowcaseSnapshot || slotIndex < 0 || slotIndex >= ShowcaseSlotCount)
                return;

            if (_workingShowcaseCharIds[slotIndex] == 0) return;

            _workingShowcaseCharIds[slotIndex] = 0;
            _isShowcaseDirty = HasShowcaseChanged();
            RefreshShowcaseSlots();
        }

        private bool HasShowcaseChanged()
        {
            for (int i = 0; i < ShowcaseSlotCount; i++)
            {
                if (_workingShowcaseCharIds[i] != _savedShowcaseCharIds[i])
                    return true;
            }
            return false;
        }

        private void FlushPendingShowcaseChanges()
        {
            if (!_isSelfMode || !_hasShowcaseSnapshot || !_isShowcaseDirty || !HasShowcaseChanged())
            {
                _isShowcaseDirty = false;
                return;
            }

            _isShowcaseDirty = false;
            if (!Application.isPlaying || UserDataManager.Instance == null)
                return;

            int[] pending = (int[])_workingShowcaseCharIds.Clone();
            Array.Copy(pending, _savedShowcaseCharIds, ShowcaseSlotCount);
            UserDataManager.Instance.UpdateShowcase(pending, showLoading: false);
        }

        private static Sprite LoadCharacterSprite(int charId, bool stand)
        {
            if (charId <= 0 || DataManager.Instance == null || SpriteManager.Instance == null)
                return null;

            var charData = DataManager.Instance.GetData<CharData>("Char", charId);
            if (charData == null) return null;

            string path = stand ? charData.resourceStand : charData.resourceSlot;
            return !string.IsNullOrEmpty(path) ? SpriteManager.Instance.LoadSprite(path) : null;
        }

        private static string FormatIssuedDate(string createdAtUtc)
        {
            if (!string.IsNullOrEmpty(createdAtUtc) &&
                DateTime.TryParse(createdAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
            {
                return parsed.ToLocalTime().ToString("yyyy.MM.dd");
            }
            return "-";
        }

        private void OnClickCopyUid()
        {
            string uid = _currentProfile != null
                ? _currentProfile.userId.ToString()
                : (uidValueText != null ? uidValueText.text : string.Empty);

            if (string.IsNullOrWhiteSpace(uid)) return;

            GUIUtility.systemCopyBuffer = uid;
            OutGameUIManager.Instance?.ShowToast(LocalizationManager.Get("UI_PROFILE_TOAST_UID_COPIED"));
        }

        private void OnClickEditNickname()
        {
            if (!_isSelfMode || OutGameUIManager.Instance == null) return;

            string currentName = _currentProfile != null && !string.IsNullOrEmpty(_currentProfile.username)
                ? _currentProfile.username
                : (playerNameText != null ? playerNameText.text : string.Empty);

            DefaultInputPopup inputPopup = null;
            inputPopup = OutGameUIManager.Instance.ShowDefaultInputPopup(
                title: LocalizationManager.Get("UI_PROFILE_NICKNAME_TITLE"),
                onConfirm: rawInput =>
                {
                    string trimmed = rawInput != null ? rawInput.Trim() : string.Empty;
                    if (string.IsNullOrEmpty(trimmed) || trimmed == currentName)
                    {
                        if (inputPopup != null) inputPopup.Close();
                        return;
                    }
                    if (UserDataManager.Instance == null)
                    {
                        if (inputPopup != null) inputPopup.Close();
                        return;
                    }

                    if (inputPopup != null) inputPopup.SetSubmitting(true);
                    UserDataManager.Instance.UpdateNickname(trimmed, updated =>
                    {
                        if (inputPopup != null) inputPopup.Close();
                        if (this != null && isActiveAndEnabled) ApplyProfile(updated);
                        OutGameUIManager.Instance?.ShowToast(LocalizationManager.Get("UI_PROFILE_TOAST_NICKNAME_CHANGED"));
                    }, err =>
                    {
                        if (inputPopup != null && inputPopup.isActiveAndEnabled)
                        {
                            inputPopup.SetSubmitting(false);
                            inputPopup.ShowError(err);
                        }
                        else
                        {
                            OutGameUIManager.Instance?.ShowToast(err);
                        }
                    });
                },
                initialText: currentName,
                placeholder: LocalizationManager.Get("UI_PROFILE_NICKNAME_PLACEHOLDER"),
                characterLimit: 12,
                description: LocalizationManager.Get("UI_PROFILE_NICKNAME_DESC"),
                validator: raw =>
                {
                    string trimmed = raw != null ? raw.Trim() : string.Empty;
                    if (trimmed.Length < 2 || trimmed.Length > 12)
                        return LocalizationManager.Get("UI_PROFILE_ERR_NICKNAME_LENGTH");
                    if (!InputCharacterFilter.Nickname.IsValid(trimmed))
                        return LocalizationManager.Get("UI_PROFILE_ERR_NICKNAME_CHARS");
                    return null;
                },
                inputFilter: InputCharacterFilter.Nickname,
                closeOnConfirm: false);
        }

        private void OnClickEditAvatar()
        {
            if (!_isSelfMode || OutGameUIManager.Instance == null) return;

            int currentIconId = _currentProfile != null && _currentProfile.profileIconId > 0
                ? _currentProfile.profileIconId
                : ProfileIconHelper.DefaultProfileIconId;

            ProfileIconPopup iconPopup = OutGameUIManager.Instance.ShowPopup<ProfileIconPopup>(OutGamePopupType.ProfileIcon);
            if (iconPopup == null) return;

            iconPopup.Open(currentIconId, selectedIconId =>
            {
                if (UserDataManager.Instance == null)
                {
                    if (iconPopup != null) iconPopup.Close();
                    return;
                }

                if (iconPopup != null) iconPopup.SetSubmitting(true);
                UserDataManager.Instance.UpdateProfileIcon(selectedIconId, updated =>
                {
                    if (iconPopup != null)
                    {
                        iconPopup.SetSubmitting(false);
                        iconPopup.Close();
                    }
                    if (this != null && isActiveAndEnabled) ApplyProfile(updated);
                    OutGameUIManager.Instance?.ShowToast(LocalizationManager.Get("UI_PROFILE_TOAST_ICON_CHANGED"));
                }, err =>
                {
                    if (iconPopup != null && iconPopup.isActiveAndEnabled)
                    {
                        iconPopup.SetSubmitting(false);
                    }
                    OutGameUIManager.Instance?.ShowToast(err);
                });
            });
        }
    }
}
