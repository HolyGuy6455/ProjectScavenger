using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scavenger.Audio;
using Scavenger.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Generates ShopOfferCard.prefab, ShopPanel.prefab, and ShopPreview.unity
/// featuring a tilted Clipboard, left-protruding Notebook Index Tabs, and a detached Thermal Receipt Checkout Bar.
/// </summary>
public static class ShopPanelPrefabBuilder
{
    public const string CardPrefabAssetPath = "Assets/Resources/UIPrefabs/Node/ShopOfferCard.prefab";
    public const string PrefabAssetPath = "Assets/Resources/UIPrefabs/Panels/ShopPanel.prefab";
    public const string PreviewScenePath = "Assets/Scenes/Previews/ShopPreview.unity";

    private const string BackButtonPrefabPath = "Assets/Resources/UIPrefabs/Node/BackButton.prefab";
    private const string ScreenTitleBannerPrefabPath = "Assets/Resources/UIPrefabs/Node/ScreenTitleBanner.prefab";
    private const string UserCurrencyBadgePrefabPath = "Assets/Resources/UIPrefabs/Node/UserCurrencyBadge.prefab";

    private const string BackArtPath = "Assets/Art/UI/Shop/Convenience_back.png";
    private const string FrontArtPath = "Assets/Art/UI/Shop/Convenience_front.png";
    private const string NpcArtPath = "Assets/Art/UI/Shop/Convenience_npc.png";
    private const string ClockArtPath = "Assets/Art/UI/Shop/Icon_Clock.png";
    private const string CoinSpritePath = "UserCurrency/15_23";

    private const string BodyFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/NanumGothic SDF.asset";
    private const string BoldFontPath = "Assets/TextMesh Pro/Fonts/NotoSansKR-ExtraBold SDF.asset";
    private const string TitleFontPath = "Assets/TextMesh Pro/Fonts/Paperlogy-8ExtraBold SDF.asset";

    // Analog paper, clipboard wood, and espresso palette
    private static readonly Color BackdropColor = new Color(0.118f, 0.106f, 0.098f, 1f);
    private static readonly Color ClipboardWoodColor = new Color(0.478f, 0.357f, 0.243f, 1f);      // #7A5B3E
    private static readonly Color ClipboardEdgeColor = new Color(0.333f, 0.239f, 0.157f, 1f);      // #553D28
    private static readonly Color MetalClipColor = new Color(0.737f, 0.718f, 0.682f, 1f);          // #BCB7AE
    private static readonly Color MetalClipEdgeColor = new Color(0.431f, 0.412f, 0.376f, 1f);      // #6E6960
    private static readonly Color BackSheetAColor = new Color(0.922f, 0.886f, 0.820f, 1f);         // #EBE2D1
    private static readonly Color BackSheetBColor = new Color(0.953f, 0.925f, 0.878f, 1f);         // #F3ECE0
    private static readonly Color PaperSheetColor = new Color(0.988f, 0.976f, 0.953f, 0.98f);      // #FCF9F3
    private static readonly Color ReceiptPaperColor = new Color(0.894f, 0.902f, 0.914f, 0.99f);    // #E4E6E9 cool thermal grey
    private static readonly Color ReceiptBorderColor = new Color(0.45f, 0.48f, 0.52f, 0.50f);
    private static readonly Color ReceiptShadowColor = new Color(0.08f, 0.09f, 0.11f, 0.36f);
    private static readonly Color ReceiptInkColor = new Color(0.137f, 0.153f, 0.176f, 1f);         // #23272D
    private static readonly Color ReceiptMutedInkColor = new Color(0.306f, 0.329f, 0.369f, 1f);    // #4E545E
    private static readonly Color ReceiptClearBgColor = new Color(0.949f, 0.957f, 0.969f, 1f);     // #F2F4F7
    private static readonly Color WarmCreamColor = new Color(0.957f, 0.929f, 0.878f, 1f);          // #F4EDE0
    private static readonly Color IvoryActiveColor = new Color(0.980f, 0.965f, 0.933f, 1f);        // #FAF6EE
    private static readonly Color TabInactiveColor = new Color(0.886f, 0.839f, 0.753f, 1f);        // #E2D6C0
    private static readonly Color KraftGoldColor = new Color(0.922f, 0.827f, 0.600f, 1f);          // #EBD399
    private static readonly Color MaskingTapeColor = new Color(0.933f, 0.863f, 0.686f, 0.78f);     // Translucent kraft tape
    private static readonly Color EspressoInkColor = new Color(0.169f, 0.125f, 0.090f, 1f);        // #2B2017
    private static readonly Color EspressoDarkColor = new Color(0.251f, 0.208f, 0.173f, 1f);       // #40352C
    private static readonly Color UmberMutedColor = new Color(0.420f, 0.357f, 0.306f, 1f);         // #6B5B4E
    private static readonly Color TaupeHintColor = new Color(0.557f, 0.486f, 0.420f, 1f);          // #8E7C6B
    private static readonly Color SepiaBorderColor = new Color(0.447f, 0.369f, 0.278f, 0.27f);     // #725E4745
    private static readonly Color ShadowTintColor = new Color(0.11f, 0.08f, 0.05f, 0.28f);
    private static readonly Color OliveGreenColor = new Color(0.318f, 0.467f, 0.267f, 1f);         // #517744
    private static readonly Color SoftSageBgColor = new Color(0.890f, 0.925f, 0.851f, 1f);         // #E3ECD9
    private static readonly Color StampCrimsonColor = new Color(0.698f, 0.278f, 0.278f, 1f);       // #B24747

    private static Sprite _roundedUiSprite;

