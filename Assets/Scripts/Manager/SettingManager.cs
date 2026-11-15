using System;
using System.Collections.Generic;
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

        public const LanguageCode DefaultLanguage = LanguageCode.KO;
        public const int DefaultMasterVolume = 100;
        public const int DefaultBgmVolume = 100;
        public const int DefaultSfxVolume = 100;
        public const UltimatePlaybackMode DefaultUltimatePlayback = UltimatePlaybackMode.EveryTime;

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

        public static event Action OnSettingsChanged;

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

        public static void ResetToDefaults(bool saveImmediately = true)
        {
            EnsureInitialized();
            _language = DefaultLanguage;
            _masterVolume = DefaultMasterVolume;
            _bgmVolume = DefaultBgmVolume;
            _sfxVolume = DefaultSfxVolume;
            _ultimatePlayback = DefaultUltimatePlayback;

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
        }

        public static void SaveToDevice()
        {
            // TODO: 추후 계정 연동 기능 추가 시 서버에 설정 변경 사항 업로드 처리 필요함
            PlayerPrefs.SetInt(LanguagePrefKey, (int)_language);
            PlayerPrefs.SetInt(MasterVolumePrefKey, _masterVolume);
            PlayerPrefs.SetInt(BgmVolumePrefKey, _bgmVolume);
            PlayerPrefs.SetInt(SfxVolumePrefKey, _sfxVolume);
            PlayerPrefs.SetInt(UltimatePlaybackPrefKey, (int)_ultimatePlayback);
            PlayerPrefs.Save();
        }

        private static void ApplyToSystems()
        {
            if (LocalizationManager.CurrentLanguage != _language)
            {
                LocalizationManager.SetLanguage(_language);
            }
            ApplySoundVolumesInternal(_masterVolume, _bgmVolume, _sfxVolume);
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