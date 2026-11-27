using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Caches character definitions, standing sprites, and background illustrations for StoryEditorWindow.
/// </summary>
public sealed class StoryEditorAssetCache
{
    public struct CharEntry
    {
        public int id;
        public string label;
        public string defaultStandPath;
    }

    public readonly List<CharEntry> Characters = new List<CharEntry>();
    public readonly List<string> StandingSpritePaths = new List<string>();
    public readonly List<string> BackgroundPaths = new List<string>();
    private readonly Dictionary<string, Texture2D> _previewCache = new Dictionary<string, Texture2D>();

    public void Refresh()
    {
        Characters.Clear();
        StandingSpritePaths.Clear();
        BackgroundPaths.Clear();
        _previewCache.Clear();

        LoadCharactersFromTsv();
        ScanResourcesPngs("char", StandingSpritePaths, s => s.EndsWith("_stand", StringComparison.OrdinalIgnoreCase));
        ScanResourcesPngs("Illustration", BackgroundPaths, null);
    }

    public string GetCharLabel(int charId)
    {
        if (charId <= 0) return "0: 없음 / 커스텀 화자";
        for (int i = 0; i < Characters.Count; i++)
        {
            if (Characters[i].id == charId) return Characters[i].label;
        }
        return $"{charId}: Char {charId}";
    }

    public string GetDefaultStandPath(int charId)
    {
        for (int i = 0; i < Characters.Count; i++)
        {
            if (Characters[i].id == charId) return Characters[i].defaultStandPath;
        }
        return string.Empty;
    }

    public Texture2D GetPreviewTexture(string resourcesPath)
    {
        if (string.IsNullOrWhiteSpace(resourcesPath)) return null;
        if (_previewCache.TryGetValue(resourcesPath, out Texture2D cached)) return cached;

        Sprite sprite = Resources.Load<Sprite>(resourcesPath);
        Texture2D tex = sprite != null ? AssetPreview.GetAssetPreview(sprite) ?? sprite.texture : null;
        _previewCache[resourcesPath] = tex;
        return tex;
    }

    private void LoadCharactersFromTsv()
    {
        string tsvPath = Path.Combine(Application.dataPath, "Data", "Scavenger - Char.tsv");
        if (!File.Exists(tsvPath)) return;

        string[] lines = File.ReadAllLines(tsvPath);
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] cols = lines[i].Split('\t');
            if (cols.Length < 5 || !int.TryParse(cols[0].Trim(), out int id)) continue;

            string locKey = cols[1].Trim();
            string localized = LocalizationManager.HasKey(locKey) ? LocalizationManager.Get(locKey) : cols[2].Trim();
            string standPath = cols[4].Trim();

            Characters.Add(new CharEntry
            {
                id = id,
                label = $"{id}: {localized}",
                defaultStandPath = standPath
            });
        }
    }

    private static void ScanResourcesPngs(string subFolder, List<string> targetList, Func<string, bool> filter)
    {
        string dir = Path.Combine(Application.dataPath, "Resources", subFolder);
        if (!Directory.Exists(dir)) return;

        string[] files = Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            string rel = file.Substring(Path.Combine(Application.dataPath, "Resources").Length + 1)
                .Replace('\\', '/');
            string noExt = Path.ChangeExtension(rel, null);
            if (filter != null && !filter(noExt)) continue;
            targetList.Add(noExt);
        }
    }
}
