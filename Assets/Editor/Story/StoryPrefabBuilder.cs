using System.IO;
using Scavenger.Story;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Generates the handcrafted StoryPlayerPanel.prefab and StoryAuthoring.unity scene.
/// </summary>
public static class StoryPrefabBuilder
{
    public const string PrefabAssetPath = "Assets/Resources/UIPrefabs/Panels/StoryPlayerPanel.prefab";
    public const string AuthoringScenePath = "Assets/Scenes/StoryAuthoring.unity";

    private const string BodyFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/NanumGothic SDF.asset";
    private const string SpeakerFontPath = "Assets/TextMesh Pro/Fonts/NotoSansKR-ExtraBold SDF.asset";
    private const string NarrationFontPath = "Assets/TextMesh Pro/Fonts/MaruBuri-Bold SDF.asset";
    private const string ButtonFontPath = "Assets/TextMesh Pro/Fonts/Paperlogy-8ExtraBold SDF.asset";

    private static readonly Color BackdropColor = new Color(0.043f, 0.051f, 0.071f, 1f);
    private static readonly Color DialogueBgColor = new Color(0.078f, 0.086f, 0.110f, 0.94f);
    private static readonly Color SpeakerBgColor = new Color(0.110f, 0.125f, 0.165f, 1f);
    private static readonly Color NarrationBgColor = new Color(0.055f, 0.063f, 0.086f, 0.87f);
    private static readonly Color AccentGoldColor = new Color(0.831f, 0.706f, 0.514f, 1f);
    private static readonly Color TextWarmWhite = new Color(0.957f, 0.937f, 0.902f, 1f);
    private static readonly Color SkipBgColor = new Color(0.110f, 0.125f, 0.165f, 0.86f);

