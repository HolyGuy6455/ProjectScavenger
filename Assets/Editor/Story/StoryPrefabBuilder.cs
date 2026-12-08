using System.IO;
using Scavenger.Audio;
using Scavenger.Story;
using Scavenger.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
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

    private const string UiSpriteDir = "Assets/Resources/UI/Story/";

    private static readonly Color BackdropColor = new Color(0.043f, 0.051f, 0.071f, 1f);
    private static readonly Color IvoryPaperColor = new Color(0.988f, 0.976f, 0.953f, 0.98f);   // #FCF9F3
    private static readonly Color WarmCreamColor = new Color(0.957f, 0.929f, 0.878f, 0.97f);    // #F4EDE0
    private static readonly Color IvoryButtonColor = new Color(0.980f, 0.965f, 0.933f, 0.96f);  // #FAF6EE
    private static readonly Color EspressoInkColor = new Color(0.169f, 0.125f, 0.090f, 1f);     // #2B2017
    private static readonly Color SepiaBorderColor = new Color(0.447f, 0.369f, 0.278f, 0.55f);  // #725E47
    private static readonly Color OliveGreenColor = new Color(0.318f, 0.467f, 0.267f, 1f);      // #517744
    private static readonly Color AccentGoldColor = new Color(0.773f, 0.643f, 0.427f, 1f);      // #C5A46D
    private static readonly Color NextArrowColor = new Color(0.620f, 0.514f, 0.278f, 1f);       // #9E8347
    private static readonly Color ShadowTintColor = new Color(0.110f, 0.080f, 0.050f, 0.22f);
    private static readonly Color LogBackdropColor = new Color(0.060f, 0.047f, 0.035f, 0.62f);

    private static Sprite LoadUiSprite(string fileName)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>(UiSpriteDir + fileName);
    }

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

        Sprite cardFillSprite = LoadUiSprite("story_card_fill.png");
        Sprite cardBorderSprite = LoadUiSprite("story_card_border.png");
        Sprite circleFillSprite = LoadUiSprite("story_circle_fill.png");
        Sprite circleRingSprite = LoadUiSprite("story_circle_ring.png");
        Sprite iconLogSprite = LoadUiSprite("story_icon_log.png");
        Sprite iconAutoSprite = LoadUiSprite("story_icon_auto.png");
        Sprite iconSkipSprite = LoadUiSprite("story_icon_skip.png");
        Sprite iconCloseSprite = LoadUiSprite("story_icon_close.png");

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
            charLayerRect.pivot = new Vector2(0.5f, 0f);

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

            // 4. Dialogue Speech Bubble (reusable SpeechBubble.prefab nested under rootRect)
            GameObject bubblePrefab = SpeechBubblePrefabBuilder.EnsurePrefabExists();
            GameObject dlgRoot = (GameObject)PrefabUtility.InstantiatePrefab(bubblePrefab, rootRect);
            dlgRoot.name = "DialoguePanel";
            RectTransform dlgRect = dlgRoot.GetComponent<RectTransform>();
            dlgRect.anchorMin = new Vector2(0.5f, 0f);
            dlgRect.anchorMax = new Vector2(0.5f, 0f);
            dlgRect.pivot = new Vector2(0.5f, 1f);
            dlgRect.anchoredPosition = new Vector2(0f, 390f);
            SpeechBubbleView dialogueBubble = dlgRoot.GetComponent<SpeechBubbleView>();

            // 5. Narration bottom wide memo card (distinct from speech bubbles: no tail, no speaker tag)
            GameObject narRoot = CreateUiObject("NarrationPanel", rootRect);
            RectTransform narRect = narRoot.GetComponent<RectTransform>();
            narRect.anchorMin = new Vector2(0.5f, 0f);
            narRect.anchorMax = new Vector2(0.5f, 0f);
            narRect.pivot = new Vector2(0.5f, 0f);
            narRect.anchoredPosition = new Vector2(0f, 36f);
            narRect.sizeDelta = new Vector2(1560f, 240f);
            CanvasGroup narGroup = narRoot.AddComponent<CanvasGroup>();

            CreateSlicedImage("Shadow", narRect, cardFillSprite, ShadowTintColor, new Vector2(5f, -7f), new Vector2(5f, -7f));
            CreateSlicedImage("CardFill", narRect, cardFillSprite, WarmCreamColor);
            CreateSlicedImage("CardBorder", narRect, cardBorderSprite, new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.42f));

            GameObject narLeftBar = CreateUiObject("LeftAccentBar", narRect);
            RectTransform narLeftRect = narLeftBar.GetComponent<RectTransform>();
            narLeftRect.anchorMin = new Vector2(0f, 0f);
            narLeftRect.anchorMax = new Vector2(0f, 1f);
            narLeftRect.offsetMin = new Vector2(18f, 2f);
            narLeftRect.offsetMax = new Vector2(32f, -2f);
            Image narLeftImg = narLeftBar.AddComponent<Image>();
            narLeftImg.color = new Color(0.549f, 0.514f, 0.369f, 0.85f);
            narLeftImg.raycastTarget = false;

            Color narRuleColor = new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.48f);
            Image narTopRule = CreateRuleLine("TopRule", narRect, isTop: true, height: 1.5f, narRuleColor);
            narTopRule.rectTransform.offsetMin = new Vector2(50f, -15.5f);
            narTopRule.rectTransform.offsetMax = new Vector2(-30f, -14f);

            Image narBotRule = CreateRuleLine("BottomRule", narRect, isTop: false, height: 1.5f, narRuleColor);
            narBotRule.rectTransform.offsetMin = new Vector2(50f, 14f);
            narBotRule.rectTransform.offsetMax = new Vector2(-30f, 15.5f);

            TextMeshProUGUI narBody = CreateTmpText("NarrationBodyText", narRect, narrationFont, 38f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            narBody.lineSpacing = 16f;
            RectTransform narBodyRect = narBody.rectTransform;
            StretchFull(narBodyRect);
            narBodyRect.offsetMin = new Vector2(70f, 34f);
            narBodyRect.offsetMax = new Vector2(-70f, -34f);

            TextMeshProUGUI narNextInd = CreateTmpText("NarrationNextIndicator", narRect, speakerFont, 26f, NextArrowColor, TextAlignmentOptions.Center);
            narNextInd.text = "▼";
            RectTransform narNextRect = narNextInd.rectTransform;
            narNextRect.anchorMin = new Vector2(1f, 0f);
            narNextRect.anchorMax = new Vector2(1f, 0f);
            narNextRect.pivot = new Vector2(1f, 0f);
            narNextRect.anchoredPosition = new Vector2(-28f, 18f);
            narNextRect.sizeDelta = new Vector2(38f, 36f);

            // 6. Top control bar (Circular Ivory Icon-Only Buttons: LOG / AUTO / SKIP)
            GameObject topBar = CreateUiObject("TopControlBar", rootRect);
            RectTransform topBarRect = topBar.GetComponent<RectTransform>();
            topBarRect.anchorMin = new Vector2(1f, 1f);
            topBarRect.anchorMax = new Vector2(1f, 1f);
            topBarRect.pivot = new Vector2(1f, 1f);
            topBarRect.anchoredPosition = new Vector2(-40f, -32f);
            topBarRect.sizeDelta = new Vector2(304f, 88f);

            HorizontalLayoutGroup topBarLayout = topBar.AddComponent<HorizontalLayoutGroup>();
            topBarLayout.spacing = 20f;
            topBarLayout.childAlignment = TextAnchor.MiddleRight;
            topBarLayout.childControlWidth = false;
            topBarLayout.childControlHeight = false;
            topBarLayout.childForceExpandWidth = false;
            topBarLayout.childForceExpandHeight = false;

            Button logBtn = CreateCircleIconButton("LogButton", topBarRect, circleFillSprite, circleRingSprite, iconLogSprite, out _, out _, out _);
            Button autoBtn = CreateCircleIconButton("AutoButton", topBarRect, circleFillSprite, circleRingSprite, iconAutoSprite, out Image autoBg, out Image autoRing, out Image autoIcon);
            Button skipBtn = CreateCircleIconButton("SkipButton", topBarRect, circleFillSprite, circleRingSprite, iconSkipSprite, out _, out _, out _);
            AttachButtonSound(logBtn, SoundKey.UIPopupOpen);
            AttachButtonSound(autoBtn, SoundKey.UIClick);
            AttachButtonSound(skipBtn, SoundKey.UIClick);

            // 6.5. Dialogue Log Overlay (Ivory journal style)
            StoryDialogueLogView logView = CreateDialogueLogOverlay(
                rootRect,
                speakerFont,
                bodyFont,
                cardFillSprite,
                cardBorderSprite,
                circleFillSprite,
                circleRingSprite,
                iconLogSprite,
                iconCloseSprite);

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
                dialogueBubble,
                narRoot,
                narGroup,
                narBody,
                advanceBtn,
                skipBtn,
                logBtn,
                autoBtn,
                autoBg,
                autoRing,
                autoLabel: null,
                dialogueLogView: logView,
                narrationNextArrow: narNextInd.gameObject,
                autoIcon: autoIcon,
                characterLayerRect: charLayerRect);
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
        rootRect.sizeDelta = new Vector2(820f, 1060f);

        CanvasGroup cg = slotGo.AddComponent<CanvasGroup>();
        StoryCharacterSlotView slotView = slotGo.AddComponent<StoryCharacterSlotView>();

        GameObject pivotGo = CreateUiObject("AnimPivot", rootRect);
        RectTransform pivotRect = pivotGo.GetComponent<RectTransform>();
        StretchFull(pivotRect);

        GameObject portraitGo = CreateUiObject("Portrait", pivotRect);
        RectTransform portraitRect = portraitGo.GetComponent<RectTransform>();
        StretchFull(portraitRect);
        portraitRect.pivot = new Vector2(0.5f, 0f);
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
        emoteRect.anchoredPosition = new Vector2(180f, -150f);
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

    private static Button CreateCircleIconButton(
        string objectName,
        RectTransform parent,
        Sprite fillSprite,
        Sprite ringSprite,
        Sprite iconSprite,
        out Image background,
        out Image ring,
        out Image icon)
    {
        GameObject go = CreateUiObject(objectName, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(88f, 88f);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredWidth = 88f;
        le.preferredHeight = 88f;

        GameObject shadowGo = CreateUiObject("Shadow", rt);
        RectTransform shadowRt = shadowGo.GetComponent<RectTransform>();
        StretchFull(shadowRt);
        shadowRt.offsetMin = new Vector2(3f, -5f);
        shadowRt.offsetMax = new Vector2(3f, -5f);
        Image shadowImg = shadowGo.AddComponent<Image>();
        shadowImg.sprite = fillSprite;
        shadowImg.color = ShadowTintColor;
        shadowImg.raycastTarget = false;

        background = go.AddComponent<Image>();
        background.sprite = fillSprite;
        background.color = IvoryButtonColor;
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = background;

        GameObject ringGo = CreateUiObject("Ring", rt);
        StretchFull(ringGo.GetComponent<RectTransform>());
        ring = ringGo.AddComponent<Image>();
        ring.sprite = ringSprite;
        ring.color = new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.72f);
        ring.raycastTarget = false;

        GameObject iconGo = CreateUiObject("Icon", rt);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 0.5f);
        iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.anchoredPosition = Vector2.zero;
        iconRt.sizeDelta = new Vector2(44f, 44f);
        icon = iconGo.AddComponent<Image>();
        icon.sprite = iconSprite;
        icon.color = EspressoInkColor;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        return btn;
    }

    private static StoryDialogueLogView CreateDialogueLogOverlay(
        RectTransform parent,
        TMP_FontAsset speakerFont,
        TMP_FontAsset bodyFont,
        Sprite cardFillSprite,
        Sprite cardBorderSprite,
        Sprite circleFillSprite,
        Sprite circleRingSprite,
        Sprite iconLogSprite,
        Sprite iconCloseSprite)
    {
        GameObject overlayGo = CreateUiObject("DialogueLogOverlay", parent);
        RectTransform overlayRect = overlayGo.GetComponent<RectTransform>();
        StretchFull(overlayRect);
        StoryDialogueLogView logView = overlayGo.AddComponent<StoryDialogueLogView>();

        // Translucent warm-espresso backdrop that closes log when clicked
        GameObject backdropGo = CreateUiObject("BackdropCloseButton", overlayRect);
        StretchFull(backdropGo.GetComponent<RectTransform>());
        Image backdropImg = backdropGo.AddComponent<Image>();
        backdropImg.color = LogBackdropColor;
        backdropImg.raycastTarget = true;
        Button backdropBtn = backdropGo.AddComponent<Button>();
        backdropBtn.transition = Selectable.Transition.None;
        AttachButtonSound(backdropBtn, SoundKey.UIBack);

        // Centered ivory log journal window
        GameObject windowGo = CreateUiObject("LogWindow", overlayRect);
        RectTransform windowRect = windowGo.GetComponent<RectTransform>();
        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(1480f, 840f);

        CreateSlicedImage("Shadow", windowRect, cardFillSprite, ShadowTintColor, new Vector2(6f, -8f), new Vector2(6f, -8f));
        GameObject maskHostGo = CreateUiObject("WindowContentMask", windowRect);
        RectTransform maskHostRect = maskHostGo.GetComponent<RectTransform>();
        StretchFull(maskHostRect);
        Image windowBg = maskHostGo.AddComponent<Image>();
        windowBg.sprite = cardFillSprite;
        windowBg.type = cardFillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
        windowBg.color = IvoryPaperColor;
        windowBg.raycastTarget = true;
        Mask windowMask = maskHostGo.AddComponent<Mask>();
        windowMask.showMaskGraphic = true;

        // Header (clipped inside rounded WindowContentMask)
        GameObject headerGo = CreateUiObject("Header", maskHostRect);
        RectTransform headerRect = headerGo.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = Vector2.zero;
        headerRect.sizeDelta = new Vector2(0f, 96f);
        Image headerBg = headerGo.AddComponent<Image>();
        headerBg.color = WarmCreamColor;
        headerBg.raycastTarget = false;

        GameObject headerIconGo = CreateUiObject("HeaderIcon", headerRect);
        RectTransform headerIconRt = headerIconGo.GetComponent<RectTransform>();
        headerIconRt.anchorMin = new Vector2(0f, 0.5f);
        headerIconRt.anchorMax = new Vector2(0f, 0.5f);
        headerIconRt.pivot = new Vector2(0f, 0.5f);
        headerIconRt.anchoredPosition = new Vector2(36f, 0f);
        headerIconRt.sizeDelta = new Vector2(40f, 40f);
        Image headerIconImg = headerIconGo.AddComponent<Image>();
        headerIconImg.sprite = iconLogSprite;
        headerIconImg.color = EspressoInkColor;
        headerIconImg.preserveAspect = true;
        headerIconImg.raycastTarget = false;

        TextMeshProUGUI titleText = CreateTmpText("TitleText", headerRect, speakerFont, 36f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        titleText.text = "LOG";
        StretchFull(titleText.rectTransform);
        titleText.rectTransform.offsetMin = new Vector2(90f, 0f);
        titleText.rectTransform.offsetMax = new Vector2(-120f, 0f);

        GameObject closeGo = CreateUiObject("CloseButton", headerRect);
        RectTransform closeRect = closeGo.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(1f, 0.5f);
        closeRect.anchorMax = new Vector2(1f, 0.5f);
        closeRect.pivot = new Vector2(1f, 0.5f);
        closeRect.anchoredPosition = new Vector2(-26f, 0f);
        closeRect.sizeDelta = new Vector2(68f, 68f);
        Image closeBg = closeGo.AddComponent<Image>();
        closeBg.sprite = circleFillSprite;
        closeBg.color = IvoryButtonColor;
        Button closeBtn = closeGo.AddComponent<Button>();
        closeBtn.targetGraphic = closeBg;
        AttachButtonSound(closeBtn, SoundKey.UIBack);

        Image closeRing = CreateSlicedOrSimpleImage("Ring", closeRect, circleRingSprite, new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.55f));
        GameObject closeIconGo = CreateUiObject("Icon", closeRect);
        RectTransform closeIconRt = closeIconGo.GetComponent<RectTransform>();
        closeIconRt.anchorMin = new Vector2(0.5f, 0.5f);
        closeIconRt.anchorMax = new Vector2(0.5f, 0.5f);
        closeIconRt.pivot = new Vector2(0.5f, 0.5f);
        closeIconRt.sizeDelta = new Vector2(32f, 32f);
        Image closeIconImg = closeIconGo.AddComponent<Image>();
        closeIconImg.sprite = iconCloseSprite;
        closeIconImg.color = EspressoInkColor;
        closeIconImg.preserveAspect = true;
        closeIconImg.raycastTarget = false;

        CreateRuleLine("HeaderDivider", headerRect, isTop: false, height: 1.5f, new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.35f));

        // ScrollView
        GameObject scrollGo = CreateUiObject("ScrollView", maskHostRect);
        RectTransform scrollRectTransform = scrollGo.GetComponent<RectTransform>();
        StretchFull(scrollRectTransform);
        scrollRectTransform.offsetMin = new Vector2(28f, 28f);
        scrollRectTransform.offsetMax = new Vector2(-28f, -104f);
        ScrollRect scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 36f;

        GameObject viewportGo = CreateUiObject("Viewport", scrollRectTransform);
        RectTransform viewportRect = viewportGo.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        viewportRect.offsetMax = new Vector2(-24f, 0f);
        Image viewportImg = viewportGo.AddComponent<Image>();
        viewportImg.color = new Color(0f, 0f, 0f, 0f);
        viewportImg.raycastTarget = true;
        viewportGo.AddComponent<RectMask2D>();

        GameObject contentGo = CreateUiObject("Content", viewportRect);
        RectTransform contentRect = contentGo.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;

        VerticalLayoutGroup contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
        contentLayout.spacing = 22f;
        contentLayout.padding = new RectOffset(32, 32, 22, 22);
        contentLayout.childAlignment = TextAnchor.UpperLeft;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;

        ContentSizeFitter contentFitter = contentGo.AddComponent<ContentSizeFitter>();
        contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Log row template (inactive)
        GameObject itemTemplateGo = CreateUiObject("LogItemTemplate", contentRect);
        VerticalLayoutGroup rowLayout = itemTemplateGo.AddComponent<VerticalLayoutGroup>();
        rowLayout.spacing = 8f;
        rowLayout.childAlignment = TextAnchor.UpperLeft;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = true;
        rowLayout.childForceExpandHeight = false;

        TextMeshProUGUI rowSpeaker = CreateTmpText("SpeakerNameText", itemTemplateGo.GetComponent<RectTransform>(), speakerFont, 30f, OliveGreenColor, TextAlignmentOptions.TopLeft);
        rowSpeaker.text = "Speaker";

        GameObject bodyRowGo = CreateUiObject("BodyRow", itemTemplateGo.GetComponent<RectTransform>());
        HorizontalLayoutGroup bodyRowLayout = bodyRowGo.AddComponent<HorizontalLayoutGroup>();
        bodyRowLayout.spacing = 16f;
        bodyRowLayout.childAlignment = TextAnchor.UpperLeft;
        bodyRowLayout.childControlWidth = true;
        bodyRowLayout.childControlHeight = true;
        bodyRowLayout.childForceExpandWidth = false;
        bodyRowLayout.childForceExpandHeight = false;

        GameObject quoteBarGo = CreateUiObject("QuoteBar", bodyRowGo.GetComponent<RectTransform>());
        Image quoteBarImg = quoteBarGo.AddComponent<Image>();
        quoteBarImg.color = new Color(0.557f, 0.486f, 0.420f, 0.72f);
        quoteBarImg.raycastTarget = false;
        LayoutElement quoteBarLe = quoteBarGo.AddComponent<LayoutElement>();
        quoteBarLe.minWidth = 6f;
        quoteBarLe.preferredWidth = 6f;
        quoteBarLe.flexibleWidth = 0f;
        quoteBarLe.minHeight = 36f;
        quoteBarGo.SetActive(false);

        TextMeshProUGUI rowBody = CreateTmpText("BodyText", bodyRowGo.GetComponent<RectTransform>(), bodyFont, 34f, EspressoInkColor, TextAlignmentOptions.TopLeft);
        rowBody.lineSpacing = 12f;
        rowBody.text = "Dialogue body text";
        LayoutElement rowBodyLe = rowBody.gameObject.AddComponent<LayoutElement>();
        rowBodyLe.flexibleWidth = 1f;

        GameObject dividerGo = CreateUiObject("Divider", itemTemplateGo.GetComponent<RectTransform>());
        Image dividerImg = dividerGo.AddComponent<Image>();
        dividerImg.color = new Color(SepiaBorderColor.r, SepiaBorderColor.g, SepiaBorderColor.b, 0.20f);
        dividerImg.raycastTarget = false;
        LayoutElement dividerLayout = dividerGo.AddComponent<LayoutElement>();
        dividerLayout.minHeight = 1f;
        dividerLayout.preferredHeight = 1f;

        itemTemplateGo.SetActive(false);

        // Empty hint
        TextMeshProUGUI emptyHint = CreateTmpText("EmptyHintText", viewportRect, bodyFont, 30f, new Color(0.557f, 0.486f, 0.420f, 0.8f), TextAlignmentOptions.Center);
        emptyHint.text = "-";
        StretchFull(emptyHint.rectTransform);
        emptyHint.gameObject.SetActive(false);

        // Slim warm-gold vertical scrollbar
        GameObject scrollbarGo = CreateUiObject("Scrollbar", scrollRectTransform);
        RectTransform scrollbarRect = scrollbarGo.GetComponent<RectTransform>();
        scrollbarRect.anchorMin = new Vector2(1f, 0f);
        scrollbarRect.anchorMax = new Vector2(1f, 1f);
        scrollbarRect.pivot = new Vector2(1f, 0.5f);
        scrollbarRect.anchoredPosition = Vector2.zero;
        scrollbarRect.sizeDelta = new Vector2(12f, 0f);
        Image trackImg = scrollbarGo.AddComponent<Image>();
        trackImg.color = new Color(0.910f, 0.875f, 0.808f, 0.75f);

        GameObject slidingArea = CreateUiObject("SlidingArea", scrollbarRect);
        StretchFull(slidingArea.GetComponent<RectTransform>());
        GameObject handleGo = CreateUiObject("Handle", slidingArea.GetComponent<RectTransform>());
        StretchFull(handleGo.GetComponent<RectTransform>());
        Image handleImg = handleGo.AddComponent<Image>();
        handleImg.color = AccentGoldColor;

        Scrollbar scrollbar = scrollbarGo.AddComponent<Scrollbar>();
        scrollbar.targetGraphic = handleImg;
        scrollbar.handleRect = handleGo.GetComponent<RectTransform>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        scrollRect.verticalScrollbar = scrollbar;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        // Outer sepia border on top of header & body edges
        CreateSlicedImage("WindowBorder", windowRect, cardBorderSprite, SepiaBorderColor);

        logView.BindReferences(overlayGo, backdropBtn, closeBtn, scrollRect, contentRect, itemTemplateGo, emptyHint.gameObject);
        overlayGo.SetActive(false);
        return logView;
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

    private static Image CreateSlicedOrSimpleImage(string name, RectTransform parent, Sprite sprite, Color color)
    {
        GameObject go = CreateUiObject(name, parent);
        StretchFull(go.GetComponent<RectTransform>());
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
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

    private static Image CreateRuleLine(string name, RectTransform parent, bool isTop, float height, Color color)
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

    private static void AttachButtonSound(Button button, SoundKey soundKey)
    {
        if (button == null || soundKey == SoundKey.None) return;
        UI_ButtonSound buttonSound = button.gameObject.GetComponent<UI_ButtonSound>();
        if (buttonSound == null) buttonSound = button.gameObject.AddComponent<UI_ButtonSound>();

        SerializedObject so = new SerializedObject(buttonSound);
        SerializedProperty prop = so.FindProperty("soundKey");
        if (prop != null)
        {
            prop.intValue = (int)soundKey;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        UnityEventTools.AddPersistentListener(button.onClick, buttonSound.Play);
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
