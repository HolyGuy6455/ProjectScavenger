using System.Collections;
using Scavenger.Manager;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 인게임 일시정지 화면의 '환경 설정' 탭을 담당합니다.
    /// 사운드와 게임플레이 설정을 즉시 반영하며 언어 변경과 계정 삭제는 제외합니다.
    /// </summary>
    public class IngamePauseSettingsPanel : MonoBehaviour
    {
        [Header("Setting Rows - Sound")]
        [SerializeField] private SettingRowSlider masterVolumeRow;
        [SerializeField] private SettingRowSlider bgmVolumeRow;
        [SerializeField] private SettingRowSlider sfxVolumeRow;

        [Header("Setting Rows - Gameplay")]
        [SerializeField] private SettingRowRadioButton ultimatePlaybackRow;
        [SerializeField] private SettingRowCheckBox autoSkillOnEmptyAmmoRow;
        [SerializeField] private SettingRowCheckBox autoSwitchOnDeathRow;

        [Header("Actions")]
        [SerializeField] private Button resetDefaultButton;

        private bool _listenersBound;
        private bool _suppressNotify;
        private bool _hasUnsavedPrefs;

        private Coroutine _deferredRefreshCoroutine;

        private void Awake()
        {
            BindListeners();
        }

        private void OnEnable()
        {
            BindListeners();
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
            SettingManager.OnSettingsChanged -= HandleSettingsChanged;
            SettingManager.OnSettingsChanged += HandleSettingsChanged;
            SyncFromManager();

            if (isActiveAndEnabled && gameObject.activeInHierarchy)
            {
                if (_deferredRefreshCoroutine != null)
                {
                    StopCoroutine(_deferredRefreshCoroutine);
                }
                _deferredRefreshCoroutine = StartCoroutine(RefreshSliderVisualsNextFrame());
            }
        }

        private void OnDisable()
        {
            if (_deferredRefreshCoroutine != null)
            {
                StopCoroutine(_deferredRefreshCoroutine);
                _deferredRefreshCoroutine = null;
            }
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            SettingManager.OnSettingsChanged -= HandleSettingsChanged;
            FlushPendingSaves();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                FlushPendingSaves();
            }
        }

        private void OnDestroy()
        {
            FlushPendingSaves();
            if (masterVolumeRow != null) masterVolumeRow.OnValueChanged -= HandleSoundRowChanged;
            if (bgmVolumeRow != null) bgmVolumeRow.OnValueChanged -= HandleSoundRowChanged;
            if (sfxVolumeRow != null) sfxVolumeRow.OnValueChanged -= HandleSoundRowChanged;
            if (ultimatePlaybackRow != null) ultimatePlaybackRow.OnValueChanged -= HandleUltimateChanged;
            if (autoSkillOnEmptyAmmoRow != null) autoSkillOnEmptyAmmoRow.OnValueChanged -= HandleAutoSkillChanged;
            if (autoSwitchOnDeathRow != null) autoSwitchOnDeathRow.OnValueChanged -= HandleAutoSwitchChanged;
            if (resetDefaultButton != null) resetDefaultButton.onClick.RemoveListener(OnClickResetDefault);
        }

        private void BindListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            BindRow(masterVolumeRow, HandleSoundRowChanged);
            BindRow(bgmVolumeRow, HandleSoundRowChanged);
            BindRow(sfxVolumeRow, HandleSoundRowChanged);
            BindRow(ultimatePlaybackRow, HandleUltimateChanged);
            BindRow(autoSkillOnEmptyAmmoRow, HandleAutoSkillChanged);
            BindRow(autoSwitchOnDeathRow, HandleAutoSwitchChanged);

            if (resetDefaultButton != null)
            {
                resetDefaultButton.onClick.RemoveListener(OnClickResetDefault);
                resetDefaultButton.onClick.AddListener(OnClickResetDefault);
            }
        }

        private static void BindRow(SettingRow row, System.Action<SettingRow> handler)
        {
            if (row == null) return;
            row.OnValueChanged -= handler;
            row.OnValueChanged += handler;
        }

        public void SyncFromManager()
        {
            SettingManager.EnsureInitialized();
            _suppressNotify = true;

            masterVolumeRow?.Configure(0f, 100f, SettingManager.MasterVolume, SettingManager.DefaultMasterVolume, true);
            bgmVolumeRow?.Configure(0f, 100f, SettingManager.BgmVolume, SettingManager.DefaultBgmVolume, true);
            sfxVolumeRow?.Configure(0f, 100f, SettingManager.SfxVolume, SettingManager.DefaultSfxVolume, true);

            ultimatePlaybackRow?.Configure(null, (int)SettingManager.UltimatePlayback, (int)SettingManager.DefaultUltimatePlayback);

            string onLabel = ResolveLocalized("UI_SETTING_CHECK_ON", "사용");
            string offLabel = ResolveLocalized("UI_SETTING_CHECK_OFF", "사용 안 함");
            autoSkillOnEmptyAmmoRow?.Configure(SettingManager.AutoSkillOnEmptyAmmo, SettingManager.DefaultAutoSkillOnEmptyAmmo, onLabel, offLabel);
            autoSwitchOnDeathRow?.Configure(SettingManager.AutoSwitchOnDeath, SettingManager.DefaultAutoSwitchOnDeath, onLabel, offLabel);

            _suppressNotify = false;
            Canvas.ForceUpdateCanvases();
            RefreshSliderVisuals();
        }

        private IEnumerator RefreshSliderVisualsNextFrame()
        {
            yield return null;
            _deferredRefreshCoroutine = null;
            RefreshSliderVisuals();
        }

        private void RefreshSliderVisuals()
        {
            masterVolumeRow?.RefreshVisualState();
            bgmVolumeRow?.RefreshVisualState();
            sfxVolumeRow?.RefreshVisualState();
        }

        private void HandleSoundRowChanged(SettingRow row)
        {
            if (_suppressNotify) return;

            int master = masterVolumeRow != null ? masterVolumeRow.IntValue : SettingManager.MasterVolume;
            int bgm = bgmVolumeRow != null ? bgmVolumeRow.IntValue : SettingManager.BgmVolume;
            int sfx = sfxVolumeRow != null ? sfxVolumeRow.IntValue : SettingManager.SfxVolume;

            _suppressNotify = true;
            SettingManager.SetSoundVolumes(master, bgm, sfx, saveImmediately: false);
            masterVolumeRow?.Apply();
            bgmVolumeRow?.Apply();
            sfxVolumeRow?.Apply();
            _hasUnsavedPrefs = true;
            _suppressNotify = false;
        }

        private void HandleUltimateChanged(SettingRow row)
        {
            if (_suppressNotify || ultimatePlaybackRow == null) return;

            _suppressNotify = true;
            SettingManager.SetUltimatePlayback((UltimatePlaybackMode)ultimatePlaybackRow.SelectedIndex, true);
            ultimatePlaybackRow.Apply();
            _hasUnsavedPrefs = false;
            _suppressNotify = false;
        }

        private void HandleAutoSkillChanged(SettingRow row)
        {
            if (_suppressNotify || autoSkillOnEmptyAmmoRow == null) return;

            _suppressNotify = true;
            SettingManager.SetAutoSkillOnEmptyAmmo(autoSkillOnEmptyAmmoRow.IsChecked, true);
            autoSkillOnEmptyAmmoRow.Apply();
            _hasUnsavedPrefs = false;
            _suppressNotify = false;
        }

        private void HandleAutoSwitchChanged(SettingRow row)
        {
            if (_suppressNotify || autoSwitchOnDeathRow == null) return;

            _suppressNotify = true;
            SettingManager.SetAutoSwitchOnDeath(autoSwitchOnDeathRow.IsChecked, true);
            autoSwitchOnDeathRow.Apply();
            _hasUnsavedPrefs = false;
            _suppressNotify = false;
        }

        public void OnClickResetDefault()
        {
            _suppressNotify = true;
            // 언어 설정은 인게임에서 다루지 않으므로 사운드와 게임플레이 설정만 기본값으로 복원합니다.
            SettingManager.SetSoundVolumes(
                SettingManager.DefaultMasterVolume,
                SettingManager.DefaultBgmVolume,
                SettingManager.DefaultSfxVolume,
                saveImmediately: false);
            SettingManager.SetUltimatePlayback(SettingManager.DefaultUltimatePlayback, saveImmediately: false);
            SettingManager.SetAutoSkillOnEmptyAmmo(SettingManager.DefaultAutoSkillOnEmptyAmmo, saveImmediately: false);
            SettingManager.SetAutoSwitchOnDeath(SettingManager.DefaultAutoSwitchOnDeath, saveImmediately: false);
            SettingManager.SaveToDevice();
            _hasUnsavedPrefs = false;
            _suppressNotify = false;

            SyncFromManager();
        }

        private void HandleSettingsChanged()
        {
            if (!_suppressNotify)
            {
                SyncFromManager();
            }
        }

        private void HandleLanguageChanged()
        {
            string onLabel = ResolveLocalized("UI_SETTING_CHECK_ON", "사용");
            string offLabel = ResolveLocalized("UI_SETTING_CHECK_OFF", "사용 안 함");
            autoSkillOnEmptyAmmoRow?.SetLabels(onLabel, offLabel);
            autoSwitchOnDeathRow?.SetLabels(onLabel, offLabel);
        }

        private void FlushPendingSaves()
        {
            if (!_hasUnsavedPrefs) return;
            _hasUnsavedPrefs = false;
            SettingManager.SaveToDevice();
        }

        private static string ResolveLocalized(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }
    }
}
