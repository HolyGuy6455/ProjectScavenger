using System.IO;
using Scavenger.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Generates the reusable stationery-style SpeechBubble.prefab (upward tail).
/// </summary>
public static class SpeechBubblePrefabBuilder
{
    public const string PrefabAssetPath = "Assets/Resources/UIPrefabs/Node/SpeechBubble.prefab";

    private const string BodyFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/NanumGothic SDF.asset";
    private const string SpeakerFontPath = "Assets/TextMesh Pro/Fonts/NotoSansKR-ExtraBold SDF.asset";
    private const string UiSpriteDir = "Assets/Resources/UI/Story/";

    private static readonly Color WarmCreamColor = new Color(0.957f, 0.929f, 0.878f, 0.97f);    // #F4EDE0
    private static readonly Color EspressoInkColor = new Color(0.169f, 0.125f, 0.090f, 1f);     // #2B2017
    private static readonly Color SepiaBorderColor = new Color(0.447f, 0.369f, 0.278f, 0.55f);  // #725E47
    private static readonly Color OliveGreenColor = new Color(0.318f, 0.467f, 0.267f, 1f);      // #517744
    private static readonly Color NextArrowColor = new Color(0.620f, 0.514f, 0.278f, 1f);       // #9E8347
    private static readonly Color ShadowTintColor = new Color(0.110f, 0.080f, 0.050f, 0.22f);

    [MenuItem("Tools/UI/Rebuild Speech Bubble Prefab", priority = 20)]
    public static void RebuildFromMenu()
    {
        GameObject prefab = BuildAndSavePrefab();
        if (prefab == null) return;
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[SpeechBubblePrefabBuilder] Rebuilt '{PrefabAssetPath}'.");
    }