    [MenuItem("Tools/Story/Rebuild Story Player Prefab & Authoring Scene", priority = 20)]
    public static void RebuildAll()
    {
        GameObject prefab = BuildAndSavePrefab();
        if (prefab == null) return;
        BuildAndSaveAuthoringScene(prefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[StoryPrefabBuilder] Rebuilt '{PrefabAssetPath}' and '{AuthoringScenePath}'.");
    }

    public static GameObject BuildAndSavePrefab()
    {
        EnsureDirectoryForAsset(PrefabAssetPath);

        TMP_FontAsset bodyFont = LoadFont(BodyFontPath);
        TMP_FontAsset speakerFont = LoadFont(SpeakerFontPath, bodyFont);
        TMP_FontAsset narrationFont = LoadFont(NarrationFontPath, bodyFont);
        TMP_FontAsset buttonFont = LoadFont(ButtonFontPath, speakerFont);

        GameObject root = new GameObject("StoryPlayerPanel", typeof(RectTransform));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            StretchFull(rootRect);

            var controller = root.AddComponent<StoryPlayerController>();
            var view = root.AddComponent<StoryPlayerView>();

            // 1. Solid dark backdrop
            GameObject backdropGo = CreateUiObject("Backdrop", rootRect);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.AddComponent<Image>();
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = false;

            // 2. Stage container (shake target)
            GameObject stageGo = CreateUiObject("StageContainer", rootRect);
            RectTransform stageRect = stageGo.GetComponent<RectTransform>();
            StretchFull(stageRect);

            GameObject bgLayerGo = CreateUiObject("BgLayer", stageRect);
            RectTransform bgLayerRect = bgLayerGo.GetComponent<RectTransform>();
            StretchFull(bgLayerRect);

            Image bgA = CreateBackgroundImage("BgImageA", bgLayerRect);
            Image bgB = CreateBackgroundImage("BgImageB", bgLayerRect);

            GameObject charLayerGo = CreateUiObject("CharacterLayer", stageRect);
            RectTransform charLayerRect = charLayerGo.GetComponent<RectTransform>();
            StretchFull(charLayerRect);

            var slots = new StoryCharacterSlotView[5];
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = CreateCharacterSlot($"CharSlot_{i}", charLayerRect, speakerFont);
            }

            // 3. Fullscreen click-to-advance hit area (below top controls)
            GameObject hitGo = CreateUiObject("AdvanceHitArea", rootRect);
            StretchFull(hitGo.GetComponent<RectTransform>());
            Image hitImg = hitGo.AddComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;
            Button advanceBtn = hitGo.AddComponent<Button>();
            advanceBtn.transition = Selectable.Transition.None;

            // 4. Dialogue panel
            GameObject dlgRoot = CreateUiObject("DialoguePanel", rootRect);
            RectTransform dlgRect = dlgRoot.GetComponent<RectTransform>();
            dlgRect.anchorMin = new Vector2(0f, 0f);
            dlgRect.anchorMax = new Vector2(1f, 0f);
            dlgRect.pivot = new Vector2(0.5f, 0f);
            dlgRect.offsetMin = new Vector2(96f, 32f);
            dlgRect.offsetMax = new Vector2(-96f, 288f);
            CanvasGroup dlgGroup = dlgRoot.AddComponent<CanvasGroup>();
            Image dlgBg = dlgRoot.AddComponent<Image>();
            dlgBg.color = DialogueBgColor;
            dlgBg.raycastTarget = false;

            CreateRuleLine("TopAccentLine", dlgRect, isTop: true, height: 3f, AccentGoldColor);
            CreateRuleLine("BottomRuleLine", dlgRect, isTop: false, height: 1f, new Color(AccentGoldColor.r, AccentGoldColor.g, AccentGoldColor.b, 0.28f));

            // Speaker tag
            GameObject speakerTag = CreateUiObject("SpeakerTag", dlgRect);
            RectTransform speakerTagRect = speakerTag.GetComponent<RectTransform>();
            speakerTagRect.anchorMin = new Vector2(0f, 1f);
            speakerTagRect.anchorMax = new Vector2(0f, 1f);
            speakerTagRect.pivot = new Vector2(0f, 0.5f);
            speakerTagRect.anchoredPosition = new Vector2(36f, 10f);
            speakerTagRect.sizeDelta = new Vector2(290f, 52f);
            Image speakerBg = speakerTag.AddComponent<Image>();
            speakerBg.color = SpeakerBgColor;
            speakerBg.raycastTarget = false;

            GameObject speakerStripe = CreateUiObject("AccentStripe", speakerTagRect);
            RectTransform stripeRect = speakerStripe.GetComponent<RectTransform>();
            stripeRect.anchorMin = new Vector2(0f, 0f);
            stripeRect.anchorMax = new Vector2(0f, 1f);
            stripeRect.pivot = new Vector2(0f, 0.5f);
            stripeRect.anchoredPosition = Vector2.zero;
            stripeRect.sizeDelta = new Vector2(5f, 0f);
            Image stripeImg = speakerStripe.AddComponent<Image>();
            stripeImg.color = AccentGoldColor;
            stripeImg.raycastTarget = false;

            TextMeshProUGUI speakerText = CreateTmpText("SpeakerNameText", speakerTagRect, speakerFont, 27f, TextWarmWhite, TextAlignmentOptions.MidlineLeft);
            RectTransform speakerTextRect = speakerText.rectTransform;
            StretchFull(speakerTextRect);
            speakerTextRect.offsetMin = new Vector2(20f, 0f);
            speakerTextRect.offsetMax = new Vector2(-14f, 0f);

            // Dialogue body
            TextMeshProUGUI dialogueBody = CreateTmpText("DialogueBodyText", dlgRect, bodyFont, 28f, TextWarmWhite, TextAlignmentOptions.TopLeft);
            dialogueBody.lineSpacing = 14f;
            RectTransform bodyRect = dialogueBody.rectTransform;
            StretchFull(bodyRect);
            bodyRect.offsetMin = new Vector2(44f, 30f);
            bodyRect.offsetMax = new Vector2(-44f, -44f);

            // Next indicator
            TextMeshProUGUI nextInd = CreateTmpText("NextIndicator", dlgRect, speakerFont, 22f, AccentGoldColor, TextAlignmentOptions.Center);
            nextInd.text = "▼";
            RectTransform nextRect = nextInd.rectTransform;
            nextRect.anchorMin = new Vector2(1f, 0f);
            nextRect.anchorMax = new Vector2(1f, 0f);
            nextRect.pivot = new Vector2(1f, 0f);
            nextRect.anchoredPosition = new Vector2(-28f, 18f);
            nextRect.sizeDelta = new Vector2(36f, 32f);

            // 5. Narration panel
            GameObject narRoot = CreateUiObject("NarrationPanel", rootRect);
            RectTransform narRect = narRoot.GetComponent<RectTransform>();
            narRect.anchorMin = new Vector2(0.5f, 0.5f);
            narRect.anchorMax = new Vector2(0.5f, 0.5f);
            narRect.pivot = new Vector2(0.5f, 0.5f);
            narRect.anchoredPosition = Vector2.zero;
            narRect.sizeDelta = new Vector2(1480f, 220f);
            CanvasGroup narGroup = narRoot.AddComponent<CanvasGroup>();
            Image narBg = narRoot.AddComponent<Image>();
            narBg.color = NarrationBgColor;
            narBg.raycastTarget = false;

            Color narRuleColor = new Color(AccentGoldColor.r, AccentGoldColor.g, AccentGoldColor.b, 0.45f);
            CreateRuleLine("TopRule", narRect, isTop: true, height: 2f, narRuleColor);
            CreateRuleLine("BottomRule", narRect, isTop: false, height: 2f, narRuleColor);

            TextMeshProUGUI narBody = CreateTmpText("NarrationBodyText", narRect, narrationFont, 30f, TextWarmWhite, TextAlignmentOptions.Center);
            narBody.lineSpacing = 16f;
            RectTransform narBodyRect = narBody.rectTransform;
            StretchFull(narBodyRect);
            narBodyRect.offsetMin = new Vector2(64f, 28f);
            narBodyRect.offsetMax = new Vector2(-64f, -28f);

            // 6. Top control bar (Skip)
            GameObject topBar = CreateUiObject("TopControlBar", rootRect);
            RectTransform topBarRect = topBar.GetComponent<RectTransform>();
            topBarRect.anchorMin = new Vector2(1f, 1f);
            topBarRect.anchorMax = new Vector2(1f, 1f);
            topBarRect.pivot = new Vector2(1f, 1f);
            topBarRect.anchoredPosition = new Vector2(-36f, -28f);
            topBarRect.sizeDelta = new Vector2(144f, 48f);

            GameObject skipGo = CreateUiObject("SkipButton", topBarRect);
            RectTransform skipRect = skipGo.GetComponent<RectTransform>();
            StretchFull(skipRect);
            Image skipBg = skipGo.AddComponent<Image>();
            skipBg.color = SkipBgColor;
            Button skipBtn = skipGo.AddComponent<Button>();
            skipBtn.targetGraphic = skipBg;

            CreateRuleLine("SkipTopBorder", skipRect, isTop: true, height: 2f, new Color(AccentGoldColor.r, AccentGoldColor.g, AccentGoldColor.b, 0.5f));
            TextMeshProUGUI skipLabel = CreateTmpText("Label", skipRect, buttonFont, 19f, TextWarmWhite, TextAlignmentOptions.Center);
            skipLabel.text = "SKIP ▶";
            StretchFull(skipLabel.rectTransform);

            // 7. Flash & Fade Overlays (topmost)
            Image flashOverlay = CreateFullscreenOverlay("FlashOverlay", rootRect, new Color(1f, 1f, 1f, 0f));
            Image fadeOverlay = CreateFullscreenOverlay("FadeOverlay", rootRect, new Color(0f, 0f, 0f, 0f));

            // Wire references
            view.BindReferences(
                stageRect,
                bgA,
                bgB,
                slots,
                fadeOverlay,
                flashOverlay,
                dlgRoot,
                dlgGroup,
                speakerTag,
                speakerText,
                dialogueBody,
                nextInd.gameObject,
                narRoot,
                narGroup,
                narBody,
                advanceBtn,
                skipBtn);
            controller.BindView(view);
            view.ResetVisualState();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabAssetPath);
            return savedPrefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static void BuildAndSaveAuthoringScene(GameObject storyPanelPrefab)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject camGo = new GameObject("Main Camera");
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = BackdropColor;
        cam.orthographic = true;
        camGo.tag = "MainCamera";

