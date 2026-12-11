using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

public static class KeywordSpriteAssetBuilder
{
    private const string OutputDir = "Assets/Resources/UI/Keywords";
    private const string TextureAssetPath = OutputDir + "/KeywordIcons.png";
    private const string SpriteAssetPath = OutputDir + "/KeywordIconsSpriteAsset.asset";
    private const int CellSize = 128;
    private const int IconCount = 3;
    private const int SuperSample = 4;

    private static readonly string[] IconNames = { "thirst", "damage", "shock" };

    [MenuItem("Tools/Scavenger/Build Keyword Sprite Asset")]
    public static void BuildKeywordSpriteAsset()
    {
        EnsureDirectory();
        GenerateTexturePng();

        AssetDatabase.Refresh();
        ConfigureTextureImporter();

        Texture2D sheetTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureAssetPath);
        if (sheetTex == null)
        {
            Debug.LogError("[KeywordSpriteAssetBuilder] Failed to load generated texture at " + TextureAssetPath);
            return;
        }

        CreateOrUpdateSpriteAsset(sheetTex);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[KeywordSpriteAssetBuilder] Built KeywordIconsSpriteAsset at " + SpriteAssetPath);
    }

    private static void EnsureDirectory()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
        string fullDir = Path.Combine(projectRoot, OutputDir);
        if (!Directory.Exists(fullDir))
        {
            Directory.CreateDirectory(fullDir);
        }
    }

    private static void GenerateTexturePng()
    {
        int width = CellSize * IconCount;
        int height = CellSize;
        Color32[] pixels = new Color32[width * height];

        for (int iconIndex = 0; iconIndex < IconCount; iconIndex++)
        {
            int xOffset = iconIndex * CellSize;
            for (int y = 0; y < CellSize; y++)
            {
                for (int x = 0; x < CellSize; x++)
                {
                    float coverage = 0f;
                    for (int sy = 0; sy < SuperSample; sy++)
                    {
                        float py = (y + (sy + 0.5f) / SuperSample) / CellSize;
                        float v = py * 2f - 1f;
                        for (int sx = 0; sx < SuperSample; sx++)
                        {
                            float px = (x + (sx + 0.5f) / SuperSample) / CellSize;
                            float u = px * 2f - 1f;
                            coverage += SampleIconAlpha(iconIndex, u, v);
                        }
                    }

                    coverage /= (SuperSample * SuperSample);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(coverage) * 255f);
                    pixels[y * width + (xOffset + x)] = a == 0
                        ? new Color32(0, 0, 0, 0)
                        : new Color32(255, 255, 255, a);
                }
            }
        }

        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply(false, false);

        byte[] pngBytes = tex.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(tex);

        string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
        File.WriteAllBytes(Path.Combine(projectRoot, TextureAssetPath), pngBytes);
    }

    private static float SampleIconAlpha(int iconIndex, float u, float v)
    {
        switch (iconIndex)
        {
            case 0:
                return SampleWaterDrop(u, v);
            case 1:
                return SampleDamageBurst(u, v);
            case 2:
                return SampleShockBolt(u, v);
            default:
                return 0f;
        }
    }

    private static float SampleWaterDrop(float u, float v)
    {
        Vector2 p = new Vector2(u, v);
        // Smooth circle + tangent cone teardrop
        Vector2 circleCenter = new Vector2(0f, -0.22f);
        bool inCircle = (p - circleCenter).sqrMagnitude <= 0.48f * 0.48f;
        bool inCone = v >= -0.02f && PointInTriangle(
            p,
            new Vector2(0f, 0.74f),
            new Vector2(-0.422f, -0.02f),
            new Vector2(0.422f, -0.02f));

        if (!inCircle && !inCone) return 0f;

        // Cut out a crisp curved highlight arc on the lower-left for silhouette clarity
        Vector2 rel = p - circleCenter;
        float r = rel.magnitude;
        if (r >= 0.23f && r <= 0.33f && rel.x < -0.05f && rel.y < 0.05f && rel.y > -0.30f)
        {
            return 0f;
        }

        return 1f;
    }

    private static float SampleDamageBurst(float u, float v)
    {
        // Primary 4-point sharp concave star rotated slightly + secondary 45-deg spikes
        float rot = 12f * Mathf.Deg2Rad;
        float c = Mathf.Cos(rot);
        float s = Mathf.Sin(rot);
        Vector2 p1 = new Vector2(u * c - v * s, u * s + v * c);
        float astroid1 = Mathf.Pow(Mathf.Abs(p1.x), 0.56f) + Mathf.Pow(Mathf.Abs(p1.y), 0.56f);

        float rot2 = (12f + 45f) * Mathf.Deg2Rad;
        float c2 = Mathf.Cos(rot2);
        float s2 = Mathf.Sin(rot2);
        Vector2 p2 = new Vector2(u * c2 - v * s2, u * s2 + v * c2);
        float astroid2 = Mathf.Pow(Mathf.Abs(p2.x), 0.58f) + Mathf.Pow(Mathf.Abs(p2.y), 0.58f);

        bool inBurst = astroid1 <= Mathf.Pow(0.80f, 0.56f) || astroid2 <= Mathf.Pow(0.56f, 0.58f);
        if (!inBurst) return 0f;

        // Small center punch cutout for crispness at small font sizes
        if (u * u + v * v <= 0.10f * 0.10f) return 0f;
        return 1f;
    }

    private static float SampleShockBolt(float u, float v)
    {
        Vector2 p = new Vector2(u, v);
        bool upper = PointInTriangle(p, new Vector2(0.28f, 0.76f), new Vector2(-0.42f, -0.07f), new Vector2(0.16f, -0.07f));
        bool lower = PointInTriangle(p, new Vector2(-0.28f, -0.76f), new Vector2(0.42f, 0.07f), new Vector2(-0.16f, 0.07f));
        return (upper || lower) ? 1f : 0f;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(p - a, b - a);
        float d2 = Cross(p - b, c - b);
        float d3 = Cross(p - c, a - c);
        bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
        bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
        return !(hasNeg && hasPos);
    }

    private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

    private static void ConfigureTextureImporter()
    {
        TextureImporter importer = AssetImporter.GetAtPath(TextureAssetPath) as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.sRGBTexture = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 512;
        importer.filterMode = FilterMode.Bilinear;
        importer.SaveAndReimport();
    }

    private static void CreateOrUpdateSpriteAsset(Texture2D sheetTex)
    {
        TMP_SpriteAsset spriteAsset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SpriteAssetPath);
        bool created = false;
        if (spriteAsset == null)
        {
            spriteAsset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            spriteAsset.name = "KeywordIconsSpriteAsset";
            AssetDatabase.CreateAsset(spriteAsset, SpriteAssetPath);
            created = true;
        }

        if (spriteAsset.spriteInfoList == null)
        {
            spriteAsset.spriteInfoList = new List<TMP_Sprite>();
        }

        // TMP_SpriteAsset skips UpgradeSpriteAsset (which clears tables) only when m_Version is non-empty.
        SerializedObject preSo = new SerializedObject(spriteAsset);
        SerializedProperty versionProp = preSo.FindProperty("m_Version");
        if (versionProp != null) versionProp.stringValue = "1.1.0";
        preSo.ApplyModifiedPropertiesWithoutUndo();

        spriteAsset.spriteSheet = sheetTex;
        spriteAsset.hashCode = TMP_TextUtilities.GetHashCode(spriteAsset.name);
        FaceInfo faceInfo = spriteAsset.faceInfo;
        faceInfo.familyName = "KeywordIcons";
        faceInfo.pointSize = CellSize;
        faceInfo.scale = 1f;
        faceInfo.lineHeight = CellSize;
        faceInfo.ascentLine = 108f;
        faceInfo.descentLine = -20f;
        spriteAsset.faceInfo = faceInfo;

        Material spriteMat = spriteAsset.material;
        if (spriteMat == null)
        {
            Shader spriteShader = Shader.Find("TextMeshPro/Sprite");
            spriteMat = new Material(spriteShader);
            spriteMat.name = "TextMeshPro/Sprite";
            spriteMat.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(spriteMat, spriteAsset);
            spriteAsset.material = spriteMat;
        }
        spriteMat.mainTexture = sheetTex;

        var glyphs = new List<TMP_SpriteGlyph>(IconCount);
        var characters = new List<TMP_SpriteCharacter>(IconCount);

        for (int i = 0; i < IconCount; i++)
        {
            var glyph = new TMP_SpriteGlyph(
                (uint)i,
                new GlyphMetrics(CellSize, CellSize, 4f, 104f, CellSize + 8f),
                new GlyphRect(i * CellSize, 0, CellSize, CellSize),
                1f,
                0);
            glyphs.Add(glyph);

            var character = new TMP_SpriteCharacter(0xFFFE, glyph)
            {
                name = IconNames[i],
                scale = 1.0f
            };
            characters.Add(character);
        }

        spriteAsset.spriteGlyphTable.Clear();
        spriteAsset.spriteGlyphTable.AddRange(glyphs);
        spriteAsset.spriteCharacterTable.Clear();
        spriteAsset.spriteCharacterTable.AddRange(characters);
        spriteAsset.UpdateLookupTables();

        EditorUtility.SetDirty(spriteMat);
        EditorUtility.SetDirty(spriteAsset);
        if (created) AssetDatabase.ImportAsset(SpriteAssetPath);
    }
}
