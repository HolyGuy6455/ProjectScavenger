using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Scavenger.UI
{
    public sealed class KeywordEntry
    {
        public string Id { get; }
        public string SpriteName { get; }
        public string ColorHex { get; }
        public string TermKey { get; }
        public string TermFallback { get; }
        public string TitleKey { get; }
        public string TitleFallback { get; }
        public string DescKey { get; }
        public string DescFallback { get; }

        public KeywordEntry(
            string id,
            string spriteName,
            string colorHex,
            string termKey,
            string termFallback,
            string titleKey,
            string titleFallback,
            string descKey,
            string descFallback)
        {
            Id = id;
            SpriteName = spriteName;
            ColorHex = colorHex;
            TermKey = termKey;
            TermFallback = termFallback;
            TitleKey = titleKey;
            TitleFallback = titleFallback;
            DescKey = descKey;
            DescFallback = descFallback;
        }

        public string GetTerm() => KeywordCatalog.ResolveLocalized(TermKey, TermFallback);
        public string GetTitle() => KeywordCatalog.ResolveLocalized(TitleKey, TitleFallback);
        public string GetDescription() => KeywordCatalog.ResolveLocalized(DescKey, DescFallback);
    }

    public static class KeywordCatalog
    {
        private const string SpriteAssetResourcePath = "UI/Keywords/KeywordIconsSpriteAsset";

        private static TMP_SpriteAsset _cachedSpriteAsset;
        private static bool _hasAttemptedLoadSpriteAsset;

        private static readonly KeywordEntry[] AllEntries =
        {
            new KeywordEntry(
                id: "thirst",
                spriteName: "thirst",
                colorHex: "#2B6CB0",
                termKey: "UI_KEYWORD_TERM_THIRST",
                termFallback: "목마름",
                titleKey: "UI_KEYWORD_TITLE_THIRST",
                titleFallback: "목마름",
                descKey: "UI_KEYWORD_DESC_THIRST",
                descFallback: "스킬을 사용할 때 소모되는 자원입니다. 스킬 사용 후 잠시 기다리거나 음료를 마시면 회복할 수 있습니다."),
            new KeywordEntry(
                id: "damage",
                spriteName: "damage",
                colorHex: "#C53030",
                termKey: "UI_KEYWORD_TERM_DAMAGE",
                termFallback: "피해",
                titleKey: "UI_KEYWORD_TITLE_DAMAGE",
                titleFallback: "피해",
                descKey: "UI_KEYWORD_DESC_DAMAGE",
                descFallback: "공격이나 스킬이 적의 체력을 감소시키는 수치입니다."),
            new KeywordEntry(
                id: "shock",
                spriteName: "shock",
                colorHex: "#C05621",
                termKey: "UI_KEYWORD_TERM_SHOCK",
                termFallback: "충격",
                titleKey: "UI_KEYWORD_TITLE_SHOCK",
                titleFallback: "충격",
                descKey: "UI_KEYWORD_DESC_SHOCK",
                descFallback: "적에게 누적되는 충격 게이지입니다. 가득 차면 적이 일시적으로 무력화되어 행동할 수 없게 됩니다.")
        };

        private static readonly Dictionary<string, KeywordEntry> EntriesById = BuildLookup();

        public static IReadOnlyList<KeywordEntry> Entries => AllEntries;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _cachedSpriteAsset = null;
            _hasAttemptedLoadSpriteAsset = false;
        }

        private static Dictionary<string, KeywordEntry> BuildLookup()
        {
            var dict = new Dictionary<string, KeywordEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in AllEntries)
            {
                dict[entry.Id] = entry;
            }
            return dict;
        }

        public static bool TryGetById(string id, out KeywordEntry entry)
        {
            if (string.IsNullOrEmpty(id))
            {
                entry = null;
                return false;
            }
            return EntriesById.TryGetValue(id, out entry);
        }

        public static bool TryResolve(string idOrTerm, out KeywordEntry entry)
        {
            if (string.IsNullOrWhiteSpace(idOrTerm))
            {
                entry = null;
                return false;
            }

            string trimmed = idOrTerm.Trim();
            if (TryGetById(trimmed, out entry))
            {
                return true;
            }

            for (int i = 0; i < AllEntries.Length; i++)
            {
                KeywordEntry candidate = AllEntries[i];
                if (string.Equals(trimmed, candidate.GetTerm(), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, candidate.TermFallback, StringComparison.OrdinalIgnoreCase))
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = null;
            return false;
        }

        public static TMP_SpriteAsset GetSpriteAsset()
        {
            if (!_hasAttemptedLoadSpriteAsset || _cachedSpriteAsset == null)
            {
                _hasAttemptedLoadSpriteAsset = true;
                _cachedSpriteAsset = Resources.Load<TMP_SpriteAsset>(SpriteAssetResourcePath);
            }
            return _cachedSpriteAsset;
        }

        internal static string ResolveLocalized(string key, string fallback)
        {
            if (!string.IsNullOrEmpty(key) && LocalizationManager.HasKey(key))
            {
                string value = LocalizationManager.Get(key);
                if (!string.IsNullOrWhiteSpace(value) && !value.StartsWith("#", StringComparison.Ordinal))
                {
                    return value;
                }
            }
            return fallback ?? string.Empty;
        }
    }
}