    public static GameObject EnsurePrefabExists()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabAssetPath);
        return existing != null ? existing : BuildAndSavePrefab();
    }

    public static GameObject BuildAndSavePrefab()
    {
        EnsureDirectoryForAsset(PrefabAssetPath);

        TMP_FontAsset bodyFont = LoadFont(BodyFontPath);
        TMP_FontAsset speakerFont = LoadFont(SpeakerFontPath, bodyFont);

        Sprite bubbleBgSprite = LoadUiSprite("story_bubble_bg.png");
        Sprite bubbleInnerSprite = LoadUiSprite("story_bubble_inner.png");
        Sprite bubbleTailSprite = LoadUiSprite("story_bubble_tail.png");
        Sprite cardFillSprite = LoadUiSprite("story_card_fill.png");
        Sprite cardBorderSprite = LoadUiSprite("story_card_border.png");

        GameObject root = new GameObject("SpeechBubble", typeof(RectTransform));
        try
        {
            RectTransform bubbleRect = root.GetComponent<RectTransform>();
            bubbleRect.anchorMin = new Vector2(0.5f, 0f);
            bubbleRect.anchorMax = new Vector2(0.5f, 0f);
            bubbleRect.pivot = new Vector2(0.5f, 1f);
            bubbleRect.anchoredPosition = Vector2.zero;
            bubbleRect.sizeDelta = new Vector2(800f, 190f);

            CanvasGroup canvasGroup = root.AddComponent<CanvasGroup>();
            SpeechBubbleView bubbleView = root.AddComponent<SpeechBubbleView>();

            CreateSlicedImage("Shadow", bubbleRect, cardFillSprite, ShadowTintColor, new Vector2(5f, -7f), new Vector2(5f, -7f));
            CreateSlicedImage("BubbleBg", bubbleRect, bubbleBgSprite, Color.white);
            CreateSlicedImage("InnerFrame", bubbleRect, bubbleInnerSprite, Color.white);

            // Upward tail (above BubbleBg/InnerFrame so open ivory base seamlessly joins top border)
            GameObject tailGo = CreateUiObject("BubbleTail", bubbleRect);
            RectTransform tailRect = tailGo.GetComponent<RectTransform>();
            tailRect.anchorMin = new Vector2(0.5f, 1f);
            tailRect.anchorMax = new Vector2(0.5f, 1f);
            tailRect.pivot = new Vector2(0.5f, 0f);
            tailRect.anchoredPosition = new Vector2(0f, -4.3f);
            tailRect.sizeDelta = new Vector2(54f, 32f);
            Image tailImg = tailGo.AddComponent<Image>();
            tailImg.sprite = bubbleTailSprite;
            tailImg.color = Color.white;
            tailImg.raycastTarget = false;

            // Overlapping cream speaker tab with olive-green left bar
            GameObject speakerTag = CreateUiObject("SpeakerTag", bubbleRect);
            RectTransform speakerTagRect = speakerTag.GetComponent<RectTransform>();
            speakerTagRect.anchorMin = new Vector2(0f, 1f);
            speakerTagRect.anchorMax = new Vector2(0f, 1f);
            speakerTagRect.pivot = new Vector2(0f, 0.5f);
            speakerTagRect.anchoredPosition = new Vector2(34f, 4f);
            speakerTagRect.sizeDelta = new Vector2(240f, 60f);

            CreateSlicedImage("Shadow", speakerTagRect, cardFillSprite, ShadowTintColor, new Vector2(4f, -5f), new Vector2(4f, -5f));
            CreateSlicedImage("Fill", speakerTagRect, cardFillSprite, WarmCreamColor);
            CreateSlicedImage("Border", speakerTagRect, cardBorderSprite, new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.48f));

            GameObject speakerStripe = CreateUiObject("AccentStripe", speakerTagRect);
            RectTransform stripeRect = speakerStripe.GetComponent<RectTransform>();
            stripeRect.anchorMin = new Vector2(0f, 0f);
            stripeRect.anchorMax = new Vector2(0f, 1f);
            stripeRect.pivot = new Vector2(0f, 0.5f);
            stripeRect.offsetMin = new Vector2(14f, 11f);
            stripeRect.offsetMax = new Vector2(22f, -11f);
            Image stripeImg = speakerStripe.AddComponent<Image>();
            stripeImg.color = OliveGreenColor;
            stripeImg.raycastTarget = false;

            TextMeshProUGUI speakerText = CreateTmpText("SpeakerNameText", speakerTagRect, speakerFont, 32f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            RectTransform speakerTextRect = speakerText.rectTransform;
            StretchFull(speakerTextRect);
            speakerTextRect.offsetMin = new Vector2(32f, 0f);
            speakerTextRect.offsetMax = new Vector2(-18f, 0f);

            // Dialogue body
            TextMeshProUGUI bodyText = CreateTmpText("DialogueBodyText", bubbleRect, bodyFont, 38f, EspressoInkColor, TextAlignmentOptions.TopLeft);
            bodyText.lineSpacing = 14f;
            RectTransform bodyRect = bodyText.rectTransform;
            StretchFull(bodyRect);
            bodyRect.offsetMin = new Vector2(52f, 38f);
            bodyRect.offsetMax = new Vector2(-52f, -48f);

            // Next indicator
            TextMeshProUGUI nextInd = CreateTmpText("NextIndicator", bubbleRect, speakerFont, 26f, NextArrowColor, TextAlignmentOptions.Center);
            nextInd.text = "▼";
            RectTransform nextRect = nextInd.rectTransform;
            nextRect.anchorMin = new Vector2(1f, 0f);
            nextRect.anchorMax = new Vector2(1f, 0f);
            nextRect.pivot = new Vector2(1f, 0f);
            nextRect.anchoredPosition = new Vector2(-26f, 16f);
            nextRect.sizeDelta = new Vector2(38f, 36f);

            bubbleView.BindReferences(
                bubbleRect,
                canvasGroup,
                tailRect,
                speakerTag,
                speakerTagRect,
                speakerText,
                bodyText,
                nextInd.gameObject);

            return PrefabUtility.SaveAsPrefabAsset(root, PrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Sprite LoadUiSprite(string fileName)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteDir + fileName);
    }

    private static TMP_FontAsset LoadFont(string assetPath, TMP_FontAsset fallback = null)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (font == null)
        {
            Debug.LogWarning($"[SpeechBubblePrefabBuilder] Font not found at '{assetPath}'. Using fallback.");
            return fallback;
        }
        return font;
    }

    private static Image CreateSlicedImage(
        string name,
        RectTransform parent,
        Sprite sprite,
        Color color,
        Vector2 offsetMin = default,
        Vector2 offsetMax = default)
    {
        GameObject go = CreateUiObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        StretchFull(rt);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static TextMeshProUGUI CreateTmpText(
        string name,
        RectTransform parent,
        TMP_FontAsset font,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject go = CreateUiObject(name, parent);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static GameObject CreateUiObject(string name, RectTransform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    private static void EnsureDirectoryForAsset(string assetPath)
    {
        string dir = Path.GetDirectoryName(assetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }
}