    [MenuItem("Tools/Shop/Rebuild Shop Prefabs Only", priority = 19)]
    public static void RebuildPrefabsOnly()
    {
        GameObject panelPrefab = RebuildPrefabsInternal();
        if (panelPrefab == null) return;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ShopPanelPrefabBuilder] Rebuilt prefabs '{CardPrefabAssetPath}' and '{PrefabAssetPath}'.");
    }

    [MenuItem("Tools/Shop/Rebuild Shop Panel Preview Prefab & Scene", priority = 20)]
    public static void RebuildAll()
    {
        GameObject panelPrefab = RebuildPrefabsInternal();
        if (panelPrefab == null) return;

        BuildAndSavePreviewScene(panelPrefab);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ShopPanelPrefabBuilder] Rebuilt '{CardPrefabAssetPath}', '{PrefabAssetPath}', and '{PreviewScenePath}'.");
    }

    private static GameObject RebuildPrefabsInternal()
    {
        EnsureSpriteImport(BackArtPath);
        EnsureSpriteImport(FrontArtPath);
        EnsureSpriteImport(NpcArtPath);
        EnsureSpriteImport(ClockArtPath);

        _roundedUiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        TMP_FontAsset bodyFont = LoadFont(BodyFontPath);
        TMP_FontAsset boldFont = LoadFont(BoldFontPath, bodyFont);
        TMP_FontAsset titleFont = LoadFont(TitleFontPath, boldFont);

        GameObject cardPrefabGo = BuildAndSaveCardPrefab(titleFont, boldFont, bodyFont);
        if (cardPrefabGo == null) return null;

        ShopOfferCardView cardPrefab = cardPrefabGo.GetComponent<ShopOfferCardView>();
        return BuildAndSavePanelPrefab(cardPrefab, titleFont, boldFont, bodyFont);
    }

    public static GameObject BuildAndSaveCardPrefab(TMP_FontAsset titleFont, TMP_FontAsset boldFont, TMP_FontAsset bodyFont)
    {
        EnsureDirectoryForAsset(CardPrefabAssetPath);

        GameObject root = new GameObject("ShopOfferCard", typeof(RectTransform));
        try
        {
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(244f, 244f);

            CanvasGroup cg = root.AddComponent<CanvasGroup>();
            Image bg = root.AddComponent<Image>();
            ApplySlicedSprite(bg, WarmCreamColor);

            Outline cardOutline = root.AddComponent<Outline>();
            cardOutline.effectColor = SepiaBorderColor;
            cardOutline.effectDistance = new Vector2(1.2f, -1.2f);

            Button cardBtn = root.AddComponent<Button>();
            ShopOfferCardView cardView = root.AddComponent<ShopOfferCardView>();

            // Left category stripe
            GameObject stripeGo = CreateUiObject("AccentStripe", rt);
            RectTransform stripeRt = stripeGo.GetComponent<RectTransform>();
            stripeRt.anchorMin = new Vector2(0f, 0f);
            stripeRt.anchorMax = new Vector2(0f, 1f);
            stripeRt.pivot = new Vector2(0f, 0.5f);
            stripeRt.anchoredPosition = Vector2.zero;
            stripeRt.sizeDelta = new Vector2(5f, 0f);
            Image stripeImg = stripeGo.AddComponent<Image>();
            stripeImg.color = OliveGreenColor;
            stripeImg.raycastTarget = false;

            // Top-left compact item info button
            GameObject infoBtnGo = CreateUiObject("InfoButton", rt);
            RectTransform infoRt = infoBtnGo.GetComponent<RectTransform>();
            infoRt.anchorMin = new Vector2(0f, 1f);
            infoRt.anchorMax = new Vector2(0f, 1f);
            infoRt.pivot = new Vector2(0f, 1f);
            infoRt.anchoredPosition = new Vector2(10f, -10f);
            infoRt.sizeDelta = new Vector2(26f, 26f);
            Image infoBg = infoBtnGo.AddComponent<Image>();
            ApplySlicedSprite(infoBg, EspressoDarkColor);
            infoBtnGo.AddComponent<Button>();
            UI_ItemInfoButton itemInfoBtn = infoBtnGo.AddComponent<UI_ItemInfoButton>();
            TextMeshProUGUI infoLbl = CreateTmpText("Label", infoRt, boldFont, 15f, IvoryActiveColor, TextAlignmentOptions.Center);
            infoLbl.text = "i";
            StretchFull(infoLbl.rectTransform);

            // Upper-center large item icon box (160x160 ivory paper inset + bottom-left OwnedBadge)
            GameObject iconBox = CreateUiObject("IconBox", rt);
            RectTransform iconBoxRt = iconBox.GetComponent<RectTransform>();
            iconBoxRt.anchorMin = new Vector2(0.5f, 1f);
            iconBoxRt.anchorMax = new Vector2(0.5f, 1f);
            iconBoxRt.pivot = new Vector2(0.5f, 1f);
            iconBoxRt.anchoredPosition = new Vector2(0f, -10f);
            iconBoxRt.sizeDelta = new Vector2(160f, 160f);
            Image iconBoxBg = iconBox.AddComponent<Image>();
            ApplySlicedSprite(iconBoxBg, PaperSheetColor);
            iconBoxBg.raycastTarget = false;
            Outline iconOutline = iconBox.AddComponent<Outline>();
            iconOutline.effectColor = SepiaBorderColor;
            iconOutline.effectDistance = new Vector2(1f, -1f);

            GameObject iconImgGo = CreateUiObject("IconImage", iconBoxRt);
            RectTransform iconImgRt = iconImgGo.GetComponent<RectTransform>();
            StretchFull(iconImgRt);
            iconImgRt.offsetMin = new Vector2(6f, 6f);
            iconImgRt.offsetMax = new Vector2(-6f, -6f);
            Image itemIcon = iconImgGo.AddComponent<Image>();
            itemIcon.preserveAspect = true;
            itemIcon.raycastTarget = false;

            GameObject ownedBadgeGo = CreateUiObject("OwnedBadge", iconBoxRt);
            RectTransform ownedBadgeRt = ownedBadgeGo.GetComponent<RectTransform>();
            ownedBadgeRt.anchorMin = new Vector2(0f, 0f);
            ownedBadgeRt.anchorMax = new Vector2(0f, 0f);
            ownedBadgeRt.pivot = new Vector2(0f, 0f);
            ownedBadgeRt.anchoredPosition = new Vector2(5f, 5f);
            ownedBadgeRt.sizeDelta = new Vector2(0f, 24f);
            Image ownedBadgeBg = ownedBadgeGo.AddComponent<Image>();
            ApplySlicedSprite(ownedBadgeBg, new Color(0.988f, 0.976f, 0.953f, 0.88f));
            ownedBadgeBg.raycastTarget = false;
            HorizontalLayoutGroup ownedHlg = ownedBadgeGo.AddComponent<HorizontalLayoutGroup>();
            ownedHlg.padding = new RectOffset(7, 7, 2, 2);
            ownedHlg.childAlignment = TextAnchor.MiddleLeft;
            ownedHlg.childControlWidth = true;
            ownedHlg.childControlHeight = false;
            ownedHlg.childForceExpandWidth = false;
            ownedHlg.childForceExpandHeight = false;
            ContentSizeFitter ownedFit = ownedBadgeGo.AddComponent<ContentSizeFitter>();
            ownedFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            ownedFit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            TextMeshProUGUI ownedLbl = CreateTmpText("OwnedText", ownedBadgeRt, bodyFont, 15f, UmberMutedColor, TextAlignmentOptions.MidlineLeft);
            ownedLbl.textWrappingMode = TextWrappingModes.NoWrap;
            ownedLbl.rectTransform.sizeDelta = new Vector2(0f, 22f);
            ownedLbl.text = "보유 0";

            // Single MetaRow between IconBox (bottom y=74) and QuantityBar (top y=34): TitleText (left) + PriceRow (right)
            TextMeshProUGUI titleLbl = CreateTmpText("TitleText", rt, boldFont, 18.5f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            titleLbl.textWrappingMode = TextWrappingModes.NoWrap;
            titleLbl.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform titleRt = titleLbl.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0f);
            titleRt.anchorMax = new Vector2(0f, 0f);
            titleRt.pivot = new Vector2(0f, 0.5f);
            titleRt.anchoredPosition = new Vector2(12f, 54f);
            titleRt.sizeDelta = new Vector2(136f, 32f);
            titleLbl.text = "아이템 이름";

            GameObject priceRow = CreateUiObject("PriceRow", rt);
            RectTransform priceRowRt = priceRow.GetComponent<RectTransform>();
            priceRowRt.anchorMin = new Vector2(1f, 0f);
            priceRowRt.anchorMax = new Vector2(1f, 0f);
            priceRowRt.pivot = new Vector2(1f, 0.5f);
            priceRowRt.anchoredPosition = new Vector2(-10f, 54f);
            priceRowRt.sizeDelta = new Vector2(92f, 32f);

            HorizontalLayoutGroup priceHlg = priceRow.AddComponent<HorizontalLayoutGroup>();
            priceHlg.spacing = 4f;
            priceHlg.childAlignment = TextAnchor.MiddleRight;
            priceHlg.childControlWidth = false;
            priceHlg.childControlHeight = false;
            priceHlg.childForceExpandWidth = false;
            priceHlg.childForceExpandHeight = false;

            GameObject coinGo = CreateUiObject("CoinIcon", priceRowRt);
            RectTransform coinRt = coinGo.GetComponent<RectTransform>();
            coinRt.sizeDelta = new Vector2(20f, 20f);
            Image coinIcon = coinGo.AddComponent<Image>();
            coinIcon.sprite = Resources.Load<Sprite>(CoinSpritePath);
            coinIcon.preserveAspect = true;
            coinIcon.raycastTarget = false;

            TextMeshProUGUI priceLbl = CreateTmpText("PriceText", priceRowRt, titleFont, 20.5f, EspressoInkColor, TextAlignmentOptions.MidlineRight);
            priceLbl.textWrappingMode = TextWrappingModes.NoWrap;
            priceLbl.rectTransform.sizeDelta = new Vector2(68f, 30f);
            ContentSizeFitter priceFit = priceLbl.gameObject.AddComponent<ContentSizeFitter>();
            priceFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            priceFit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            priceLbl.text = "100";

            // Bottom quantity/limit bar (hidden only when unselected unlimited card & available)
            GameObject qtyBar = CreateUiObject("QuantityBar", rt);
            RectTransform qtyBarRt = qtyBar.GetComponent<RectTransform>();
            qtyBarRt.anchorMin = new Vector2(0f, 0f);
            qtyBarRt.anchorMax = new Vector2(1f, 0f);
            qtyBarRt.pivot = new Vector2(0.5f, 0f);
            qtyBarRt.anchoredPosition = Vector2.zero;
            qtyBarRt.sizeDelta = new Vector2(0f, 34f);
            Image qtyBg = qtyBar.AddComponent<Image>();
            qtyBg.color = TabInactiveColor;
            qtyBg.raycastTarget = false;

            TextMeshProUGUI qtyLbl = CreateTmpText("QuantityText", qtyBarRt, boldFont, 17f, UmberMutedColor, TextAlignmentOptions.Center);
            qtyLbl.text = string.Empty;
            StretchFull(qtyLbl.rectTransform);
            qtyBar.SetActive(false);

            // Selection border (4 crisp olive-green edges, hidden when count == 0)
            GameObject borderGo = CreateUiObject("SelectionBorder", rt);
            RectTransform borderRt = borderGo.GetComponent<RectTransform>();
            StretchFull(borderRt);
            CreateBorderEdge("Top", borderRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 3f), OliveGreenColor);
            CreateBorderEdge("Bottom", borderRt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), OliveGreenColor);
            CreateBorderEdge("Left", borderRt, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(3f, 0f), OliveGreenColor);
            CreateBorderEdge("Right", borderRt, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(3f, 0f), OliveGreenColor);
            borderGo.SetActive(false);

            // Top-right '-' decrement stamp button (tilted -4 deg, hidden when count == 0)
            Button decBtn = CreatePillButton(
                "DecrementButton",
                rt,
                new Vector2(1f, 1f),
                new Vector2(-6f, -6f),
                new Vector2(36f, 36f),
                StampCrimsonColor,
                "-",
                titleFont,
                26f,
                IvoryActiveColor);
            RectTransform decRt = decBtn.GetComponent<RectTransform>();
            decRt.pivot = new Vector2(1f, 1f);
            decRt.localEulerAngles = new Vector3(0f, 0f, -4f);
            decBtn.gameObject.SetActive(false);

            cardView.BindReferences(
                cg,
                bg,
                cardBtn,
                decBtn,
                borderGo,
                stripeImg,
                itemIcon,
                itemInfoBtn,
                titleLbl,
                ownedLbl,
                coinIcon,
                priceLbl,
                qtyBg,
                qtyLbl);

            return PrefabUtility.SaveAsPrefabAsset(root, CardPrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static GameObject BuildAndSavePanelPrefab(
        ShopOfferCardView cardPrefab,
        TMP_FontAsset titleFont,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont)
    {
        EnsureDirectoryForAsset(PrefabAssetPath);

        Sprite backSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackArtPath);
        Sprite frontSprite = AssetDatabase.LoadAssetAtPath<Sprite>(FrontArtPath);
        Sprite npcSprite = AssetDatabase.LoadAssetAtPath<Sprite>(NpcArtPath);

        GameObject root = new GameObject("ShopPanel", typeof(RectTransform));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            StretchFull(rootRect);

            CanvasGroup panelCanvasGroup = root.AddComponent<CanvasGroup>();
            UI_Transition transition = root.AddComponent<UI_Transition>();
            UI_SceneMusic sceneMusic = root.AddComponent<UI_SceneMusic>();
            sceneMusic.ConfigureForEditor(SoundKey.ShopMusic, 0.5f, 0.5f);
            ShopPanelView view = root.AddComponent<ShopPanelView>();
            ShopPanel controller = root.AddComponent<ShopPanel>();
            controller.BindView(view);

            // 1. Backdrop fallback
            GameObject backdropGo = CreateUiObject("Backdrop", rootRect);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.AddComponent<Image>();
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = false;

            // 2. StageViewport (background group for UI_Transition)
            GameObject viewportGo = CreateUiObject("StageViewport", rootRect);
            RectTransform viewportRect = viewportGo.GetComponent<RectTransform>();
            StretchFull(viewportRect);
            viewportGo.AddComponent<RectMask2D>();
            CanvasGroup stageBgGroup = viewportGo.AddComponent<CanvasGroup>();

            GameObject stageRootGo = CreateUiObject("StageRoot", viewportRect);
            RectTransform stageRootRect = stageRootGo.GetComponent<RectTransform>();
            StretchFull(stageRootRect);
            stageRootRect.pivot = new Vector2(0.5f, 0.5f);
            AspectRatioFitter stageFitter = stageRootGo.AddComponent<AspectRatioFitter>();
            stageFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            stageFitter.aspectRatio = 1234f / 795f;

            CreateLayerImage("Convenience_Back", stageRootRect, backSprite, raycast: false);

            // Stationary NPC slot locked to normalized counter coordinates
            GameObject npcSlotGo = CreateUiObject("NpcSlot", stageRootRect);
            RectTransform npcSlotRect = npcSlotGo.GetComponent<RectTransform>();
            npcSlotRect.anchorMin = new Vector2(0.098f, -0.58f);
            npcSlotRect.anchorMax = new Vector2(0.503f, 0.87f);
            npcSlotRect.offsetMin = Vector2.zero;
            npcSlotRect.offsetMax = Vector2.zero;
            npcSlotRect.pivot = new Vector2(0.5f, 0.4f);

            Image npcImg = CreateLayerImage("Convenience_Npc", npcSlotRect, npcSprite, raycast: true);
            npcImg.preserveAspect = true;
            Button npcBtn = npcImg.gameObject.AddComponent<Button>();
            npcBtn.transition = Selectable.Transition.None;

            GameObject faceOverlayGo = CreateUiObject("FaceOverlay", npcImg.rectTransform);
            StretchFull(faceOverlayGo.GetComponent<RectTransform>());
            Image faceOverlayImg = faceOverlayGo.AddComponent<Image>();
            faceOverlayImg.preserveAspect = false;
            faceOverlayImg.raycastTarget = false;
            faceOverlayImg.enabled = false;

            CharacterPortraitView npcPortraitView = npcImg.gameObject.AddComponent<CharacterPortraitView>();
            npcPortraitView.BindReferences(npcSlotRect, npcImg, faceOverlayImg);
            npcPortraitView.SetPortrait("npc_shop", npcSprite, CharacterExpressionIds.Default);

            CreateLayerImage("Convenience_Front", stageRootRect, frontSprite, raycast: false);

            // 3. Shared Outgame Header
            InstantiateSharedHeader(
                rootRect,
                boldFont,
                out UserCurrencyBadge coinBadge,
                out TextMeshProUGUI coinAmountLbl,
                out Button toggleUiBtn,
                out TextMeshProUGUI toggleUiLbl);

            // 4. ShopOverlayRoot (toggleable via UI 숨기기)
            GameObject overlayGo = CreateUiObject("ShopOverlayRoot", rootRect);
            RectTransform overlayRect = overlayGo.GetComponent<RectTransform>();
            StretchFull(overlayRect);

            SpeechBubbleView speechBubble = BuildSpeechBubble(overlayRect);

            BuildClipboardAndReceiptShelf(
                overlayRect,
                titleFont,
                boldFont,
                bodyFont,
                out Button sellTabBtn,
                out Image sellTabBg,
                out TextMeshProUGUI sellTabLbl,
                out GameObject sellTabAccent,
                out Button buyTabBtn,
                out Image buyTabBg,
                out TextMeshProUGUI buyTabLbl,
                out GameObject buyTabAccent,
                out ScrollRect scrollRect,
                out RectTransform contentRoot,
                out TextMeshProUGUI summaryLbl,
                out TextMeshProUGUI detailLbl,
                out TextMeshProUGUI timerLbl,
                out Button clearBtn,
                out Image totalCoinImg,
                out TextMeshProUGUI totalLbl,
                out Button execBtn,
                out TextMeshProUGUI execLbl);

            Sprite clockSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ClockArtPath);

            view.BindReferences(
                coinBadge,
                coinAmountLbl,
                toggleUiBtn,
                toggleUiLbl,
                overlayGo,
                npcBtn,
                npcPortraitView,
                speechBubble,
                sellTabBtn,
                sellTabBg,
                sellTabLbl,
                sellTabAccent,
                buyTabBtn,
                buyTabBg,
                buyTabLbl,
                buyTabAccent,
                scrollRect,
                contentRoot,
                cardPrefab,
                boldFont,
                bodyFont,
                clockSprite,
                _roundedUiSprite,
                titleFont,
                summaryLbl,
                detailLbl,
                timerLbl,
                clearBtn,
                totalCoinImg,
                totalLbl,
                execBtn,
                execLbl);

            BindTransitionSerializedFields(transition, panelCanvasGroup, stageBgGroup);

            return PrefabUtility.SaveAsPrefabAsset(root, PrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static void BuildAndSavePreviewScene(GameObject shopPanelPrefab)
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

        GameObject canvasGo = new GameObject(
            "ShopPreviewCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelInstance = (GameObject)PrefabUtility.InstantiatePrefab(shopPanelPrefab, canvasGo.transform);
        ShopPanelView panelView = panelInstance.GetComponent<ShopPanelView>();

        GameObject driverGo = new GameObject("ShopPreviewDriver");
        ShopPanelPreviewDriver driver = driverGo.AddComponent<ShopPanelPreviewDriver>();
        driver.BindPanel(panelView);
        driver.PopulatePreview();
        Canvas.ForceUpdateCanvases();

        EnsureDirectoryForAsset(PreviewScenePath);
        EditorSceneManager.SaveScene(scene, PreviewScenePath);
    }

    private static void InstantiateSharedHeader(
        RectTransform parent,
        TMP_FontAsset boldFont,
        out UserCurrencyBadge coinBadge,
        out TextMeshProUGUI coinAmountLbl,
        out Button toggleUiBtn,
        out TextMeshProUGUI toggleUiLbl)
    {
        GameObject backAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BackButtonPrefabPath);
        if (backAsset != null)
        {
            GameObject backGo = (GameObject)PrefabUtility.InstantiatePrefab(backAsset, parent);
            RectTransform backRt = backGo.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0f, 1f);
            backRt.anchorMax = new Vector2(0f, 1f);
            backRt.pivot = new Vector2(0.5f, 0.5f);
            backRt.anchoredPosition = Vector2.zero;
            backRt.sizeDelta = Vector2.zero;
        }

        GameObject bannerAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ScreenTitleBannerPrefabPath);
        if (bannerAsset != null)
        {
            GameObject bannerGo = (GameObject)PrefabUtility.InstantiatePrefab(bannerAsset, parent);
            RectTransform bannerRt = bannerGo.GetComponent<RectTransform>();
            bannerRt.anchorMin = new Vector2(0f, 1f);
            bannerRt.anchorMax = new Vector2(0f, 1f);
            bannerRt.pivot = new Vector2(0f, 0.5f);
            bannerRt.anchoredPosition = new Vector2(380f, -70f);
            bannerRt.sizeDelta = new Vector2(420f, 76f);

            TextMeshProUGUI titleTmp = bannerGo.GetComponentInChildren<TextMeshProUGUI>(true);
            if (titleTmp != null)
                titleTmp.text = "편의점 상점";
        }

        coinBadge = null;
        coinAmountLbl = null;
        GameObject badgeAsset = AssetDatabase.LoadAssetAtPath<GameObject>(UserCurrencyBadgePrefabPath);
        if (badgeAsset != null)
        {
            GameObject badgeGo = (GameObject)PrefabUtility.InstantiatePrefab(badgeAsset, parent);
            RectTransform badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(0.5f, 0.5f);
            badgeRt.anchoredPosition = new Vector2(-460f, -84f);
            badgeRt.sizeDelta = new Vector2(800f, 90f);

            coinAmountLbl = badgeGo.GetComponentsInChildren<TextMeshProUGUI>(true)
                .FirstOrDefault(t => t.gameObject.name == "amount_cash");
            if (coinAmountLbl != null)
                coinBadge = coinAmountLbl.GetComponent<UserCurrencyBadge>();
        }

        toggleUiBtn = CreatePillButton(
            "ToggleUiButton",
            parent,
            new Vector2(0f, 1f),
            new Vector2(24f, -158f),
            new Vector2(124f, 38f),
            WarmCreamColor,
            "UI 숨기기",
            boldFont,
            16f,
            EspressoInkColor,
            out toggleUiLbl);
        RectTransform toggleRt = toggleUiBtn.GetComponent<RectTransform>();
        toggleRt.pivot = new Vector2(0f, 1f);
        Outline toggleOutline = toggleUiBtn.gameObject.AddComponent<Outline>();
        toggleOutline.effectColor = SepiaBorderColor;
        toggleOutline.effectDistance = new Vector2(1f, -1f);
    }

    private static SpeechBubbleView BuildSpeechBubble(RectTransform parent)
    {
        GameObject anchorGo = CreateUiObject("SpeechBubbleAnchor", parent);
        RectTransform anchorRt = anchorGo.GetComponent<RectTransform>();
        anchorRt.anchorMin = new Vector2(0.025f, 0.032f);
        anchorRt.anchorMax = new Vector2(0.495f, 0.032f);
        anchorRt.pivot = new Vector2(0.5f, 0f);
        anchorRt.anchoredPosition = Vector2.zero;
        anchorRt.sizeDelta = Vector2.zero;
        anchorRt.localScale = new Vector3(0.76f, 0.76f, 1f);

        GameObject bubblePrefab = SpeechBubblePrefabBuilder.EnsurePrefabExists();
        GameObject bubbleGo = (GameObject)PrefabUtility.InstantiatePrefab(bubblePrefab, anchorRt);
        bubbleGo.name = "SpeechBubble";

        RectTransform bubbleRt = bubbleGo.GetComponent<RectTransform>();
        bubbleRt.anchorMin = new Vector2(0.5f, 0f);
        bubbleRt.anchorMax = new Vector2(0.5f, 0f);
        bubbleRt.pivot = new Vector2(0.5f, 0f);
        bubbleRt.anchoredPosition = Vector2.zero;
        bubbleRt.localScale = Vector3.one;

        SpeechBubbleView bubbleView = bubbleGo.GetComponent<SpeechBubbleView>();
        bubbleView.ConfigureLayoutBounds(minW: 560f, maxW: 1120f, minH: 148f, maxH: 260f, margin: 32f);
        bubbleView.ShowImmediate(
            "어서 오세요~ 오늘은 별 일 없었나요?",
            speakerName: "편의점 점장",
            showNextIndicator: false,
            playPopIn: false);
        bubbleView.SetTailVisible(true);
        bubbleView.SetTailOffsetX(100f);

        return bubbleView;
    }

    private static void BuildClipboardAndReceiptShelf(
        RectTransform parent,
        TMP_FontAsset titleFont,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out Button sellTabBtn,
        out Image sellTabBg,
        out TextMeshProUGUI sellTabLbl,
        out GameObject sellTabAccent,
        out Button buyTabBtn,
        out Image buyTabBg,
        out TextMeshProUGUI buyTabLbl,
        out GameObject buyTabAccent,
        out ScrollRect scrollRect,
        out RectTransform contentRoot,
        out TextMeshProUGUI summaryLbl,
        out TextMeshProUGUI detailLbl,
        out TextMeshProUGUI timerLbl,
        out Button clearBtn,
        out Image totalCoinImg,
        out TextMeshProUGUI totalLbl,
        out Button execBtn,
        out TextMeshProUGUI execLbl)
    {
        GameObject shelf = CreateUiObject("ShelfPanel", parent);
        RectTransform shelfRt = shelf.GetComponent<RectTransform>();
        shelfRt.anchorMin = new Vector2(0.538f, 0.042f);
        shelfRt.anchorMax = new Vector2(0.972f, 0.828f);
        shelfRt.offsetMin = Vector2.zero;
        shelfRt.offsetMax = Vector2.zero;

        // 1. Clipboard Hardboard + Staggered Backing Sheets (top margin leaves room for contained clip)
        GameObject clipboard = CreateUiObject("ClipboardBackdrop", shelfRt);
        RectTransform clipBoardRt = clipboard.GetComponent<RectTransform>();
        StretchFull(clipBoardRt);
        clipBoardRt.offsetMin = new Vector2(-14f, -6f);
        clipBoardRt.offsetMax = new Vector2(14f, 12f);
        clipBoardRt.localEulerAngles = new Vector3(0f, 0f, 1.3f);

        Image boardImg = clipboard.AddComponent<Image>();
        ApplySlicedSprite(boardImg, ClipboardWoodColor);
        boardImg.raycastTarget = false;
        Outline boardOutline = clipboard.AddComponent<Outline>();
        boardOutline.effectColor = ClipboardEdgeColor;
        boardOutline.effectDistance = new Vector2(2f, -2f);
        AddSoftShadow(clipboard, new Vector2(6f, -10f));

        // Staggered backing A4 sheets inside the clipboard
        CreateBackingSheet("BackSheetA", clipBoardRt, BackSheetAColor, -1.9f, new Vector2(12f, 20f), new Vector2(-12f, -50f));
        CreateBackingSheet("BackSheetB", clipBoardRt, BackSheetBColor, 1.0f, new Vector2(12f, 18f), new Vector2(-12f, -48f));

        // 2. Paper Assembly (left-protruding Notebook Index Tabs + Main Ivory Paper Sheet)
        GameObject paperAssembly = CreateUiObject("PaperAssembly", shelfRt);
        RectTransform assemblyRt = paperAssembly.GetComponent<RectTransform>();
        StretchFull(assemblyRt);
        assemblyRt.offsetMin = new Vector2(0f, 114f);
        assemblyRt.offsetMax = new Vector2(0f, -44f);
        assemblyRt.localEulerAngles = new Vector3(0f, 0f, 0.5f);

        // 2a. Left-protruding Notebook Index Tabs (rendered behind MainPaperSheet edge)
        GameObject indexTabsRoot = CreateUiObject("IndexTabsRoot", assemblyRt);
        RectTransform tabsRootRt = indexTabsRoot.GetComponent<RectTransform>();
        StretchFull(tabsRootRt);

        BuildNotebookIndexTab("SellTab", tabsRootRt, -172f, -60f, "매\n각", false, boldFont,
            out sellTabBtn, out sellTabBg, out sellTabLbl, out sellTabAccent);
        BuildNotebookIndexTab("BuyTab", tabsRootRt, -28f, -74f, "매\n입", true, boldFont,
            out buyTabBtn, out buyTabBg, out buyTabLbl, out buyTabAccent);

        // 2b. Main Ivory Paper Sheet
        GameObject mainSheet = CreateUiObject("MainPaperSheet", assemblyRt);
        RectTransform sheetRt = mainSheet.GetComponent<RectTransform>();
        StretchFull(sheetRt);

        Image sheetBg = mainSheet.AddComponent<Image>();
        ApplySlicedSprite(sheetBg, PaperSheetColor);
        sheetBg.raycastTarget = true;
        Outline sheetOutline = mainSheet.AddComponent<Outline>();
        sheetOutline.effectColor = SepiaBorderColor;
        sheetOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(mainSheet, new Vector2(3f, -5f));

        // Compact ledger title strip (leaves room under top metal clip)
        GameObject ledgerHeader = CreateUiObject("LedgerHeader", sheetRt);
        RectTransform headerRt = ledgerHeader.GetComponent<RectTransform>();
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.anchoredPosition = new Vector2(0f, -14f);
        headerRt.sizeDelta = new Vector2(-36f, 28f);

        TextMeshProUGUI ledgerLeft = CreateTmpText("LedgerTitle", headerRt, boldFont, 15f, EspressoDarkColor, TextAlignmentOptions.MidlineLeft);
        ledgerLeft.text = "24H 편의점 거래 시세표";
        StretchFull(ledgerLeft.rectTransform);

        TextMeshProUGUI ledgerRight = CreateTmpText("LedgerCode", headerRt, bodyFont, 12f, TaupeHintColor, TextAlignmentOptions.MidlineRight);
        ledgerRight.text = "CONVENIENCE LEDGER";
        StretchFull(ledgerRight.rectTransform);

        CreateRuleLine("HeaderDivider", headerRt, isTop: false, height: 1.5f, SepiaBorderColor);

        // 2c. Offer ScrollView with Stencil Mask (clips cleanly along tilted paper bounds)
        GameObject scrollGo = CreateUiObject("OfferScrollView", sheetRt);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(14f, 12f);
        scrollRt.offsetMax = new Vector2(-14f, -48f);

        scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 32f;

        GameObject viewportGo = CreateUiObject("Viewport", scrollRt);
        RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
        StretchFull(viewportRt);
        Image viewportMaskImg = viewportGo.AddComponent<Image>();
        viewportMaskImg.color = Color.white;
        viewportMaskImg.raycastTarget = true;
        Mask viewportMask = viewportGo.AddComponent<Mask>();
        viewportMask.showMaskGraphic = false;

        GameObject contentGo = CreateUiObject("Content", viewportRt);
        contentRoot = contentGo.GetComponent<RectTransform>();
        contentRoot.anchorMin = new Vector2(0f, 1f);
        contentRoot.anchorMax = new Vector2(1f, 1f);
        contentRoot.pivot = new Vector2(0.5f, 1f);
        contentRoot.anchoredPosition = Vector2.zero;
        contentRoot.sizeDelta = Vector2.zero;

        VerticalLayoutGroup contentVlg = contentGo.AddComponent<VerticalLayoutGroup>();
        contentVlg.padding = new RectOffset(6, 8, 6, 12);
        contentVlg.spacing = 10f;
        contentVlg.childControlWidth = true;
        contentVlg.childControlHeight = true;
        contentVlg.childForceExpandWidth = true;
        contentVlg.childForceExpandHeight = false;

        ContentSizeFitter fitter = contentGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRt;
        scrollRect.content = contentRoot;

        // 3. Top Metallic Clip rendered ABOVE the paper sheets & contained inside clipboard top margin
        BuildMetalClipAssembly(shelfRt);

        // 4. Detached Thermal Receipt Checkout Bar (opposite tilt -1.0 deg)
        BuildDetachedReceiptBar(
            shelfRt,
            titleFont,
            boldFont,
            bodyFont,
            out summaryLbl,
            out detailLbl,
            out timerLbl,
            out clearBtn,
            out totalCoinImg,
            out totalLbl,
            out execBtn,
            out execLbl);
    }

    private static void BuildNotebookIndexTab(
        string name,
        RectTransform parent,
        float yOffset,
        float xOffset,
        string verticalLabel,
        bool initiallyActive,
        TMP_FontAsset boldFont,
        out Button btn,
        out Image bg,
        out TextMeshProUGUI lbl,
        out GameObject accentBar)
    {
        GameObject tabGo = CreateUiObject(name, parent);
        RectTransform tabRt = tabGo.GetComponent<RectTransform>();
        tabRt.anchorMin = new Vector2(0f, 1f);
        tabRt.anchorMax = new Vector2(0f, 1f);
        tabRt.pivot = new Vector2(0f, 1f);
        tabRt.anchoredPosition = new Vector2(xOffset, yOffset);
        tabRt.sizeDelta = new Vector2(82f, 134f);

        bg = tabGo.AddComponent<Image>();
        ApplySlicedSprite(bg, initiallyActive ? PaperSheetColor : TabInactiveColor);
        Outline tabOutline = tabGo.AddComponent<Outline>();
        tabOutline.effectColor = SepiaBorderColor;
        tabOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(tabGo, new Vector2(-2f, -3f));
        btn = tabGo.AddComponent<Button>();

        // Left kraft gold vertical indicator strip
        GameObject stripGo = CreateUiObject("ActiveKraftStrip", tabRt);
        RectTransform stripRt = stripGo.GetComponent<RectTransform>();
        stripRt.anchorMin = new Vector2(0f, 0f);
        stripRt.anchorMax = new Vector2(0f, 1f);
        stripRt.pivot = new Vector2(0f, 0.5f);
        stripRt.anchoredPosition = Vector2.zero;
        stripRt.sizeDelta = new Vector2(8f, 0f);
        Image stripImg = stripGo.AddComponent<Image>();
        stripImg.color = KraftGoldColor;
        stripImg.raycastTarget = false;
        stripGo.SetActive(initiallyActive);
        accentBar = stripGo;

        lbl = CreateTmpText("Label", tabRt, boldFont, 26f, EspressoInkColor, TextAlignmentOptions.Center);
        lbl.lineSpacing = 4f;
        lbl.text = verticalLabel;
        RectTransform lblRt = lbl.rectTransform;
        lblRt.anchorMin = Vector2.zero;
        lblRt.anchorMax = Vector2.one;
        lblRt.offsetMin = new Vector2(10f, 6f);
        lblRt.offsetMax = new Vector2(-10f, -6f);
    }

    private static void BuildMetalClipAssembly(RectTransform shelfRt)
    {
        GameObject clipRoot = CreateUiObject("MetalClip", shelfRt);
        RectTransform clipRt = clipRoot.GetComponent<RectTransform>();
        clipRt.anchorMin = new Vector2(0.5f, 1f);
        clipRt.anchorMax = new Vector2(0.5f, 1f);
        clipRt.pivot = new Vector2(0.5f, 1f);
        clipRt.anchoredPosition = new Vector2(0f, 4f);
        clipRt.sizeDelta = new Vector2(196f, 54f);
        clipRt.localEulerAngles = new Vector3(0f, 0f, 1.3f);

        // Top arch with hanging hole (contained inside top brown clipboard margin)
        GameObject archGo = CreateUiObject("ClipArch", clipRt);
        RectTransform archRt = archGo.GetComponent<RectTransform>();
        archRt.anchorMin = new Vector2(0.5f, 1f);
        archRt.anchorMax = new Vector2(0.5f, 1f);
        archRt.pivot = new Vector2(0.5f, 1f);
        archRt.anchoredPosition = Vector2.zero;
        archRt.sizeDelta = new Vector2(96f, 30f);
        Image archImg = archGo.AddComponent<Image>();
        ApplySlicedSprite(archImg, MetalClipColor);
        archImg.raycastTarget = false;
        Outline archOutline = archGo.AddComponent<Outline>();
        archOutline.effectColor = MetalClipEdgeColor;
        archOutline.effectDistance = new Vector2(1.5f, -1.5f);

        GameObject holeGo = CreateUiObject("HangingHole", archRt);
        RectTransform holeRt = holeGo.GetComponent<RectTransform>();
        holeRt.anchorMin = new Vector2(0.5f, 0.5f);
        holeRt.anchorMax = new Vector2(0.5f, 0.5f);
        holeRt.pivot = new Vector2(0.5f, 0.5f);
        holeRt.anchoredPosition = new Vector2(0f, 2f);
        holeRt.sizeDelta = new Vector2(12f, 12f);
        Image holeImg = holeGo.AddComponent<Image>();
        ApplySlicedSprite(holeImg, new Color(0.22f, 0.18f, 0.15f, 1f));
        holeImg.raycastTarget = false;

        // Wide clamp bar clamping the top edge of MainPaperSheet
        GameObject barGo = CreateUiObject("ClampBar", clipRt);
        RectTransform barRt = barGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0.5f, 0f);
        barRt.anchorMax = new Vector2(0.5f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = Vector2.zero;
        barRt.sizeDelta = new Vector2(192f, 26f);
        Image barImg = barGo.AddComponent<Image>();
        ApplySlicedSprite(barImg, MetalClipColor);
        barImg.raycastTarget = false;
        Outline barOutline = barGo.AddComponent<Outline>();
        barOutline.effectColor = MetalClipEdgeColor;
        barOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(barGo, new Vector2(0f, -4f));

        // Subtle metallic highlight stripe
        CreateRuleLine("ClampHighlight", barRt, isTop: true, height: 3f, new Color(1f, 1f, 1f, 0.45f));
    }

    private static void BuildDetachedReceiptBar(
        RectTransform parent,
        TMP_FontAsset titleFont,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out TextMeshProUGUI summaryLbl,
        out TextMeshProUGUI detailLbl,
        out TextMeshProUGUI timerLbl,
        out Button clearBtn,
        out Image totalCoinImg,
        out TextMeshProUGUI totalLbl,
        out Button execBtn,
        out TextMeshProUGUI execLbl)
    {
        GameObject receiptGo = CreateUiObject("ReceiptCheckoutBar", parent);
        RectTransform rt = receiptGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, -4f);
        rt.sizeDelta = new Vector2(-8f, 108f);
        rt.localEulerAngles = new Vector3(0f, 0f, -1.0f);

        Image bg = receiptGo.AddComponent<Image>();
        ApplySlicedSprite(bg, ReceiptPaperColor);
        bg.raycastTarget = true;
        Outline receiptOutline = receiptGo.AddComponent<Outline>();
        receiptOutline.effectColor = ReceiptBorderColor;
        receiptOutline.effectDistance = new Vector2(1.5f, -1.5f);
        Shadow receiptShadow = receiptGo.AddComponent<Shadow>();
        receiptShadow.effectColor = ReceiptShadowColor;
        receiptShadow.effectDistance = new Vector2(4f, -8f);

        // Top-center translucent masking tape pin
        CreateMaskingTape("ReceiptTapePin", rt, new Vector2(0.5f, 1f), new Vector2(0f, 2f), new Vector2(68f, 16f), 3f);

        // Receipt header row
        TextMeshProUGUI receiptCode = CreateTmpText("ReceiptHeaderCode", rt, boldFont, 13.5f, ReceiptMutedInkColor, TextAlignmentOptions.MidlineLeft);
        RectTransform codeRt = receiptCode.rectTransform;
        codeRt.anchorMin = new Vector2(0f, 1f);
        codeRt.anchorMax = new Vector2(0.55f, 1f);
        codeRt.pivot = new Vector2(0f, 1f);
        codeRt.anchoredPosition = new Vector2(18f, -5f);
        codeRt.sizeDelta = new Vector2(-18f, 20f);
        receiptCode.text = "24H CONVENIENCE  //  RECEIPT";

        TextMeshProUGUI receiptNo = CreateTmpText("ReceiptSerialNo", rt, boldFont, 13.5f, ReceiptMutedInkColor, TextAlignmentOptions.MidlineRight);
        RectTransform serialRt = receiptNo.rectTransform;
        serialRt.anchorMin = new Vector2(0.5f, 1f);
        serialRt.anchorMax = new Vector2(1f, 1f);
        serialRt.pivot = new Vector2(1f, 1f);
        serialRt.anchoredPosition = new Vector2(-18f, -5f);
        serialRt.sizeDelta = new Vector2(-18f, 20f);
        receiptNo.text = "NO. 0024";
        timerLbl = null;

        // Dashed tear line
        TextMeshProUGUI dashLine = CreateTmpText("DashedTearLine", rt, boldFont, 14f, new Color(0.306f, 0.329f, 0.369f, 0.55f), TextAlignmentOptions.Center);
        dashLine.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform dashRt = dashLine.rectTransform;
        dashRt.anchorMin = new Vector2(0f, 1f);
        dashRt.anchorMax = new Vector2(1f, 1f);
        dashRt.pivot = new Vector2(0.5f, 1f);
        dashRt.anchoredPosition = new Vector2(0f, -24f);
        dashRt.sizeDelta = new Vector2(-28f, 14f);
        dashLine.text = "- - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -";

        // Left: summary + detail
        summaryLbl = CreateTmpText("SelectionSummaryText", rt, boldFont, 18f, ReceiptInkColor, TextAlignmentOptions.MidlineLeft);
        RectTransform summaryRt = summaryLbl.rectTransform;
        summaryRt.anchorMin = new Vector2(0f, 0f);
        summaryRt.anchorMax = new Vector2(0f, 0f);
        summaryRt.pivot = new Vector2(0f, 0f);
        summaryRt.anchoredPosition = new Vector2(20f, 36f);
        summaryRt.sizeDelta = new Vector2(246f, 26f);
        summaryLbl.text = "상품을 클릭해 담아주세요";

        detailLbl = CreateTmpText("SelectionDetailText", rt, boldFont, 14f, ReceiptMutedInkColor, TextAlignmentOptions.MidlineLeft);
        detailLbl.overflowMode = TextOverflowModes.Ellipsis;
        detailLbl.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform detailRt = detailLbl.rectTransform;
        detailRt.anchorMin = new Vector2(0f, 0f);
        detailRt.anchorMax = new Vector2(0f, 0f);
        detailRt.pivot = new Vector2(0f, 0f);
        detailRt.anchoredPosition = new Vector2(20f, 12f);
        detailRt.sizeDelta = new Vector2(246f, 22f);
        detailLbl.text = "품목을 눌러 영수증에 추가하세요";

        // Right: Clear button, Total Coin, Rubber-Stamp CTA Button
        clearBtn = CreatePillButton("ClearButton", rt, new Vector2(1f, 0f), new Vector2(-378f, 38f), new Vector2(82f, 40f),
            ReceiptClearBgColor, "초기화", boldFont, 15f, ReceiptInkColor);
        clearBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
        Outline clearOutline = clearBtn.gameObject.AddComponent<Outline>();
        clearOutline.effectColor = ReceiptBorderColor;
        clearOutline.effectDistance = new Vector2(1f, -1f);

        GameObject totalBox = CreateUiObject("TotalBox", rt);
        RectTransform totalBoxRt = totalBox.GetComponent<RectTransform>();
        totalBoxRt.anchorMin = new Vector2(1f, 0f);
        totalBoxRt.anchorMax = new Vector2(1f, 0f);
        totalBoxRt.pivot = new Vector2(1f, 0.5f);
        totalBoxRt.anchoredPosition = new Vector2(-206f, 38f);
        totalBoxRt.sizeDelta = new Vector2(160f, 44f);

        HorizontalLayoutGroup totalHlg = totalBox.AddComponent<HorizontalLayoutGroup>();
        totalHlg.spacing = 7f;
        totalHlg.childAlignment = TextAnchor.MiddleRight;
        totalHlg.childControlWidth = false;
        totalHlg.childControlHeight = false;
        totalHlg.childForceExpandWidth = false;
        totalHlg.childForceExpandHeight = false;

        GameObject totalIconGo = CreateUiObject("TotalCoinIcon", totalBoxRt);
        RectTransform totalIconRt = totalIconGo.GetComponent<RectTransform>();
        totalIconRt.sizeDelta = new Vector2(24f, 24f);
        totalCoinImg = totalIconGo.AddComponent<Image>();
        totalCoinImg.sprite = Resources.Load<Sprite>(CoinSpritePath);
        totalCoinImg.preserveAspect = true;
        totalCoinImg.raycastTarget = false;

        totalLbl = CreateTmpText("TotalAmountText", totalBoxRt, titleFont, 22f, TaupeHintColor, TextAlignmentOptions.MidlineRight);
        totalLbl.textWrappingMode = TextWrappingModes.NoWrap;
        totalLbl.rectTransform.sizeDelta = new Vector2(96f, 40f);
        ContentSizeFitter totalFit = totalLbl.gameObject.AddComponent<ContentSizeFitter>();
        totalFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        totalFit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        totalLbl.text = "0";

        // Rubber-stamp CTA button (+2 deg tilt + inner double-border frame)
        execBtn = CreatePillButton("CheckoutButton", rt, new Vector2(1f, 0f), new Vector2(-18f, 38f), new Vector2(174f, 50f),
            OliveGreenColor, "매각하기", titleFont, 20f, IvoryActiveColor, out execLbl);
        RectTransform execRt = execBtn.GetComponent<RectTransform>();
        execRt.pivot = new Vector2(1f, 0.5f);
        execRt.localEulerAngles = new Vector3(0f, 0f, 2f);
        AddSoftShadow(execBtn.gameObject, new Vector2(2f, -3f));

        GameObject stampInner = CreateUiObject("StampInnerFrame", execRt);
        RectTransform stampInnerRt = stampInner.GetComponent<RectTransform>();
        StretchFull(stampInnerRt);
        stampInnerRt.offsetMin = new Vector2(4f, 4f);
        stampInnerRt.offsetMax = new Vector2(-4f, -4f);
        Image stampImg = stampInner.AddComponent<Image>();
        stampImg.color = new Color(0f, 0f, 0f, 0f);
        stampImg.raycastTarget = false;
        Outline stampOutline = stampInner.AddComponent<Outline>();
        stampOutline.effectColor = new Color(0.980f, 0.965f, 0.933f, 0.42f);
        stampOutline.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private static void CreateBackingSheet(
        string name,
        RectTransform parent,
        Color color,
        float angleZ,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        GameObject sheet = CreateUiObject(name, parent);
        RectTransform rt = sheet.GetComponent<RectTransform>();
        StretchFull(rt);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        rt.localEulerAngles = new Vector3(0f, 0f, angleZ);

        Image img = sheet.AddComponent<Image>();
        ApplySlicedSprite(img, color);
        img.raycastTarget = false;
        Outline outline = sheet.AddComponent<Outline>();
        outline.effectColor = new Color(0.447f, 0.369f, 0.278f, 0.20f);
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private static void CreateMaskingTape(
        string name,
        RectTransform parent,
        Vector2 anchor,
        Vector2 anchoredPos,
        Vector2 size,
        float angleZ)
    {
        GameObject tape = CreateUiObject(name, parent);
        RectTransform rt = tape.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        rt.localEulerAngles = new Vector3(0f, 0f, angleZ);

        Image img = tape.AddComponent<Image>();
        img.color = MaskingTapeColor;
        img.raycastTarget = false;
    }

    private static void AddSoftShadow(GameObject go, Vector2 distance)
    {
        Shadow shadow = go.AddComponent<Shadow>();
        shadow.effectColor = ShadowTintColor;
        shadow.effectDistance = distance;
    }

    private static void CreateBorderEdge(
        string name,
        RectTransform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 sizeDelta,
        Color color)
    {
        GameObject edge = CreateUiObject(name, parent);
        RectTransform rt = edge.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = sizeDelta;
        Image img = edge.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static void ApplySlicedSprite(Image image, Color color)
    {
        if (_roundedUiSprite != null)
        {
            image.sprite = _roundedUiSprite;
            image.type = Image.Type.Sliced;
        }
        image.color = color;
    }

    private static void BindTransitionSerializedFields(UI_Transition transition, CanvasGroup uiGroup, CanvasGroup bgGroup)
    {
        SerializedObject so = new SerializedObject(transition);
        so.FindProperty("transitionType").enumValueIndex = (int)UITransitionType.Panel;
        so.FindProperty("uiCanvasGroup").objectReferenceValue = uiGroup;
        SerializedProperty bgList = so.FindProperty("backgroundCanvasGroups");
        bgList.arraySize = 1;
        bgList.GetArrayElementAtIndex(0).objectReferenceValue = bgGroup;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Image CreateLayerImage(string name, RectTransform parent, Sprite sprite, bool raycast)
    {
        GameObject go = CreateUiObject(name, parent);
        StretchFull(go.GetComponent<RectTransform>());
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = Color.white;
        img.raycastTarget = raycast;
        return img;
    }

    private static Button CreatePillButton(
        string name,
        RectTransform parent,
        Vector2 anchor,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        string text,
        TMP_FontAsset font,
        float fontSize,
        Color textColor)
    {
        return CreatePillButton(name, parent, anchor, anchoredPos, size, bgColor, text, font, fontSize, textColor, out _);
    }

    private static Button CreatePillButton(
        string name,
        RectTransform parent,
        Vector2 anchor,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        string text,
        TMP_FontAsset font,
        float fontSize,
        Color textColor,
        out TextMeshProUGUI label)
    {
        GameObject go = CreateUiObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(anchor.x, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image bg = go.AddComponent<Image>();
        ApplySlicedSprite(bg, bgColor);
        Button btn = go.AddComponent<Button>();

        label = CreateTmpText("Label", rt, font, fontSize, textColor, TextAlignmentOptions.Center);
        label.text = text;
        StretchFull(label.rectTransform);
        return btn;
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

    private static void EnsureSpriteImport(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        }
        if (importer == null)
        {
            Debug.LogWarning($"[ShopPanelPrefabBuilder] Could not find TextureImporter at '{assetPath}'.");
            return;
        }

        bool dirty = false;
        if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
        if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
        if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
        if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }

        if (dirty)
            importer.SaveAndReimport();
    }

    private static TMP_FontAsset LoadFont(string assetPath, TMP_FontAsset fallback = null)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (font == null)
        {
            Debug.LogWarning($"[ShopPanelPrefabBuilder] Font not found at '{assetPath}'. Using fallback.");
            return fallback;
        }
        return font;
    }

    private static void EnsureDirectoryForAsset(string assetPath)
    {
        string dir = Path.GetDirectoryName(assetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
    }
}
