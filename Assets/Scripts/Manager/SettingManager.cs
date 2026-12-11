using System;
using System.Collections.Generic;
using System.Globalization;
using Scavenger.Audio;
using UnityEngine;

namespace Scavenger.Manager
{
    public enum UltimatePlaybackMode
    {
        EveryTime = 0,
        OncePerDay = 1,
        Off = 2
    }

    public enum DisplayScreenMode
    {
        FullScreen = 0,
        Windowed = 1
    }

    /// <summary>
    /// 게임 전역 설정(언어, 사운드 등)을 관리하는 매니저 클래스입니다.
    /// SettingPanel이 열리지 않은 상태에서도 게임 시작 즉시 기존 설정을 불러와 유지 및 적용합니다.
    /// </summary>
    public static class SettingManager
    {
        // TODO: 추후 계정 연동(서버 업로드/동기화) 기능 추가 필요함.
        // 현재는 플레이어 기기 귀속(PlayerPrefs) 기반으로 설정을 읽고 저장합니다.

        private const string LanguagePrefKey = "Scavenger_Language";
        private const string MasterVolumePrefKey = "Scavenger_MasterVolume";
        private const string BgmVolumePrefKey = "Scavenger_BgmVolume";
        private const string SfxVolumePrefKey = "Scavenger_SfxVolume";
        private const string UltimatePlaybackPrefKey = "Scavenger_UltimatePlayback";
        private const string UltimatePlayedDatesPrefKey = "Scavenger_UltimatePlayedDates";
        private const string AutoSkillOnEmptyAmmoPrefKey = "Scavenger_AutoSkillOnEmptyAmmo";
        private const string AutoSwitchOnDeathPrefKey = "Scavenger_AutoSwitchOnDeath";
        private const string ScreenModePrefKey = "Scavenger_ScreenMode";
        private const string ResolutionWidthPrefKey = "Scavenger_ResolutionWidth";
        private const string ResolutionHeightPrefKey = "Scavenger_ResolutionHeight";

        public const LanguageCode DefaultLanguage = LanguageCode.KO;
        public const int DefaultMasterVolume = 100;
        public const int DefaultBgmVolume = 100;
        public const int DefaultSfxVolume = 100;
        public const UltimatePlaybackMode DefaultUltimatePlayback = UltimatePlaybackMode.EveryTime;
        public const bool DefaultAutoSkillOnEmptyAmmo = true;
        public const bool DefaultAutoSwitchOnDeath = true;
        public const DisplayScreenMode DefaultScreenMode = DisplayScreenMode.FullScreen;
        public const int DefaultResetUtcOffsetHours = 9;
        public const int DefaultDailyResetHour = 5;