        GameObject esGo = new GameObject("EventSystem");
        esGo.AddComponent<EventSystem>();
        esGo.AddComponent<InputSystemUIInputModule>();

        GameObject canvasGo = new GameObject("StoryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelInstance = (GameObject)PrefabUtility.InstantiatePrefab(storyPanelPrefab, canvasGo.transform);
        StoryPlayerController controller = panelInstance.GetComponent<StoryPlayerController>();

        GameObject runnerGo = new GameObject("StoryAuthoringRunner");
        StoryAuthoringRunner runner = runnerGo.AddComponent<StoryAuthoringRunner>();
        runner.BindController(controller);

        EditorSceneManager.SaveScene(scene, AuthoringScenePath);
    }

    private static Image CreateBackgroundImage(string name, RectTransform parent)
    {
        GameObject go = CreateUiObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        StretchFull(rt);
        Image img = go.AddComponent<Image>();
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0f);
        img.enabled = false;
        AspectRatioFitter fitter = go.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = 16f / 9f;
        return img;
    }

    private static StoryCharacterSlotView CreateCharacterSlot(string name, RectTransform parent, TMP_FontAsset emoteFont)
    {
        GameObject slotGo = CreateUiObject(name, parent);
        RectTransform rootRect = slotGo.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0f);
        rootRect.anchorMax = new Vector2(0.5f, 0f);
        rootRect.pivot = new Vector2(0.5f, 0f);
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.sizeDelta = new Vector2(680f, 960f);

        CanvasGroup cg = slotGo.AddComponent<CanvasGroup>();
        StoryCharacterSlotView slotView = slotGo.AddComponent<StoryCharacterSlotView>();

        GameObject pivotGo = CreateUiObject("AnimPivot", rootRect);
        RectTransform pivotRect = pivotGo.GetComponent<RectTransform>();
        StretchFull(pivotRect);

        GameObject portraitGo = CreateUiObject("Portrait", pivotRect);
        RectTransform portraitRect = portraitGo.GetComponent<RectTransform>();
        StretchFull(portraitRect);
        Image portraitImg = portraitGo.AddComponent<Image>();
        portraitImg.preserveAspect = true;
        portraitImg.raycastTarget = false;

        GameObject faceOverlayGo = CreateUiObject("FaceOverlay", portraitRect);
        RectTransform faceOverlayRect = faceOverlayGo.GetComponent<RectTransform>();
        StretchFull(faceOverlayRect);
        Image faceOverlayImg = faceOverlayGo.AddComponent<Image>();
        faceOverlayImg.preserveAspect = false;
        faceOverlayImg.raycastTarget = false;
        faceOverlayImg.enabled = false;

        GameObject emoteGo = CreateUiObject("EmoteBadge", pivotRect);
        RectTransform emoteRect = emoteGo.GetComponent<RectTransform>();
        emoteRect.anchorMin = new Vector2(0.5f, 1f);
        emoteRect.anchorMax = new Vector2(0.5f, 1f);
        emoteRect.pivot = new Vector2(0.5f, 0.5f);
        emoteRect.anchoredPosition = new Vector2(150f, -130f);
        emoteRect.sizeDelta = new Vector2(76f, 56f);
        Image emoteBg = emoteGo.AddComponent<Image>();
        emoteBg.color = new Color(0.10f, 0.11f, 0.15f, 0.92f);
        emoteBg.raycastTarget = false;

        TextMeshProUGUI emoteLabel = CreateTmpText("EmoteText", emoteRect, emoteFont, 32f, AccentGoldColor, TextAlignmentOptions.Center);
        StretchFull(emoteLabel.rectTransform);
        emoteGo.SetActive(false);

        Scavenger.UI.CharacterPortraitView portraitView = slotGo.AddComponent<Scavenger.UI.CharacterPortraitView>();
        portraitView.BindReferences(pivotRect, portraitImg, faceOverlayImg, emoteGo, emoteLabel);
        slotView.BindReferences(rootRect, pivotRect, cg, portraitImg, emoteGo, emoteLabel, faceOverlayImg, portraitView);
        slotGo.SetActive(false);
        return slotView;
    }

    private static Image CreateFullscreenOverlay(string name, RectTransform parent, Color initialColor)
    {
        GameObject go = CreateUiObject(name, parent);
        StretchFull(go.GetComponent<RectTransform>());
        Image img = go.AddComponent<Image>();
        img.color = initialColor;
        img.raycastTarget = false;
        return img;
    }

    private static void CreateRuleLine(string name, RectTransform parent, bool isTop, float height, Color color)
    {
        GameObject go = CreateUiObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, height);
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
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

    private static TMP_FontAsset LoadFont(string assetPath, TMP_FontAsset fallback = null)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (font == null)
        {
            Debug.LogWarning($"[StoryPrefabBuilder] Font not found at '{assetPath}'. Using fallback.");
            return fallback;
        }
        return font;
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
