using System;
using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.UI
{
    /// <summary>
    /// Stores worldbuilding lore entries and illustration paths shown on LoadingScene.
    /// </summary>
    [CreateAssetMenu(fileName = "LoadingLoreCatalog", menuName = "Scavenger/UI/Loading Lore Catalog")]
    public class LoadingLoreCatalog : ScriptableObject
    {
        public const string DefaultResourcePath = "Data/LoadingLoreCatalog";

        [Serializable]
        public class Entry
        {
            public string title;
            [TextArea(2, 4)] public string description;
            [Tooltip("Resources 기준 경로 (예: Illustration/lobby_image_char001). 비워두면 기본 일러스트 중 랜덤 표시")]
            public string illustrationResourcePath;
            [Tooltip("선택 사항: Localization 키를 지정하면 데이터 로드 후 원문 대신 번역 텍스트를 사용합니다.")]
            public string titleLocalizationKey;
            public string descriptionLocalizationKey;

            public string GetDisplayTitle() => ResolveText(titleLocalizationKey, title);
            public string GetDisplayDescription() => ResolveText(descriptionLocalizationKey, description);

            private static string ResolveText(string localizationKey, string fallback)
            {
                if (!string.IsNullOrEmpty(localizationKey)
                    && DataManager.Instance != null
                    && DataManager.Instance.IsDataLoaded)
                {
                    string localized = LocalizationManager.Get(localizationKey);
                    if (!string.IsNullOrEmpty(localized) && !string.Equals(localized, localizationKey, StringComparison.Ordinal))
                        return localized;
                }
                return fallback ?? string.Empty;
            }
        }

        public List<Entry> entries = new List<Entry>();

        public Entry PickEntry(ref int lastIndex)
        {
            if (entries == null || entries.Count == 0)
                return null;

            if (entries.Count == 1)
            {
                lastIndex = 0;
                return entries[0];
            }

            int idx = UnityEngine.Random.Range(0, entries.Count);
            if (idx == lastIndex)
                idx = (idx + UnityEngine.Random.Range(1, entries.Count)) % entries.Count;

            lastIndex = idx;
            return entries[idx];
        }
    }
}