        private static readonly Vector2Int[] ResolutionPresets16By9 =
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440),
            new Vector2Int(3840, 2160)
        };

        private static readonly LanguageCode[] SupportedLanguages =
        {
            LanguageCode.KO,
            LanguageCode.EN,
            LanguageCode.JA
        };

        private static readonly string[] LanguageDisplayNames =
        {
            "한국어",
            "English",
            "日本語"
        };

        private static bool _initialized;
        private static LanguageCode _language = DefaultLanguage;
        private static int _masterVolume = DefaultMasterVolume;
        private static int _bgmVolume = DefaultBgmVolume;
        private static int _sfxVolume = DefaultSfxVolume;
        private static UltimatePlaybackMode _ultimatePlayback = DefaultUltimatePlayback;
        private static bool _autoSkillOnEmptyAmmo = DefaultAutoSkillOnEmptyAmmo;
        private static bool _autoSwitchOnDeath = DefaultAutoSwitchOnDeath;
        private static DisplayScreenMode _screenMode = DefaultScreenMode;
        private static int _resolutionWidth = 1920;
        private static int _resolutionHeight = 1080;
        private static int _resetUtcOffsetHours = DefaultResetUtcOffsetHours;
        private static int _dailyResetHour = DefaultDailyResetHour;
        private static readonly Dictionary<int, string> _ultimatePlayedDates = new Dictionary<int, string>();

        public static event Action OnSettingsChanged;

        public static bool SupportsDisplaySettings
        {
            get
            {
#if UNITY_STANDALONE || UNITY_EDITOR
                return !Application.isMobilePlatform;
#else
                return false;
#endif
            }
        }

        public static DisplayScreenMode ScreenMode
        {
            get
            {
                EnsureInitialized();
                return _screenMode;
            }
        }

        public static int ResolutionWidth
        {
            get
            {
                EnsureInitialized();
                return _resolutionWidth;
            }
        }

        public static int ResolutionHeight
        {
            get
            {
                EnsureInitialized();
                return _resolutionHeight;
            }
        }

        public static LanguageCode Language
        {
            get
            {
                EnsureInitialized();
                return _language;
            }
        }

        public static int MasterVolume
        {
            get
            {
                EnsureInitialized();
                return _masterVolume;
            }
        }

        public static int BgmVolume
        {
            get
            {
                EnsureInitialized();
                return _bgmVolume;
            }
        }

        public static int SfxVolume
        {
            get
            {
                EnsureInitialized();
                return _sfxVolume;
            }
        }

        public static UltimatePlaybackMode UltimatePlayback
        {
            get
            {
                EnsureInitialized();
                return _ultimatePlayback;
            }
        }

        public static bool AutoSkillOnEmptyAmmo
        {
            get
            {
                EnsureInitialized();
                return _autoSkillOnEmptyAmmo;
            }
        }

        public static bool AutoSwitchOnDeath
        {
            get
            {
                EnsureInitialized();
                return _autoSwitchOnDeath;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnLoad()
        {
            _initialized = false;
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            LoadFromDevice();
            ApplyToSystems();
        }

        public static IList<string> GetLanguageDisplayNames()
        {
            return LanguageDisplayNames;
        }

        public static int GetLanguageIndex(LanguageCode language)
        {
            for (int i = 0; i < SupportedLanguages.Length; i++)
            {
                if (SupportedLanguages[i] == language)
                {
                    return i;
                }
            }
            return 0;
        }

        public static LanguageCode GetLanguageByIndex(int index)
        {
            if (index < 0 || index >= SupportedLanguages.Length)
            {
                return DefaultLanguage;
            }
            return SupportedLanguages[index];
        }

        public static void SetLanguage(LanguageCode language, bool saveImmediately = true)
        {
            EnsureInitialized();
            _language = language;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            ApplyToSystems();
            OnSettingsChanged?.Invoke();
        }

        public static void SetSoundVolumes(int master, int bgm, int sfx, bool saveImmediately = true)
        {
            EnsureInitialized();
            _masterVolume = Mathf.Clamp(master, 0, 100);
            _bgmVolume = Mathf.Clamp(bgm, 0, 100);
            _sfxVolume = Mathf.Clamp(sfx, 0, 100);

            if (saveImmediately)
            {
                SaveToDevice();
            }

            ApplySavedSoundVolumes();
            OnSettingsChanged?.Invoke();
        }

        public static void PreviewSoundVolumes(int master, int bgm, int sfx)
        {
            ApplySoundVolumesInternal(
                Mathf.Clamp(master, 0, 100),
                Mathf.Clamp(bgm, 0, 100),
                Mathf.Clamp(sfx, 0, 100));
        }

        public static void ApplySavedSoundVolumes()
        {
            EnsureInitialized();
            ApplySoundVolumesInternal(_masterVolume, _bgmVolume, _sfxVolume);
        }

        public static void SetUltimatePlayback(UltimatePlaybackMode mode, bool saveImmediately = true)
        {
            EnsureInitialized();
            if (!Enum.IsDefined(typeof(UltimatePlaybackMode), mode))
            {
                mode = DefaultUltimatePlayback;
            }

            _ultimatePlayback = mode;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            OnSettingsChanged?.Invoke();
        }

        public static void SetAutoSkillOnEmptyAmmo(bool enabled, bool saveImmediately = true)
        {
            EnsureInitialized();
            _autoSkillOnEmptyAmmo = enabled;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            OnSettingsChanged?.Invoke();
        }

        public static void SetAutoSwitchOnDeath(bool enabled, bool saveImmediately = true)
        {
            EnsureInitialized();
            _autoSwitchOnDeath = enabled;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            OnSettingsChanged?.Invoke();
        }

        private static Vector2Int GetMonitorMaxResolution()
        {
            int maxW = 0;
            int maxH = 0;

            Resolution[] resolutions = Screen.resolutions;
            if (resolutions != null)
            {
                for (int i = 0; i < resolutions.Length; i++)
                {
                    if (resolutions[i].width > maxW) maxW = resolutions[i].width;
                    if (resolutions[i].height > maxH) maxH = resolutions[i].height;
                }
            }

            if (Display.main != null)
            {
                if (Display.main.systemWidth > maxW) maxW = Display.main.systemWidth;
                if (Display.main.systemHeight > maxH) maxH = Display.main.systemHeight;
            }

            Resolution current = Screen.currentResolution;
            if (current.width > maxW) maxW = current.width;
            if (current.height > maxH) maxH = current.height;

            if (maxW <= 0 || maxH <= 0)
            {
                return new Vector2Int(1920, 1080);
            }

            return new Vector2Int(maxW, maxH);
        }

        public static List<Vector2Int> GetAvailableResolutions()
        {
            Vector2Int maxRes = GetMonitorMaxResolution();
            var list = new List<Vector2Int>(ResolutionPresets16By9.Length);
            for (int i = 0; i < ResolutionPresets16By9.Length; i++)
            {
                Vector2Int preset = ResolutionPresets16By9[i];
                if (preset.x <= maxRes.x && preset.y <= maxRes.y)
                {
                    list.Add(preset);
                }
            }

            if (list.Count == 0)
            {
                list.Add(maxRes);
            }

            return list;
        }

        public static List<string> GetResolutionDisplayNames()
        {
            List<Vector2Int> resolutions = GetAvailableResolutions();
            var names = new List<string>(resolutions.Count);
            for (int i = 0; i < resolutions.Count; i++)
            {
                Vector2Int res = resolutions[i];
                names.Add($"{res.x} x {res.y}");
            }
            return names;
        }

        public static Vector2Int GetDefaultResolution()
        {
            List<Vector2Int> resolutions = GetAvailableResolutions();
            return resolutions[resolutions.Count - 1];
        }

        public static int GetResolutionIndex(int width, int height)
        {
            List<Vector2Int> resolutions = GetAvailableResolutions();
            for (int i = 0; i < resolutions.Count; i++)
            {
                if (resolutions[i].x == width && resolutions[i].y == height)
                {
                    return i;
                }
            }

            int bestIndex = 0;
            int bestDist = int.MaxValue;
            for (int i = 0; i < resolutions.Count; i++)
            {
                int dist = Mathf.Abs(resolutions[i].x - width) + Mathf.Abs(resolutions[i].y - height);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        public static Vector2Int GetResolutionByIndex(int index)
        {
            List<Vector2Int> resolutions = GetAvailableResolutions();
            if (resolutions.Count == 0)
            {
                return GetDefaultResolution();
            }

            int clamped = Mathf.Clamp(index, 0, resolutions.Count - 1);
            return resolutions[clamped];
        }

        public static void SetDisplaySettings(DisplayScreenMode mode, int width, int height, bool saveImmediately = true)
        {
            EnsureInitialized();
            if (!Enum.IsDefined(typeof(DisplayScreenMode), mode))
            {
                mode = DefaultScreenMode;
            }

            Vector2Int snapped = GetResolutionByIndex(GetResolutionIndex(width, height));
            _screenMode = mode;
            _resolutionWidth = snapped.x;
            _resolutionHeight = snapped.y;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            ApplyDisplaySettingsInternal();
            OnSettingsChanged?.Invoke();
        }

        /// <summary>서버 시간 기준 일일 초기화 타임존 오프셋(UTC 기준)과 초기화 시각(0~23)을 설정합니다.</summary>
        public static void ConfigureDailyReset(int utcOffsetHours, int dailyResetHour)
        {
            EnsureInitialized();
            _resetUtcOffsetHours = Mathf.Clamp(utcOffsetHours, -14, 14);
            _dailyResetHour = Mathf.Clamp(dailyResetHour, 0, 23);
            PruneStaleUltimatePlayedDates(GetCurrentGameDateKey());
        }

        /// <summary>일일 초기화 시각(기본 KST 오전 5시)을 반영한 현재 게임 날짜 키(yyyy-MM-dd)를 반환합니다.</summary>
        public static string GetCurrentGameDateKey()
        {
            DateTimeOffset gameNow = DateTimeOffset.UtcNow
                .ToOffset(TimeSpan.FromHours(_resetUtcOffsetHours))
                .AddHours(-_dailyResetHour);
            return gameNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>현재 설정과 캐릭터별 오늘 시청 이력을 기준으로 궁극기 클로즈업 연출 카메라를 재생해야 하는지 반환합니다.</summary>
        public static bool ShouldPlayUltimateCamera(int charId)
        {
            EnsureInitialized();
            switch (_ultimatePlayback)
            {
                case UltimatePlaybackMode.EveryTime:
                    return true;
                case UltimatePlaybackMode.Off:
                    return false;
                case UltimatePlaybackMode.OncePerDay:
                    if (charId <= 0) return true;
                    string todayKey = GetCurrentGameDateKey();
                    return !_ultimatePlayedDates.TryGetValue(charId, out string recordedDate) || recordedDate != todayKey;
                default:
                    return true;
            }
        }

        /// <summary>지정한 캐릭터가 오늘 궁극기 클로즈업 연출을 시청했음을 기기에 기록합니다.</summary>
        public static void MarkUltimateCameraPlayedToday(int charId)
        {
            EnsureInitialized();
            if (charId <= 0) return;

            string todayKey = GetCurrentGameDateKey();
            if (_ultimatePlayedDates.TryGetValue(charId, out string recordedDate) && recordedDate == todayKey)
            {
                return;
            }

            PruneStaleUltimatePlayedDates(todayKey);
            _ultimatePlayedDates[charId] = todayKey;
            SaveUltimatePlayedDatesToDevice();
        }

        public static void ResetToDefaults(bool saveImmediately = true)
        {
            EnsureInitialized();
            _language = DefaultLanguage;
            _masterVolume = DefaultMasterVolume;
            _bgmVolume = DefaultBgmVolume;
            _sfxVolume = DefaultSfxVolume;
            _ultimatePlayback = DefaultUltimatePlayback;
            _autoSkillOnEmptyAmmo = DefaultAutoSkillOnEmptyAmmo;
            _autoSwitchOnDeath = DefaultAutoSwitchOnDeath;
            _screenMode = DefaultScreenMode;
            Vector2Int defRes = GetDefaultResolution();
            _resolutionWidth = defRes.x;
            _resolutionHeight = defRes.y;

            if (saveImmediately)
            {
                SaveToDevice();
            }

            ApplyToSystems();
            OnSettingsChanged?.Invoke();
        }

        public static void LoadFromDevice()
        {
            // TODO: 추후 계정 연동 기능 추가 시 로그인 후 서버 설정값과 동기화 처리 필요함
            int savedLang = PlayerPrefs.GetInt(LanguagePrefKey, (int)DefaultLanguage);
            if (Enum.IsDefined(typeof(LanguageCode), savedLang))
            {
                _language = (LanguageCode)savedLang;
            }
            else
            {
                _language = DefaultLanguage;
            }

            _masterVolume = Mathf.Clamp(PlayerPrefs.GetInt(MasterVolumePrefKey, DefaultMasterVolume), 0, 100);
            _bgmVolume = Mathf.Clamp(PlayerPrefs.GetInt(BgmVolumePrefKey, DefaultBgmVolume), 0, 100);
            _sfxVolume = Mathf.Clamp(PlayerPrefs.GetInt(SfxVolumePrefKey, DefaultSfxVolume), 0, 100);

            int savedUltimate = PlayerPrefs.GetInt(UltimatePlaybackPrefKey, (int)DefaultUltimatePlayback);
            _ultimatePlayback = Enum.IsDefined(typeof(UltimatePlaybackMode), savedUltimate)
                ? (UltimatePlaybackMode)savedUltimate
                : DefaultUltimatePlayback;

            _autoSkillOnEmptyAmmo = PlayerPrefs.GetInt(AutoSkillOnEmptyAmmoPrefKey, DefaultAutoSkillOnEmptyAmmo ? 1 : 0) != 0;
            _autoSwitchOnDeath = PlayerPrefs.GetInt(AutoSwitchOnDeathPrefKey, DefaultAutoSwitchOnDeath ? 1 : 0) != 0;

            int savedScreenMode = PlayerPrefs.GetInt(ScreenModePrefKey, (int)DefaultScreenMode);
            _screenMode = Enum.IsDefined(typeof(DisplayScreenMode), savedScreenMode)
                ? (DisplayScreenMode)savedScreenMode
                : DefaultScreenMode;

            Vector2Int defRes = GetDefaultResolution();
            if (PlayerPrefs.HasKey(ResolutionWidthPrefKey) && PlayerPrefs.HasKey(ResolutionHeightPrefKey))
            {
                int savedW = PlayerPrefs.GetInt(ResolutionWidthPrefKey, defRes.x);
                int savedH = PlayerPrefs.GetInt(ResolutionHeightPrefKey, defRes.y);
                Vector2Int snapped = GetResolutionByIndex(GetResolutionIndex(savedW, savedH));
                _resolutionWidth = snapped.x;
                _resolutionHeight = snapped.y;
            }
            else
            {
                _resolutionWidth = defRes.x;
                _resolutionHeight = defRes.y;
            }

            LoadUltimatePlayedDatesFromDevice();
        }

        public static void SaveToDevice()
        {
            // TODO: 추후 계정 연동 기능 추가 시 서버에 설정 변경 사항 업로드 처리 필요함
            PlayerPrefs.SetInt(LanguagePrefKey, (int)_language);
            PlayerPrefs.SetInt(MasterVolumePrefKey, _masterVolume);
            PlayerPrefs.SetInt(BgmVolumePrefKey, _bgmVolume);
            PlayerPrefs.SetInt(SfxVolumePrefKey, _sfxVolume);
            PlayerPrefs.SetInt(UltimatePlaybackPrefKey, (int)_ultimatePlayback);
            PlayerPrefs.SetInt(AutoSkillOnEmptyAmmoPrefKey, _autoSkillOnEmptyAmmo ? 1 : 0);
            PlayerPrefs.SetInt(AutoSwitchOnDeathPrefKey, _autoSwitchOnDeath ? 1 : 0);
            PlayerPrefs.SetInt(ScreenModePrefKey, (int)_screenMode);
            PlayerPrefs.SetInt(ResolutionWidthPrefKey, _resolutionWidth);
            PlayerPrefs.SetInt(ResolutionHeightPrefKey, _resolutionHeight);
            PlayerPrefs.Save();
        }

        private static void LoadUltimatePlayedDatesFromDevice()
        {
            _ultimatePlayedDates.Clear();
            string raw = PlayerPrefs.GetString(UltimatePlayedDatesPrefKey, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;

            string todayKey = GetCurrentGameDateKey();
            string[] entries = raw.Split(',');
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                int sepIndex = entry.IndexOf(':');
                if (sepIndex <= 0 || sepIndex >= entry.Length - 1) continue;

                string idPart = entry.Substring(0, sepIndex);
                string datePart = entry.Substring(sepIndex + 1);
                if (datePart == todayKey
                    && int.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int charId)
                    && charId > 0)
                {
                    _ultimatePlayedDates[charId] = datePart;
                }
            }
        }

        private static void PruneStaleUltimatePlayedDates(string todayKey)
        {
            if (_ultimatePlayedDates.Count == 0) return;

            List<int> staleKeys = null;
            foreach (var kvp in _ultimatePlayedDates)
            {
                if (kvp.Value == todayKey) continue;
                if (staleKeys == null) staleKeys = new List<int>();
                staleKeys.Add(kvp.Key);
            }

            if (staleKeys == null) return;
            for (int i = 0; i < staleKeys.Count; i++)
            {
                _ultimatePlayedDates.Remove(staleKeys[i]);
            }
        }

        private static void SaveUltimatePlayedDatesToDevice()
        {
            if (_ultimatePlayedDates.Count == 0)
            {
                PlayerPrefs.DeleteKey(UltimatePlayedDatesPrefKey);
                PlayerPrefs.Save();
                return;
            }

            var serializedEntries = new List<string>(_ultimatePlayedDates.Count);
            foreach (var kvp in _ultimatePlayedDates)
            {
                serializedEntries.Add($"{kvp.Key.ToString(CultureInfo.InvariantCulture)}:{kvp.Value}");
            }
            PlayerPrefs.SetString(UltimatePlayedDatesPrefKey, string.Join(",", serializedEntries));
            PlayerPrefs.Save();
        }

        private static void ApplyToSystems()
        {
            if (LocalizationManager.CurrentLanguage != _language)
            {
                LocalizationManager.SetLanguage(_language);
            }
            ApplySoundVolumesInternal(_masterVolume, _bgmVolume, _sfxVolume);
            ApplyDisplaySettingsInternal();
        }

        private static void ApplyDisplaySettingsInternal()
        {
            if (!SupportsDisplaySettings) return;
#if UNITY_STANDALONE && !UNITY_EDITOR
            FullScreenMode unityMode = _screenMode == DisplayScreenMode.Windowed
                ? FullScreenMode.Windowed
                : FullScreenMode.FullScreenWindow;
            Screen.SetResolution(_resolutionWidth, _resolutionHeight, unityMode);
#endif
        }

        private static void ApplySoundVolumesInternal(int master, int bgm, int sfx)
        {
            SoundManager.SetVolume(SoundBus.Master, master / 100f);
            SoundManager.SetVolume(SoundBus.Music, bgm / 100f);
            float sfxNormalized = sfx / 100f;
            SoundManager.SetVolume(SoundBus.SFX, sfxNormalized);
            SoundManager.SetVolume(SoundBus.UI, sfxNormalized);
        }
    }
}