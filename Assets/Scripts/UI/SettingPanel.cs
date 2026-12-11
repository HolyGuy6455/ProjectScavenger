using Scavenger.Manager;
using Scavenger.Network;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityFigmaBridge.Runtime.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 설정 화면(SettingPanel) UI 표시와 사용자 입력을 처리하는 뷰 컴포넌트입니다.
    /// 실제 설정 데이터의 로드/저장/시스템 반영은 <see cref="SettingManager"/>가 담당합니다.
    /// </summary>
    public class SettingPanel : MonoBehaviour
    {
        public enum SettingTab
        {
            Gameplay = 0,
            Sound = 1,
            Account = 2
        }

        private static readonly Color ApplyActiveFillColor = new Color(0.329f, 0.455f, 0.361f, 1f);
        private static readonly Color ApplyActiveStrokeColor = new Color(0.247f, 0.349f, 0.275f, 1f);
        private static readonly Color ApplyActiveTextColor = new Color(1.000f, 0.992f, 0.973f, 1f);

        private static readonly Color ApplyIdleFillColor = new Color(0.918f, 0.898f, 0.859f, 1f);
        private static readonly Color ApplyIdleStrokeColor = new Color(0.831f, 0.796f, 0.733f, 1f);
        private static readonly Color ApplyIdleTextColor = new Color(0.608f, 0.576f, 0.525f, 1f);

        private static readonly Color TabSelectedFillColor = new Color(0.980f, 0.965f, 0.933f, 1f);
        private static readonly Color TabIdleFillColor = new Color(0.957f, 0.929f, 0.878f, 1f);
        private static readonly Color TabSelectedTextColor = new Color(0.329f, 0.455f, 0.361f, 1f);
        private static readonly Color TabIdleTextColor = new Color(0.478f, 0.431f, 0.388f, 1f);

        [Header("Navigation")]
        [SerializeField] private Button backButton;

        [Header("Tabs")]
        [SerializeField] private Button gameplayTabButton;
        [SerializeField] private FigmaImage gameplayTabImage;
        [SerializeField] private TMP_Text gameplayTabText;
        [SerializeField] private GameObject gameplayTabUnderline;
        [SerializeField] private GameObject gameplayTabContent;

        [SerializeField] private Button soundTabButton;
        [SerializeField] private FigmaImage soundTabImage;
        [SerializeField] private TMP_Text soundTabText;
        [SerializeField] private GameObject soundTabUnderline;
        [SerializeField] private GameObject soundTabContent;

        [SerializeField] private Button accountTabButton;
        [SerializeField] private FigmaImage accountTabImage;
        [SerializeField] private TMP_Text accountTabText;
        [SerializeField] private GameObject accountTabUnderline;
        [SerializeField] private GameObject accountTabContent;

        [Header("Setting Rows - Gameplay")]
        [SerializeField] private SettingRowSelector languageRow;
        [SerializeField] private SettingRowRadioButton ultimatePlaybackRow;
        [SerializeField] private SettingRowCheckBox autoSkillOnEmptyAmmoRow;
        [SerializeField] private SettingRowCheckBox autoSwitchOnDeathRow;
        [SerializeField] private SettingRowSelector screenModeRow;
        [SerializeField] private SettingRowSelector resolutionRow;

        [Header("Setting Rows - Sound")]
        [SerializeField] private SettingRowSlider masterVolumeRow;
        [SerializeField] private SettingRowSlider bgmVolumeRow;
        [SerializeField] private SettingRowSlider sfxVolumeRow;

        [Header("Account Actions")]
        [SerializeField] private Button deleteAccountButton;

        [Header("Bottom Actions")]
        [SerializeField] private Button resetDefaultButton;
        [SerializeField] private Button applyButton;
        [SerializeField] private FigmaImage applyButtonImage;
        [SerializeField] private TMP_Text applyButtonText;

        private bool _listenersBound;
        private SettingTab _currentTab = SettingTab.Gameplay;
        private bool _suppressPreview;

        private void Awake()
        {
            BindListeners();
        }

        private void OnEnable()
        {
            BindListeners();
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
            SelectTab(SettingTab.Gameplay);
            SyncFromManager();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            SettingManager.ApplySavedSoundVolumes();
        }

        private void OnDestroy()
        {
            if (languageRow != null) languageRow.OnValueChanged -= HandleRowValueChanged;
            if (ultimatePlaybackRow != null) ultimatePlaybackRow.OnValueChanged -= HandleRowValueChanged;
            if (autoSkillOnEmptyAmmoRow != null) autoSkillOnEmptyAmmoRow.OnValueChanged -= HandleRowValueChanged;
            if (autoSwitchOnDeathRow != null) autoSwitchOnDeathRow.OnValueChanged -= HandleRowValueChanged;
            if (screenModeRow != null) screenModeRow.OnValueChanged -= HandleRowValueChanged;
            if (resolutionRow != null) resolutionRow.OnValueChanged -= HandleRowValueChanged;
            if (masterVolumeRow != null) masterVolumeRow.OnValueChanged -= HandleSoundRowValueChanged;
            if (bgmVolumeRow != null) bgmVolumeRow.OnValueChanged -= HandleSoundRowValueChanged;
            if (sfxVolumeRow != null) sfxVolumeRow.OnValueChanged -= HandleSoundRowValueChanged;
        }

        private void BindListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            if (backButton != null && backButton.GetComponent<UI_NavigateBackButton>() == null)
            {
                backButton.onClick.AddListener(OnClickBack);
            }

            if (gameplayTabButton != null)
            {
                gameplayTabButton.onClick.AddListener(() => SelectTab(SettingTab.Gameplay));
            }

            if (soundTabButton != null)
            {
                soundTabButton.onClick.AddListener(() => SelectTab(SettingTab.Sound));
            }

            if (accountTabButton != null)
            {
                accountTabButton.onClick.AddListener(() => SelectTab(SettingTab.Account));
            }

            if (deleteAccountButton != null)
            {
                deleteAccountButton.onClick.AddListener(OnClickDeleteAccount);
            }

            if (resetDefaultButton != null)
            {
                resetDefaultButton.onClick.AddListener(OnClickResetDefault);
            }

            if (applyButton != null)
            {
                applyButton.onClick.AddListener(OnClickApply);
            }

            BindRow(languageRow, HandleRowValueChanged);
            BindRow(ultimatePlaybackRow, HandleRowValueChanged);
            BindRow(autoSkillOnEmptyAmmoRow, HandleRowValueChanged);
            BindRow(autoSwitchOnDeathRow, HandleRowValueChanged);
            BindRow(screenModeRow, HandleRowValueChanged);
            BindRow(resolutionRow, HandleRowValueChanged);
            BindRow(masterVolumeRow, HandleSoundRowValueChanged);
            BindRow(bgmVolumeRow, HandleSoundRowValueChanged);
            BindRow(sfxVolumeRow, HandleSoundRowValueChanged);
        }

        private static void BindRow(SettingRow row, System.Action<SettingRow> handler)
        {
            if (row == null) return;
            row.OnValueChanged -= handler;
            row.OnValueChanged += handler;
        }

        public void SelectTab(SettingTab tab)
        {
            _currentTab = tab;
            ApplyTabVisual(gameplayTabImage, gameplayTabText, gameplayTabUnderline, gameplayTabContent, tab == SettingTab.Gameplay);
            ApplyTabVisual(soundTabImage, soundTabText, soundTabUnderline, soundTabContent, tab == SettingTab.Sound);
            ApplyTabVisual(accountTabImage, accountTabText, accountTabUnderline, accountTabContent, tab == SettingTab.Account);

            if (resetDefaultButton != null)
            {
                resetDefaultButton.gameObject.SetActive(tab != SettingTab.Account);
            }
        }

        private static void ApplyTabVisual(FigmaImage tabImage, TMP_Text tabText, GameObject underline, GameObject content, bool selected)
        {
            if (tabImage != null)
            {
                tabImage.FillColor = selected ? TabSelectedFillColor : TabIdleFillColor;
                tabImage.SetAllDirty();
            }

            if (tabText != null)
            {
                tabText.color = selected ? TabSelectedTextColor : TabIdleTextColor;
            }

            if (underline != null)
            {
                underline.SetActive(selected);
            }

            if (content != null)
            {
                content.SetActive(selected);
            }
        }

        public void SyncFromManager()
        {
            SettingManager.EnsureInitialized();
            _suppressPreview = true;

            if (languageRow != null)
            {
                int currentIdx = SettingManager.GetLanguageIndex(SettingManager.Language);
                int defaultIdx = SettingManager.GetLanguageIndex(SettingManager.DefaultLanguage);
                languageRow.Configure(SettingManager.GetLanguageDisplayNames(), currentIdx, defaultIdx, false);
            }

            ultimatePlaybackRow?.Configure(null, (int)SettingManager.UltimatePlayback, (int)SettingManager.DefaultUltimatePlayback);

            autoSkillOnEmptyAmmoRow?.Configure(
                SettingManager.AutoSkillOnEmptyAmmo,
                SettingManager.DefaultAutoSkillOnEmptyAmmo,
                ResolveLocalized("UI_SETTING_CHECK_ON", "사용"),
                ResolveLocalized("UI_SETTING_CHECK_OFF", "사용 안 함"));

            autoSwitchOnDeathRow?.Configure(
                SettingManager.AutoSwitchOnDeath,
                SettingManager.DefaultAutoSwitchOnDeath,
                ResolveLocalized("UI_SETTING_CHECK_ON", "사용"),
                ResolveLocalized("UI_SETTING_CHECK_OFF", "사용 안 함"));

            bool showDisplay = SettingManager.SupportsDisplaySettings;
            if (screenModeRow != null)
            {
                screenModeRow.gameObject.SetActive(showDisplay);
                if (showDisplay)
                {
                    screenModeRow.Configure(GetScreenModeDisplayNames(), (int)SettingManager.ScreenMode, (int)SettingManager.DefaultScreenMode, false);
                }
            }

            if (resolutionRow != null)
            {
                resolutionRow.gameObject.SetActive(showDisplay);
                if (showDisplay)
                {
                    var resLabels = SettingManager.GetResolutionDisplayNames();
                    int currentResIdx = SettingManager.GetResolutionIndex(SettingManager.ResolutionWidth, SettingManager.ResolutionHeight);
                    Vector2Int defaultRes = SettingManager.GetDefaultResolution();
                    int defaultResIdx = SettingManager.GetResolutionIndex(defaultRes.x, defaultRes.y);
                    resolutionRow.Configure(resLabels, currentResIdx, defaultResIdx, false);
                }
            }

            masterVolumeRow?.Configure(0f, 100f, SettingManager.MasterVolume, SettingManager.DefaultMasterVolume, true);
            bgmVolumeRow?.Configure(0f, 100f, SettingManager.BgmVolume, SettingManager.DefaultBgmVolume, true);
            sfxVolumeRow?.Configure(0f, 100f, SettingManager.SfxVolume, SettingManager.DefaultSfxVolume, true);

            _suppressPreview = false;
            RefreshActionButtonsState();
        }

        private void HandleLanguageChanged()
        {
            RefreshLocalizedRowLabels();
        }

        private static string[] GetScreenModeDisplayNames()
        {
            return new[]
            {
                ResolveLocalized("UI_SETTING_SCREEN_MODE_FULLSCREEN", "전체 화면"),
                ResolveLocalized("UI_SETTING_SCREEN_MODE_WINDOWED", "창 모드")
            };
        }

        private void RefreshLocalizedRowLabels()
        {
            string onLabel = ResolveLocalized("UI_SETTING_CHECK_ON", "사용");
            string offLabel = ResolveLocalized("UI_SETTING_CHECK_OFF", "사용 안 함");
            autoSkillOnEmptyAmmoRow?.SetLabels(onLabel, offLabel);
            autoSwitchOnDeathRow?.SetLabels(onLabel, offLabel);

            if (SettingManager.SupportsDisplaySettings && screenModeRow != null)
            {
                screenModeRow.SetOptionLabels(GetScreenModeDisplayNames());
            }
        }

        private void HandleRowValueChanged(SettingRow row)
        {
            RefreshActionButtonsState();
        }

        private void HandleSoundRowValueChanged(SettingRow row)
        {
            if (!_suppressPreview)
            {
                PreviewCurrentSoundSliders();
            }

            RefreshActionButtonsState();
        }

        private void PreviewCurrentSoundSliders()
        {
            int master = masterVolumeRow != null ? masterVolumeRow.IntValue : SettingManager.MasterVolume;
            int bgm = bgmVolumeRow != null ? bgmVolumeRow.IntValue : SettingManager.BgmVolume;
            int sfx = sfxVolumeRow != null ? sfxVolumeRow.IntValue : SettingManager.SfxVolume;
            SettingManager.PreviewSoundVolumes(master, bgm, sfx);
        }

        public bool HasPendingChanges()
        {
            return (languageRow != null && languageRow.IsDirty)
                || (ultimatePlaybackRow != null && ultimatePlaybackRow.IsDirty)
                || (autoSkillOnEmptyAmmoRow != null && autoSkillOnEmptyAmmoRow.IsDirty)
                || (autoSwitchOnDeathRow != null && autoSwitchOnDeathRow.IsDirty)
                || (SettingManager.SupportsDisplaySettings && ((screenModeRow != null && screenModeRow.IsDirty) || (resolutionRow != null && resolutionRow.IsDirty)))
                || (masterVolumeRow != null && masterVolumeRow.IsDirty)
                || (bgmVolumeRow != null && bgmVolumeRow.IsDirty)
                || (sfxVolumeRow != null && sfxVolumeRow.IsDirty);
        }

        public void OnClickResetDefault()
        {
            if (_currentTab == SettingTab.Account)
            {
                return;
            }

            if (_currentTab == SettingTab.Gameplay)
            {
                if (languageRow != null)
                {
                    languageRow.ResetToDefault();
                }

                ultimatePlaybackRow?.ResetToDefault();
                autoSkillOnEmptyAmmoRow?.ResetToDefault();
                autoSwitchOnDeathRow?.ResetToDefault();

                if (SettingManager.SupportsDisplaySettings)
                {
                    screenModeRow?.ResetToDefault();
                    resolutionRow?.ResetToDefault();
                }
            }
            else
            {
                masterVolumeRow?.ResetToDefault();
                bgmVolumeRow?.ResetToDefault();
                sfxVolumeRow?.ResetToDefault();
                PreviewCurrentSoundSliders();
            }

            RefreshActionButtonsState();
        }

        public void OnClickApply()
        {
            if (languageRow != null && languageRow.IsDirty)
            {
                LanguageCode selectedLang = SettingManager.GetLanguageByIndex(languageRow.SelectedIndex);
                SettingManager.SetLanguage(selectedLang, true);
                languageRow.Apply();
            }

            if (ultimatePlaybackRow != null && ultimatePlaybackRow.IsDirty)
            {
                SettingManager.SetUltimatePlayback((UltimatePlaybackMode)ultimatePlaybackRow.SelectedIndex, true);
                ultimatePlaybackRow.Apply();
            }

            if (autoSkillOnEmptyAmmoRow != null && autoSkillOnEmptyAmmoRow.IsDirty)
            {
                SettingManager.SetAutoSkillOnEmptyAmmo(autoSkillOnEmptyAmmoRow.IsChecked, true);
                autoSkillOnEmptyAmmoRow.Apply();
            }

            if (autoSwitchOnDeathRow != null && autoSwitchOnDeathRow.IsDirty)
            {
                SettingManager.SetAutoSwitchOnDeath(autoSwitchOnDeathRow.IsChecked, true);
                autoSwitchOnDeathRow.Apply();
            }

            bool displayDirty = SettingManager.SupportsDisplaySettings
                && ((screenModeRow != null && screenModeRow.IsDirty)
                    || (resolutionRow != null && resolutionRow.IsDirty));
            if (displayDirty)
            {
                DisplayScreenMode selectedMode = screenModeRow != null
                    ? (DisplayScreenMode)screenModeRow.SelectedIndex
                    : SettingManager.ScreenMode;
                Vector2Int selectedRes = resolutionRow != null
                    ? SettingManager.GetResolutionByIndex(resolutionRow.SelectedIndex)
                    : new Vector2Int(SettingManager.ResolutionWidth, SettingManager.ResolutionHeight);
                SettingManager.SetDisplaySettings(selectedMode, selectedRes.x, selectedRes.y, true);
                screenModeRow?.Apply();
                resolutionRow?.Apply();
            }

            bool soundDirty = (masterVolumeRow != null && masterVolumeRow.IsDirty)
                || (bgmVolumeRow != null && bgmVolumeRow.IsDirty)
                || (sfxVolumeRow != null && sfxVolumeRow.IsDirty);
            if (soundDirty)
            {
                int master = masterVolumeRow != null ? masterVolumeRow.IntValue : SettingManager.MasterVolume;
                int bgm = bgmVolumeRow != null ? bgmVolumeRow.IntValue : SettingManager.BgmVolume;
                int sfx = sfxVolumeRow != null ? sfxVolumeRow.IntValue : SettingManager.SfxVolume;
                SettingManager.SetSoundVolumes(master, bgm, sfx, true);
                masterVolumeRow?.Apply();
                bgmVolumeRow?.Apply();
                sfxVolumeRow?.Apply();
            }

            RefreshActionButtonsState();
        }

        public void OnClickBack()
        {
            if (OutGameUIManager.Instance != null)
            {
                OutGameUIManager.Instance.GoBack();
            }
        }

        public bool TryConfirmDiscardChanges(System.Action onDiscardAndLeave)
        {
            if (!HasPendingChanges()) return false;
            if (OutGameUIManager.Instance == null) return false;

            string header = ResolveLocalized("UI_SETTING_UNSAVED_LEAVE_TITLE", "적용하지 않은 변경사항이 있습니다.");
            string question = ResolveLocalized("UI_SETTING_UNSAVED_LEAVE_DESC", "변경된 내용을 적용하지 않고 설정 화면을 나가시겠습니까?");
            string confirmLabel = ResolveLocalized("UI_SETTING_UNSAVED_LEAVE_CONFIRM", "나가기");

            OutGameUIManager.Instance.ShowDefaultConfirmPopup(
                question,
                () =>
                {
                    SyncFromManager();
                    SettingManager.ApplySavedSoundVolumes();
                    onDiscardAndLeave?.Invoke();
                },
                description: header,
                confirmLabel: confirmLabel,
                cancelLabel: "취소");
            return true;
        }

        public void OnClickDeleteAccount()
        {
            if (OutGameUIManager.Instance == null)
            {
                Debug.LogWarning("[SettingPanel] OutGameUIManager 인스턴스를 찾을 수 없습니다.");
                return;
            }

            string message = ResolveLocalized("UI_SETTING_DELETE_ACCOUNT_CONFIRM_TITLE", "정말 삭제하시겠습니까?");
            string description = ResolveLocalized("UI_SETTING_DELETE_ACCOUNT_CONFIRM_DESC", "현재 기기의 게스트 ID가 초기화되고 로그인 화면으로 이동합니다.");
            string confirmLabel = ResolveLocalized("UI_SETTING_BTN_DELETE_ACCOUNT", "계정 삭제");

            OutGameUIManager.Instance.ShowDefaultConfirmPopup(
                message,
                ExecuteDeleteGuestAccount,
                description: description,
                confirmLabel: confirmLabel,
                cancelLabel: "취소");
        }

        private static void ExecuteDeleteGuestAccount()
        {
            if (NetworkAuthManager.Instance != null)
            {
                NetworkAuthManager.Instance.ResetGuestAccount();
            }
            else
            {
                PlayerPrefs.DeleteKey("Guest_DeviceId");
                PlayerPrefs.Save();
            }

            SceneManager.LoadScene("LoginScene");
        }

        private static string ResolveLocalized(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }

        private void RefreshActionButtonsState()
        {
            bool isDirty = HasPendingChanges();

            if (applyButton != null)
            {
                applyButton.interactable = isDirty;
            }

            if (applyButtonImage != null)
            {
                applyButtonImage.FillColor = isDirty ? ApplyActiveFillColor : ApplyIdleFillColor;
                applyButtonImage.StrokeColor = isDirty ? ApplyActiveStrokeColor : ApplyIdleStrokeColor;
                applyButtonImage.SetAllDirty();
            }

            if (applyButtonText != null)
            {
                applyButtonText.color = isDirty ? ApplyActiveTextColor : ApplyIdleTextColor;
            }
        }
    }
}
