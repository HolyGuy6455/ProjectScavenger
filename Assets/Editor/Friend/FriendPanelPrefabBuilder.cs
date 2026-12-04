using System.Collections.Generic;
using System.IO;
using System.Linq;
using Scavenger.RedDot;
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
/// Generates FriendCardNode.prefab, FriendPanel.prefab, PartyInvitePopup.prefab, and FriendPreview.unity,
/// and wires the Friend entry button on MainLobbyPanel.prefab and empty-state prompt on InviteFriendPopup.prefab.
/// </summary>
public static class FriendPanelPrefabBuilder
{
    public const string CardPrefabAssetPath = "Assets/Resources/UIPrefabs/Node/FriendCardNode.prefab";
    public const string PanelPrefabAssetPath = "Assets/Resources/UIPrefabs/Panels/FriendPanel.prefab";
    public const string InvitePopupPrefabAssetPath = "Assets/Resources/UIPrefabs/Popups/PartyInvitePopup.prefab";
    public const string PreviewScenePath = "Assets/Scenes/Previews/FriendPreview.unity";

    private const string MainLobbyPrefabPath = "Assets/Resources/UIPrefabs/Panels/MainLobbyPanel.prefab";
    private const string InviteFriendPopupPath = "Assets/Resources/UIPrefabs/Popups/InviteFriendPopup.prefab";

    private const string BackButtonPrefabPath = "Assets/Resources/UIPrefabs/Node/BackButton.prefab";
    private const string ScreenTitleBannerPrefabPath = "Assets/Resources/UIPrefabs/Node/ScreenTitleBanner.prefab";
    private const string MiniButtonPrefabPath = "Assets/Resources/UIPrefabs/Node/MainLobbyMiniButton.prefab";

    private const string BodyFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/NanumGothic SDF.asset";
    private const string BoldFontPath = "Assets/TextMesh Pro/Fonts/NotoSansKR-ExtraBold SDF.asset";
    private const string TitleFontPath = "Assets/TextMesh Pro/Fonts/Paperlogy-8ExtraBold SDF.asset";

    private static readonly Color BackdropColor = new Color(0.118f, 0.106f, 0.098f, 1f);
    private static readonly Color DeskMatColor = new Color(0.165f, 0.145f, 0.129f, 0.92f);
    private static readonly Color ClipboardWoodColor = new Color(0.478f, 0.357f, 0.243f, 1f);
    private static readonly Color ClipboardEdgeColor = new Color(0.333f, 0.239f, 0.157f, 1f);
    private static readonly Color MetalClipColor = new Color(0.737f, 0.718f, 0.682f, 1f);
    private static readonly Color MetalClipEdgeColor = new Color(0.431f, 0.412f, 0.376f, 1f);
    private static readonly Color BackSheetAColor = new Color(0.922f, 0.886f, 0.820f, 1f);
    private static readonly Color BackSheetBColor = new Color(0.953f, 0.925f, 0.878f, 1f);
    private static readonly Color PaperSheetColor = new Color(0.988f, 0.976f, 0.953f, 0.99f);
    private static readonly Color WarmCreamColor = new Color(0.957f, 0.929f, 0.878f, 1f);
    private static readonly Color IvoryActiveColor = new Color(0.980f, 0.965f, 0.933f, 1f);
    private static readonly Color TabInactiveColor = new Color(0.886f, 0.839f, 0.753f, 1f);
    private static readonly Color KraftGoldColor = new Color(0.922f, 0.827f, 0.600f, 1f);
    private static readonly Color MaskingTapeColor = new Color(0.933f, 0.863f, 0.686f, 0.82f);
    private static readonly Color EspressoInkColor = new Color(0.169f, 0.125f, 0.090f, 1f);
    private static readonly Color EspressoDarkColor = new Color(0.251f, 0.208f, 0.173f, 1f);
    private static readonly Color UmberMutedColor = new Color(0.420f, 0.357f, 0.306f, 1f);
    private static readonly Color TaupeHintColor = new Color(0.557f, 0.486f, 0.420f, 1f);
    private static readonly Color SepiaBorderColor = new Color(0.447f, 0.369f, 0.278f, 0.30f);
    private static readonly Color ShadowTintColor = new Color(0.08f, 0.06f, 0.04f, 0.32f);
    private static readonly Color OliveGreenColor = new Color(0.318f, 0.467f, 0.267f, 1f);
    private static readonly Color SoftSageBgColor = new Color(0.890f, 0.925f, 0.851f, 1f);
    private static readonly Color StampCrimsonColor = new Color(0.698f, 0.278f, 0.278f, 1f);
    private static readonly Color AvatarFrameBgColor = new Color(0.843f, 0.808f, 0.753f, 1f);
    private static readonly Color InputBgColor = new Color(0.996f, 0.992f, 0.984f, 1f);

    private static Sprite _roundedUiSprite;

    [MenuItem("Tools/Friend/Rebuild Friend UI Prefabs & Preview Scene", priority = 25)]
    public static void RebuildAll()
    {
        _roundedUiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        TMP_FontAsset bodyFont = LoadFont(BodyFontPath);
        TMP_FontAsset boldFont = LoadFont(BoldFontPath, bodyFont);
        TMP_FontAsset titleFont = LoadFont(TitleFontPath, boldFont);

        GameObject cardPrefabGo = BuildAndSaveCardPrefab(boldFont, bodyFont);
        FriendCardView cardPrefab = cardPrefabGo.GetComponent<FriendCardView>();

        GameObject panelPrefab = BuildAndSavePanelPrefab(cardPrefab, titleFont, boldFont, bodyFont);
        GameObject invitePopupPrefab = BuildAndSavePartyInvitePopupPrefab(titleFont, boldFont, bodyFont);

        BuildAndSavePreviewScene(panelPrefab, invitePopupPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[FriendPanelPrefabBuilder] Rebuilt '{CardPrefabAssetPath}', '{PanelPrefabAssetPath}', '{InvitePopupPrefabAssetPath}', and '{PreviewScenePath}'.");
    }

    [MenuItem("Tools/Friend/Wire Existing Lobby & Invite UI", priority = 26)]
    public static void WireExistingPrefabs()
    {
        _roundedUiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        TMP_FontAsset bodyFont = LoadFont(BodyFontPath);
        TMP_FontAsset boldFont = LoadFont(BoldFontPath, bodyFont);

        WireMainLobbyButton();
        WireInviteFriendEmptyState(boldFont, bodyFont);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[FriendPanelPrefabBuilder] Wired MainLobbyPanel and InviteFriendPopup.");
    }

    public static GameObject BuildAndSaveCardPrefab(TMP_FontAsset boldFont, TMP_FontAsset bodyFont)
    {
        EnsureDirectoryForAsset(CardPrefabAssetPath);

        GameObject root = new GameObject("FriendCardNode", typeof(RectTransform));
        try
        {
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(656f, 128f);

            Image bg = root.AddComponent<Image>();
            ApplySlicedSprite(bg, WarmCreamColor);

            Outline outline = root.AddComponent<Outline>();
            outline.effectColor = SepiaBorderColor;
            outline.effectDistance = new Vector2(1.2f, -1.2f);

            FriendCardView cardView = root.AddComponent<FriendCardView>();

            // Left presence/category accent stripe
            GameObject stripeGo = CreateUiObject("AccentStripe", rt);
            RectTransform stripeRt = stripeGo.GetComponent<RectTransform>();
            stripeRt.anchorMin = new Vector2(0f, 0f);
            stripeRt.anchorMax = new Vector2(0f, 1f);
            stripeRt.pivot = new Vector2(0f, 0.5f);
            stripeRt.anchoredPosition = Vector2.zero;
            stripeRt.sizeDelta = new Vector2(6f, 0f);
            Image stripeImg = stripeGo.AddComponent<Image>();
            stripeImg.color = OliveGreenColor;
            stripeImg.raycastTarget = false;

            // Left clickable Avatar Box
            GameObject avatarBoxGo = CreateUiObject("AvatarButton", rt);
            RectTransform avatarBoxRt = avatarBoxGo.GetComponent<RectTransform>();
            avatarBoxRt.anchorMin = new Vector2(0f, 0.5f);
            avatarBoxRt.anchorMax = new Vector2(0f, 0.5f);
            avatarBoxRt.pivot = new Vector2(0f, 0.5f);
            avatarBoxRt.anchoredPosition = new Vector2(18f, 0f);
            avatarBoxRt.sizeDelta = new Vector2(88f, 88f);
            Image avatarBoxBg = avatarBoxGo.AddComponent<Image>();
            ApplySlicedSprite(avatarBoxBg, AvatarFrameBgColor);
            Outline avatarOutline = avatarBoxGo.AddComponent<Outline>();
            avatarOutline.effectColor = SepiaBorderColor;
            avatarOutline.effectDistance = new Vector2(1f, -1f);
            Button profileBtn = avatarBoxGo.AddComponent<Button>();

            GameObject avatarImgGo = CreateUiObject("AvatarImage", avatarBoxRt);
            RectTransform avatarImgRt = avatarImgGo.GetComponent<RectTransform>();
            StretchFull(avatarImgRt);
            avatarImgRt.offsetMin = new Vector2(4f, 4f);
            avatarImgRt.offsetMax = new Vector2(-4f, -4f);
            Image avatarImg = avatarImgGo.AddComponent<Image>();
            avatarImg.preserveAspect = true;
            avatarImg.raycastTarget = false;

            GameObject dotGo = CreateUiObject("PresenceDot", avatarBoxRt);
            RectTransform dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(1f, 0f);
            dotRt.anchorMax = new Vector2(1f, 0f);
            dotRt.pivot = new Vector2(1f, 0f);
            dotRt.anchoredPosition = new Vector2(4f, -4f);
            dotRt.sizeDelta = new Vector2(20f, 20f);
            Image dotImg = dotGo.AddComponent<Image>();
            ApplySlicedSprite(dotImg, OliveGreenColor);
            dotImg.raycastTarget = false;
            Outline dotOutline = dotGo.AddComponent<Outline>();
            dotOutline.effectColor = PaperSheetColor;
            dotOutline.effectDistance = new Vector2(2f, -2f);

            // Middle Identity Column
            GameObject infoGo = CreateUiObject("IdentityColumn", rt);
            RectTransform infoRt = infoGo.GetComponent<RectTransform>();
            infoRt.anchorMin = new Vector2(0f, 0f);
            infoRt.anchorMax = new Vector2(1f, 1f);
            infoRt.offsetMin = new Vector2(122f, 14f);
            infoRt.offsetMax = new Vector2(-246f, -14f);

            TextMeshProUGUI nameLbl = CreateTmpText("UsernameText", infoRt, boldFont, 24f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            RectTransform nameRt = nameLbl.rectTransform;
            nameRt.anchorMin = new Vector2(0f, 0.56f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = Vector2.zero;
            nameRt.offsetMax = Vector2.zero;
            nameLbl.overflowMode = TextOverflowModes.Ellipsis;
            nameLbl.textWrappingMode = TextWrappingModes.NoWrap;
            nameLbl.text = "단원 닉네임";

            // Level + Status Pill row
            GameObject metaRow = CreateUiObject("MetaRow", infoRt);
            RectTransform metaRt = metaRow.GetComponent<RectTransform>();
            metaRt.anchorMin = new Vector2(0f, 0.04f);
            metaRt.anchorMax = new Vector2(1f, 0.48f);
            metaRt.offsetMin = Vector2.zero;
            metaRt.offsetMax = Vector2.zero;

            TextMeshProUGUI lvlLbl = CreateTmpText("LevelText", metaRt, boldFont, 18f, UmberMutedColor, TextAlignmentOptions.MidlineLeft);
            RectTransform lvlRt = lvlLbl.rectTransform;
            lvlRt.anchorMin = new Vector2(0f, 0f);
            lvlRt.anchorMax = new Vector2(0f, 1f);
            lvlRt.pivot = new Vector2(0f, 0.5f);
            lvlRt.anchoredPosition = Vector2.zero;
            lvlRt.sizeDelta = new Vector2(74f, 0f);
            lvlLbl.text = "Lv.1";

            GameObject pillGo = CreateUiObject("StatusPill", metaRt);
            RectTransform pillRt = pillGo.GetComponent<RectTransform>();
            pillRt.anchorMin = new Vector2(0f, 0.5f);
            pillRt.anchorMax = new Vector2(0f, 0.5f);
            pillRt.pivot = new Vector2(0f, 0.5f);
            pillRt.anchoredPosition = new Vector2(76f, 0f);
            pillRt.sizeDelta = new Vector2(116f, 30f);
            Image pillBg = pillGo.AddComponent<Image>();
            ApplySlicedSprite(pillBg, SoftSageBgColor);
            pillBg.raycastTarget = false;

            TextMeshProUGUI pillLbl = CreateTmpText("StatusText", pillRt, boldFont, 15f, OliveGreenColor, TextAlignmentOptions.Center);
            pillLbl.text = "접속 중";
            StretchFull(pillLbl.rectTransform);

            // Right Action Buttons (side-by-side compact pills)
            Button primaryBtn = CreatePillButton(
                "PrimaryActionButton",
                rt,
                new Vector2(1f, 0.5f),
                new Vector2(-128f, 0f),
                new Vector2(104f, 44f),
                OliveGreenColor,
                "수락",
                boldFont,
                16f,
                IvoryActiveColor,
                out TextMeshProUGUI primaryLbl);
            primaryBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            Image primaryBg = primaryBtn.GetComponent<Image>();

            Button secondaryBtn = CreatePillButton(
                "SecondaryActionButton",
                rt,
                new Vector2(1f, 0.5f),
                new Vector2(-16f, 0f),
                new Vector2(100f, 44f),
                StampCrimsonColor,
                "거절",
                boldFont,
                16f,
                IvoryActiveColor,
                out TextMeshProUGUI secondaryLbl);
            secondaryBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            Image secondaryBg = secondaryBtn.GetComponent<Image>();

            cardView.BindReferences(
                bg,
                stripeImg,
                profileBtn,
                avatarImg,
                dotImg,
                nameLbl,
                lvlLbl,
                pillBg,
                pillLbl,
                primaryBtn,
                primaryBg,
                primaryLbl,
                secondaryBtn,
                secondaryBg,
                secondaryLbl);

            return PrefabUtility.SaveAsPrefabAsset(root, CardPrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static GameObject BuildAndSavePanelPrefab(
        FriendCardView cardPrefab,
        TMP_FontAsset titleFont,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont)
    {
        EnsureDirectoryForAsset(PanelPrefabAssetPath);

        GameObject root = new GameObject("FriendPanel", typeof(RectTransform));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            StretchFull(rootRect);

            CanvasGroup panelCanvasGroup = root.AddComponent<CanvasGroup>();
            UI_Transition transition = root.AddComponent<UI_Transition>();
            FriendPanelView view = root.AddComponent<FriendPanelView>();
            FriendPanel controller = root.AddComponent<FriendPanel>();
            controller.BindView(view);

            // 1. Background Layer (for UI_Transition)
            GameObject bgLayer = CreateUiObject("BackgroundLayer", rootRect);
            RectTransform bgLayerRt = bgLayer.GetComponent<RectTransform>();
            StretchFull(bgLayerRt);
            CanvasGroup bgCanvasGroup = bgLayer.AddComponent<CanvasGroup>();

            Image backdropImg = bgLayer.AddComponent<Image>();
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = true;

            GameObject deskMatGo = CreateUiObject("DeskMat", bgLayerRt);
            RectTransform deskMatRt = deskMatGo.GetComponent<RectTransform>();
            StretchFull(deskMatRt);
            deskMatRt.offsetMin = new Vector2(36f, 24f);
            deskMatRt.offsetMax = new Vector2(-36f, -24f);
            Image deskMatImg = deskMatGo.AddComponent<Image>();
            ApplySlicedSprite(deskMatImg, DeskMatColor);
            deskMatImg.raycastTarget = false;
            Outline deskOutline = deskMatGo.AddComponent<Outline>();
            deskOutline.effectColor = new Color(0.45f, 0.36f, 0.27f, 0.16f);
            deskOutline.effectDistance = new Vector2(1.5f, -1.5f);

            // 2. Shared Header (BackButton + ScreenTitleBanner + My UID Pill)
            InstantiateSharedHeader(rootRect, boldFont, bodyFont, out TextMeshProUGUI myUidLbl, out Button copyUidBtn, out TextMeshProUGUI copyUidLbl);

            // 3. Main Clipboard Assembly (centered fixed width so 2-column cards fill symmetrically across 16:9 and 20:9)
            GameObject boardGo = CreateUiObject("ClipboardBoard", rootRect);
            RectTransform boardRt = boardGo.GetComponent<RectTransform>();
            boardRt.anchorMin = new Vector2(0.5f, 0.055f);
            boardRt.anchorMax = new Vector2(0.5f, 0.855f);
            boardRt.pivot = new Vector2(0.5f, 0.5f);
            boardRt.anchoredPosition = new Vector2(46f, 0f);
            boardRt.sizeDelta = new Vector2(1436f, 0f);

            GameObject clipWood = CreateUiObject("ClipboardWood", boardRt);
            RectTransform woodRt = clipWood.GetComponent<RectTransform>();
            StretchFull(woodRt);
            woodRt.offsetMin = new Vector2(-18f, -12f);
            woodRt.offsetMax = new Vector2(18f, 18f);
            Image woodImg = clipWood.AddComponent<Image>();
            ApplySlicedSprite(woodImg, ClipboardWoodColor);
            woodImg.raycastTarget = false;
            Outline woodOutline = clipWood.AddComponent<Outline>();
            woodOutline.effectColor = ClipboardEdgeColor;
            woodOutline.effectDistance = new Vector2(2f, -2f);
            AddSoftShadow(clipWood, new Vector2(6f, -10f));

            CreateBackingSheet("BackSheetA", woodRt, BackSheetAColor, -1.1f, new Vector2(14f, 18f), new Vector2(-14f, -42f));
            CreateBackingSheet("BackSheetB", woodRt, BackSheetBColor, 0.7f, new Vector2(14f, 16f), new Vector2(-14f, -40f));

            GameObject paperAssembly = CreateUiObject("PaperAssembly", boardRt);
            RectTransform assemblyRt = paperAssembly.GetComponent<RectTransform>();
            StretchFull(assemblyRt);
            assemblyRt.offsetMin = new Vector2(0f, 4f);
            assemblyRt.offsetMax = new Vector2(0f, -30f);

            // Left-protruding Notebook Index Tabs
            GameObject tabsRoot = CreateUiObject("IndexTabsRoot", assemblyRt);
            RectTransform tabsRt = tabsRoot.GetComponent<RectTransform>();
            StretchFull(tabsRt);

            BuildIndexTab("FriendsTab", tabsRt, -50f, -94f, "친구\n목록", true, boldFont,
                out Button fTabBtn, out Image fTabBg, out TextMeshProUGUI fTabLbl, out GameObject fTabAccent, out _, out _);
            BuildIndexTab("RequestsTab", tabsRt, -198f, -80f, "요청\n관리", false, boldFont,
                out Button rTabBtn, out Image rTabBg, out TextMeshProUGUI rTabLbl, out GameObject rTabAccent,
                out GameObject rBadgeRoot, out TextMeshProUGUI rBadgeText, withBadge: true);
            BuildIndexTab("AddTab", tabsRt, -346f, -80f, "친구\n추가", false, boldFont,
                out Button aTabBtn, out Image aTabBg, out TextMeshProUGUI aTabLbl, out GameObject aTabAccent, out _, out _);

            // Main Cream Paper Sheet
            GameObject mainSheet = CreateUiObject("MainPaperSheet", assemblyRt);
            RectTransform sheetRt = mainSheet.GetComponent<RectTransform>();
            StretchFull(sheetRt);
            Image sheetImg = mainSheet.AddComponent<Image>();
            ApplySlicedSprite(sheetImg, PaperSheetColor);
            sheetImg.raycastTarget = true;
            Outline sheetOutline = mainSheet.AddComponent<Outline>();
            sheetOutline.effectColor = SepiaBorderColor;
            sheetOutline.effectDistance = new Vector2(1.5f, -1.5f);
            AddSoftShadow(mainSheet, new Vector2(3f, -5f));

            // Decorative kraft tape corners
            CreateMaskingTape("TapeTopLeft", sheetRt, new Vector2(0f, 1f), new Vector2(28f, -10f), new Vector2(96f, 22f), 26f);
            CreateMaskingTape("TapeBottomRight", sheetRt, new Vector2(1f, 0f), new Vector2(-28f, 12f), new Vector2(96f, 22f), 22f);

            // Paper Inner Content Area
            GameObject innerGo = CreateUiObject("PaperContent", sheetRt);
            RectTransform innerRt = innerGo.GetComponent<RectTransform>();
            StretchFull(innerRt);
            innerRt.offsetMin = new Vector2(34f, 26f);
            innerRt.offsetMax = new Vector2(-34f, -34f);

            // Tab 1: Friends
            BuildFriendsTab(innerRt, boldFont, bodyFont,
                out GameObject fRoot, out TextMeshProUGUI fSummary, out Button fRefreshBtn,
                out ScrollRect fScroll, out RectTransform fGrid, out GameObject fEmpty);

            // Tab 2: Requests
            BuildRequestsTab(innerRt, boldFont, bodyFont,
                out GameObject rRoot, out TextMeshProUGUI rSummary, out Button rRefreshBtn,
                out ScrollRect rScroll,
                out TextMeshProUGUI inHeader, out RectTransform inGrid, out GameObject inEmpty,
                out TextMeshProUGUI outHeader, out RectTransform outGrid, out GameObject outEmpty);

            // Tab 3: Add Friends
            BuildAddTab(innerRt, boldFont, bodyFont,
                out GameObject aRoot,
                out TMP_InputField searchInput, out Button searchBtn, out Button clearBtn,
                out GameObject searchResRoot, out RectTransform searchCardSlot,
                out GameObject notFoundRoot, out TextMeshProUGUI notFoundTxt,
                out Button recRefreshBtn, out ScrollRect recScroll, out RectTransform recGrid, out GameObject recEmpty);

            // Metal clip above paper top edge
            BuildMetalClipAssembly(boardRt);

            view.BindReferences(
                myUidLbl, copyUidBtn, copyUidLbl,
                fTabBtn, fTabBg, fTabLbl, fTabAccent,
                rTabBtn, rTabBg, rTabLbl, rTabAccent, rBadgeRoot, rBadgeText,
                aTabBtn, aTabBg, aTabLbl, aTabAccent,
                fRoot, rRoot, aRoot,
                fSummary, fRefreshBtn, fScroll, fGrid, fEmpty,
                rSummary, rRefreshBtn, rScroll,
                inHeader, inGrid, inEmpty,
                outHeader, outGrid, outEmpty,
                searchInput, searchBtn, clearBtn,
                searchResRoot, searchCardSlot,
                notFoundRoot, notFoundTxt,
                recRefreshBtn, recScroll, recGrid, recEmpty,
                cardPrefab);

            BindTransitionSerializedFields(transition, UITransitionType.Panel, panelCanvasGroup, bgCanvasGroup);

            return PrefabUtility.SaveAsPrefabAsset(root, PanelPrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static GameObject BuildAndSavePartyInvitePopupPrefab(
        TMP_FontAsset titleFont,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont)
    {
        EnsureDirectoryForAsset(InvitePopupPrefabAssetPath);

        GameObject root = new GameObject("PartyInvitePopup", typeof(RectTransform));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            StretchFull(rootRect);

            CanvasGroup cg = root.AddComponent<CanvasGroup>();
            UI_Transition transition = root.AddComponent<UI_Transition>();
            PartyInvitePopupView view = root.AddComponent<PartyInvitePopupView>();

            // Dim backdrop
            GameObject dimGo = CreateUiObject("DimBackdrop", rootRect);
            StretchFull(dimGo.GetComponent<RectTransform>());
            Image dimImg = dimGo.AddComponent<Image>();
            dimImg.color = new Color(0.06f, 0.05f, 0.04f, 0.65f);
            dimImg.raycastTarget = true;

            // Memo Card
            GameObject cardGo = CreateUiObject("MemoCard", rootRect);
            RectTransform cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = Vector2.zero;
            cardRt.sizeDelta = new Vector2(680f, 444f);
            Image cardImg = cardGo.AddComponent<Image>();
            ApplySlicedSprite(cardImg, PaperSheetColor);
            cardImg.raycastTarget = true;
            Outline cardOutline = cardGo.AddComponent<Outline>();
            cardOutline.effectColor = SepiaBorderColor;
            cardOutline.effectDistance = new Vector2(2f, -2f);
            AddSoftShadow(cardGo, new Vector2(6f, -10f));

            // Top Kraft Tape
            CreateMaskingTape("TopMaskingTape", cardRt, new Vector2(0.5f, 1f), new Vector2(0f, 4f), new Vector2(180f, 28f), 1.6f);

            // Header row
            GameObject headerGo = CreateUiObject("Header", cardRt);
            RectTransform headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = new Vector2(0f, -24f);
            headerRt.sizeDelta = new Vector2(-64f, 48f);

            TextMeshProUGUI titleLbl = CreateTmpText("TitleText", headerRt, titleFont, 28f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            titleLbl.text = "지원 요청 도착";
            StretchFull(titleLbl.rectTransform);

            GameObject qBadge = CreateUiObject("QueueBadge", headerRt);
            RectTransform qBadgeRt = qBadge.GetComponent<RectTransform>();
            qBadgeRt.anchorMin = new Vector2(1f, 0.5f);
            qBadgeRt.anchorMax = new Vector2(1f, 0.5f);
            qBadgeRt.pivot = new Vector2(1f, 0.5f);
            qBadgeRt.anchoredPosition = Vector2.zero;
            qBadgeRt.sizeDelta = new Vector2(84f, 32f);
            Image qBadgeBg = qBadge.AddComponent<Image>();
            ApplySlicedSprite(qBadgeBg, SoftSageBgColor);
            qBadgeBg.raycastTarget = false;
            TextMeshProUGUI qBadgeLbl = CreateTmpText("QueueText", qBadgeRt, boldFont, 16f, OliveGreenColor, TextAlignmentOptions.Center);
            qBadgeLbl.text = "1 / 2";
            StretchFull(qBadgeLbl.rectTransform);

            CreateRuleLine("HeaderDivider", headerRt, isTop: false, height: 2f, SepiaBorderColor);

            // Inviter info inset card
            GameObject inviterBox = CreateUiObject("InviterCard", cardRt);
            RectTransform inviterRt = inviterBox.GetComponent<RectTransform>();
            inviterRt.anchorMin = new Vector2(0f, 1f);
            inviterRt.anchorMax = new Vector2(1f, 1f);
            inviterRt.pivot = new Vector2(0.5f, 1f);
            inviterRt.anchoredPosition = new Vector2(0f, -88f);
            inviterRt.sizeDelta = new Vector2(-64f, 114f);
            Image inviterBg = inviterBox.AddComponent<Image>();
            ApplySlicedSprite(inviterBg, WarmCreamColor);
            inviterBg.raycastTarget = false;

            GameObject avFrame = CreateUiObject("AvatarFrame", inviterRt);
            RectTransform avFrameRt = avFrame.GetComponent<RectTransform>();
            avFrameRt.anchorMin = new Vector2(0f, 0.5f);
            avFrameRt.anchorMax = new Vector2(0f, 0.5f);
            avFrameRt.pivot = new Vector2(0f, 0.5f);
            avFrameRt.anchoredPosition = new Vector2(16f, 0f);
            avFrameRt.sizeDelta = new Vector2(82f, 82f);
            Image avFrameBg = avFrame.AddComponent<Image>();
            ApplySlicedSprite(avFrameBg, AvatarFrameBgColor);
            avFrameBg.raycastTarget = false;

            GameObject avImgGo = CreateUiObject("AvatarImage", avFrameRt);
            RectTransform avImgRt = avImgGo.GetComponent<RectTransform>();
            StretchFull(avImgRt);
            avImgRt.offsetMin = new Vector2(4f, 4f);
            avImgRt.offsetMax = new Vector2(-4f, -4f);
            Image avImg = avImgGo.AddComponent<Image>();
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;

            TextMeshProUGUI inviterNameLbl = CreateTmpText("InviterName", inviterRt, boldFont, 24f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            RectTransform inNameRt = inviterNameLbl.rectTransform;
            inNameRt.anchorMin = new Vector2(0f, 0.52f);
            inNameRt.anchorMax = new Vector2(1f, 0.92f);
            inNameRt.offsetMin = new Vector2(114f, 0f);
            inNameRt.offsetMax = new Vector2(-110f, 0f);
            inviterNameLbl.text = "소나";

            TextMeshProUGUI inviterLvlLbl = CreateTmpText("InviterLevel", inviterRt, boldFont, 18f, UmberMutedColor, TextAlignmentOptions.MidlineRight);
            RectTransform inLvlRt = inviterLvlLbl.rectTransform;
            inLvlRt.anchorMin = new Vector2(1f, 0.52f);
            inLvlRt.anchorMax = new Vector2(1f, 0.92f);
            inLvlRt.pivot = new Vector2(1f, 0.5f);
            inLvlRt.anchoredPosition = new Vector2(-18f, 0f);
            inLvlRt.sizeDelta = new Vector2(96f, 0f);
            inviterLvlLbl.text = "Lv.24";

            TextMeshProUGUI msgLbl = CreateTmpText("InviteMessage", inviterRt, bodyFont, 18f, UmberMutedColor, TextAlignmentOptions.MidlineLeft);
            RectTransform msgRt = msgLbl.rectTransform;
            msgRt.anchorMin = new Vector2(0f, 0.08f);
            msgRt.anchorMax = new Vector2(1f, 0.50f);
            msgRt.offsetMin = new Vector2(114f, 0f);
            msgRt.offsetMax = new Vector2(-16f, 0f);
            msgLbl.text = "소나님이 합동 탐사 지원을 요청했습니다.";

            // Stage Info Box
            GameObject stageBox = CreateUiObject("StageInfoBox", cardRt);
            RectTransform stageRt = stageBox.GetComponent<RectTransform>();
            stageRt.anchorMin = new Vector2(0f, 1f);
            stageRt.anchorMax = new Vector2(1f, 1f);
            stageRt.pivot = new Vector2(0.5f, 1f);
            stageRt.anchoredPosition = new Vector2(0f, -216f);
            stageRt.sizeDelta = new Vector2(-64f, 64f);
            Image stageBg = stageBox.AddComponent<Image>();
            ApplySlicedSprite(stageBg, IvoryActiveColor);
            stageBg.raycastTarget = false;
            Outline stageOutline = stageBox.AddComponent<Outline>();
            stageOutline.effectColor = SepiaBorderColor;
            stageOutline.effectDistance = new Vector2(1f, -1f);

            GameObject stageStripe = CreateUiObject("StageStripe", stageRt);
            RectTransform stStripeRt = stageStripe.GetComponent<RectTransform>();
            stStripeRt.anchorMin = new Vector2(0f, 0f);
            stStripeRt.anchorMax = new Vector2(0f, 1f);
            stStripeRt.pivot = new Vector2(0f, 0.5f);
            stStripeRt.anchoredPosition = Vector2.zero;
            stStripeRt.sizeDelta = new Vector2(6f, 0f);
            Image stStripeImg = stageStripe.AddComponent<Image>();
            stStripeImg.color = OliveGreenColor;
            stStripeImg.raycastTarget = false;

            GameObject typePill = CreateUiObject("StageTypePill", stageRt);
            RectTransform typePillRt = typePill.GetComponent<RectTransform>();
            typePillRt.anchorMin = new Vector2(0f, 0.5f);
            typePillRt.anchorMax = new Vector2(0f, 0.5f);
            typePillRt.pivot = new Vector2(0f, 0.5f);
            typePillRt.anchoredPosition = new Vector2(18f, 0f);
            typePillRt.sizeDelta = new Vector2(118f, 34f);
            Image typePillBg = typePill.AddComponent<Image>();
            ApplySlicedSprite(typePillBg, SoftSageBgColor);
            typePillBg.raycastTarget = false;
            TextMeshProUGUI stageTypeLbl = CreateTmpText("StageTypeText", typePillRt, boldFont, 15f, OliveGreenColor, TextAlignmentOptions.Center);
            stageTypeLbl.text = "일반 작전";
            StretchFull(stageTypeLbl.rectTransform);

            TextMeshProUGUI stageNameLbl = CreateTmpText("StageNameText", stageRt, boldFont, 20f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
            RectTransform stNameRt = stageNameLbl.rectTransform;
            stNameRt.anchorMin = new Vector2(0f, 0f);
            stNameRt.anchorMax = new Vector2(1f, 1f);
            stNameRt.offsetMin = new Vector2(150f, 0f);
            stNameRt.offsetMax = new Vector2(-16f, 0f);
            stageNameLbl.text = "제3구역 폐교 운동장";

            // Countdown row
            GameObject timerRow = CreateUiObject("CountdownRow", cardRt);
            RectTransform timerRowRt = timerRow.GetComponent<RectTransform>();
            timerRowRt.anchorMin = new Vector2(0f, 1f);
            timerRowRt.anchorMax = new Vector2(1f, 1f);
            timerRowRt.pivot = new Vector2(0.5f, 1f);
            timerRowRt.anchoredPosition = new Vector2(0f, -296f);
            timerRowRt.sizeDelta = new Vector2(-64f, 44f);

            TextMeshProUGUI timerTitle = CreateTmpText("TimerLabel", timerRowRt, bodyFont, 16f, UmberMutedColor, TextAlignmentOptions.MidlineLeft);
            RectTransform ttRt = timerTitle.rectTransform;
            ttRt.anchorMin = new Vector2(0f, 0.5f);
            ttRt.anchorMax = new Vector2(0.75f, 1f);
            ttRt.offsetMin = Vector2.zero;
            ttRt.offsetMax = Vector2.zero;
            timerTitle.text = "남은 응답 시간";

            TextMeshProUGUI remainLbl = CreateTmpText("TimerRemaining", timerRowRt, boldFont, 18f, EspressoInkColor, TextAlignmentOptions.MidlineRight);
            RectTransform remRt = remainLbl.rectTransform;
            remRt.anchorMin = new Vector2(0.75f, 0.5f);
            remRt.anchorMax = new Vector2(1f, 1f);
            remRt.offsetMin = Vector2.zero;
            remRt.offsetMax = Vector2.zero;
            remainLbl.text = "30초";

            GameObject trackGo = CreateUiObject("TimerTrack", timerRowRt);
            RectTransform trackRt = trackGo.GetComponent<RectTransform>();
            trackRt.anchorMin = new Vector2(0f, 0f);
            trackRt.anchorMax = new Vector2(1f, 0f);
            trackRt.pivot = new Vector2(0.5f, 0f);
            trackRt.anchoredPosition = new Vector2(0f, 2f);
            trackRt.sizeDelta = new Vector2(0f, 12f);
            Image trackImg = trackGo.AddComponent<Image>();
            ApplySlicedSprite(trackImg, TabInactiveColor);
            trackImg.raycastTarget = false;

            GameObject fillGo = CreateUiObject("TimerFill", trackRt);
            RectTransform fillRt = fillGo.GetComponent<RectTransform>();
            StretchFull(fillRt);
            Image fillImg = fillGo.AddComponent<Image>();
            ApplySlicedSprite(fillImg, OliveGreenColor);
            fillImg.raycastTarget = false;

            // Bottom Buttons
            Button declineBtn = CreatePillButton(
                "DeclineButton",
                cardRt,
                new Vector2(0.5f, 0f),
                new Vector2(-142f, 52f),
                new Vector2(260f, 54f),
                StampCrimsonColor,
                "거절",
                boldFont,
                21f,
                IvoryActiveColor);

            Button acceptBtn = CreatePillButton(
                "AcceptButton",
                cardRt,
                new Vector2(0.5f, 0f),
                new Vector2(142f, 52f),
                new Vector2(260f, 54f),
                OliveGreenColor,
                "수락",
                boldFont,
                21f,
                IvoryActiveColor);

            view.BindReferences(
                titleLbl,
                qBadge, qBadgeLbl,
                avImg, inviterNameLbl, inviterLvlLbl, msgLbl,
                stageTypeLbl, stageNameLbl,
                fillRt, fillImg, remainLbl,
                declineBtn, acceptBtn);

            BindTransitionSerializedFields(transition, UITransitionType.Popup, cg, null);

            return PrefabUtility.SaveAsPrefabAsset(root, InvitePopupPrefabAssetPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    public static void BuildAndSavePreviewScene(GameObject friendPanelPrefab, GameObject invitePopupPrefab)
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
            "FriendPreviewCanvas",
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

        GameObject panelInstance = (GameObject)PrefabUtility.InstantiatePrefab(friendPanelPrefab, canvasGo.transform);
        FriendPanelView panelView = panelInstance.GetComponent<FriendPanelView>();

        GameObject inviteInstance = (GameObject)PrefabUtility.InstantiatePrefab(invitePopupPrefab, canvasGo.transform);
        PartyInvitePopupView inviteView = inviteInstance.GetComponent<PartyInvitePopupView>();

        Sprite[] avatars = LoadSampleCharAvatars();
        GameObject driverGo = new GameObject("FriendPreviewDriver");
        FriendPanelPreviewDriver driver = driverGo.AddComponent<FriendPanelPreviewDriver>();
        driver.BindViews(panelView, inviteView, avatars);
        driver.PopulatePreview(FriendTabType.Friends, showSampleSearch: false, showInvitePopup: false);
        Canvas.ForceUpdateCanvases();

        EnsureDirectoryForAsset(PreviewScenePath);
        EditorSceneManager.SaveScene(scene, PreviewScenePath);
    }

    private static void InstantiateSharedHeader(
        RectTransform parent,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out TextMeshProUGUI myUidLbl,
        out Button copyUidBtn,
        out TextMeshProUGUI copyUidLbl)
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
            {
                LocalizedText loc = titleTmp.GetComponent<LocalizedText>();
                if (loc != null) Object.DestroyImmediate(loc);
                titleTmp.text = "단원 연락망";
            }
        }

        // Top-right My UID Card + Copy Button
        GameObject uidPill = CreateUiObject("MyUidCard", parent);
        RectTransform uidRt = uidPill.GetComponent<RectTransform>();
        uidRt.anchorMin = new Vector2(1f, 1f);
        uidRt.anchorMax = new Vector2(1f, 1f);
        uidRt.pivot = new Vector2(1f, 0.5f);
        uidRt.anchoredPosition = new Vector2(-140f, -70f);
        uidRt.sizeDelta = new Vector2(336f, 56f);
        Image uidBg = uidPill.AddComponent<Image>();
        ApplySlicedSprite(uidBg, IvoryActiveColor);
        Outline uidOutline = uidPill.AddComponent<Outline>();
        uidOutline.effectColor = SepiaBorderColor;
        uidOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(uidPill, new Vector2(2f, -4f));

        myUidLbl = CreateTmpText("MyUidText", uidRt, boldFont, 20f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        RectTransform myUidRt = myUidLbl.rectTransform;
        myUidRt.anchorMin = new Vector2(0f, 0f);
        myUidRt.anchorMax = new Vector2(1f, 1f);
        myUidRt.offsetMin = new Vector2(20f, 0f);
        myUidRt.offsetMax = new Vector2(-112f, 0f);
        myUidLbl.text = "내 UID  10042";

        copyUidBtn = CreatePillButton(
            "CopyMyUidButton",
            uidRt,
            new Vector2(1f, 0.5f),
            new Vector2(-10f, 0f),
            new Vector2(92f, 38f),
            EspressoDarkColor,
            "복사",
            boldFont,
            16f,
            IvoryActiveColor,
            out copyUidLbl);
        copyUidBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
    }

    private static void BuildFriendsTab(
        RectTransform parent,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out GameObject tabRoot,
        out TextMeshProUGUI summaryLbl,
        out Button refreshBtn,
        out ScrollRect scrollRect,
        out RectTransform gridRoot,
        out GameObject emptyRoot)
    {
        tabRoot = CreateUiObject("FriendsTabRoot", parent);
        RectTransform tabRt = tabRoot.GetComponent<RectTransform>();
        StretchFull(tabRt);

        BuildTabSummaryHeader("FriendsHeader", tabRt, boldFont, "등록된 친구  0 / 50   ·   접속 중  0명",
            out summaryLbl, out refreshBtn);

        BuildScrollableGridArea("FriendsScrollView", tabRt, topOffset: 62f,
            out scrollRect, out gridRoot);

        emptyRoot = CreateEmptyBanner("FriendsEmptyState", tabRt, bodyFont,
            "아직 등록된 친구가 없습니다.\n왼쪽 '친구 추가' 탭에서 UID 검색이나 추천 단원으로 친구를 추가해 보세요.");
        emptyRoot.SetActive(false);
    }

    private static void BuildRequestsTab(
        RectTransform parent,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out GameObject tabRoot,
        out TextMeshProUGUI summaryLbl,
        out Button refreshBtn,
        out ScrollRect scrollRect,
        out TextMeshProUGUI incomingHeader,
        out RectTransform incomingGrid,
        out GameObject incomingEmpty,
        out TextMeshProUGUI outgoingHeader,
        out RectTransform outgoingGrid,
        out GameObject outgoingEmpty)
    {
        tabRoot = CreateUiObject("RequestsTabRoot", parent);
        RectTransform tabRt = tabRoot.GetComponent<RectTransform>();
        StretchFull(tabRt);

        BuildTabSummaryHeader("RequestsHeader", tabRt, boldFont, "받은 요청  0건   ·   보낸 요청  0 / 30건",
            out summaryLbl, out refreshBtn);

        CreateVerticalScrollContent("RequestsScrollView", tabRt, topOffset: 62f,
            out scrollRect, out RectTransform contentRt);

        incomingHeader = CreateSectionHeader("IncomingHeader", contentRt, boldFont, "받은 친구 요청 (0)");
        incomingGrid = CreateFixedTwoColumnGrid("IncomingGrid", contentRt);
        incomingEmpty = CreateInlineEmptyRow("IncomingEmpty", contentRt, bodyFont, "현재 받은 친구 요청이 없습니다.");

        GameObject divider = CreateUiObject("SectionDivider", contentRt);
        LayoutElement divLe = divider.AddComponent<LayoutElement>();
        divLe.preferredHeight = 2f;
        Image divImg = divider.AddComponent<Image>();
        divImg.color = SepiaBorderColor;
        divImg.raycastTarget = false;

        outgoingHeader = CreateSectionHeader("OutgoingHeader", contentRt, boldFont, "보낸 친구 요청 (0)");
        outgoingGrid = CreateFixedTwoColumnGrid("OutgoingGrid", contentRt);
        outgoingEmpty = CreateInlineEmptyRow("OutgoingEmpty", contentRt, bodyFont, "현재 보낸 친구 요청이 없습니다.");

        tabRoot.SetActive(false);
    }

    private static void BuildAddTab(
        RectTransform parent,
        TMP_FontAsset boldFont,
        TMP_FontAsset bodyFont,
        out GameObject tabRoot,
        out TMP_InputField searchInput,
        out Button searchBtn,
        out Button clearBtn,
        out GameObject searchResultRoot,
        out RectTransform searchCardSlot,
        out GameObject notFoundRoot,
        out TextMeshProUGUI notFoundTxt,
        out Button refreshRecBtn,
        out ScrollRect recScroll,
        out RectTransform recGrid,
        out GameObject recEmpty)
    {
        tabRoot = CreateUiObject("AddTabRoot", parent);
        RectTransform tabRt = tabRoot.GetComponent<RectTransform>();
        StretchFull(tabRt);

        // Top Search Bar
        GameObject searchBar = CreateUiObject("UidSearchBar", tabRt);
        RectTransform barRt = searchBar.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 1f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(0.5f, 1f);
        barRt.anchoredPosition = Vector2.zero;
        barRt.sizeDelta = new Vector2(0f, 74f);
        Image barBg = searchBar.AddComponent<Image>();
        ApplySlicedSprite(barBg, WarmCreamColor);
        Outline barOutline = searchBar.AddComponent<Outline>();
        barOutline.effectColor = SepiaBorderColor;
        barOutline.effectDistance = new Vector2(1f, -1f);

        TextMeshProUGUI barTitle = CreateTmpText("SearchLabel", barRt, boldFont, 20f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        RectTransform btRt = barTitle.rectTransform;
        btRt.anchorMin = new Vector2(0f, 0f);
        btRt.anchorMax = new Vector2(0f, 1f);
        btRt.pivot = new Vector2(0f, 0.5f);
        btRt.anchoredPosition = new Vector2(22f, 0f);
        btRt.sizeDelta = new Vector2(126f, 0f);
        barTitle.text = "UID 검색";

        searchInput = CreateUidInputField(barRt, bodyFont);

        searchBtn = CreatePillButton(
            "SearchButton",
            barRt,
            new Vector2(1f, 0.5f),
            new Vector2(-124f, 0f),
            new Vector2(114f, 46f),
            OliveGreenColor,
            "검색",
            boldFont,
            18f,
            IvoryActiveColor);
        searchBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);

        clearBtn = CreatePillButton(
            "ClearButton",
            barRt,
            new Vector2(1f, 0.5f),
            new Vector2(-18f, 0f),
            new Vector2(96f, 46f),
            TabInactiveColor,
            "초기화",
            boldFont,
            17f,
            EspressoDarkColor);
        clearBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);

        // Scroll area below search bar containing SearchResult + Recommendations
        CreateVerticalScrollContent("AddScrollView", tabRt, topOffset: 88f,
            out recScroll, out RectTransform contentRt);

        searchResultRoot = CreateUiObject("SearchResultSection", contentRt);
        VerticalLayoutGroup srVlg = searchResultRoot.AddComponent<VerticalLayoutGroup>();
        srVlg.spacing = 10f;
        srVlg.childControlWidth = true;
        srVlg.childControlHeight = true;
        srVlg.childForceExpandWidth = true;
        srVlg.childForceExpandHeight = false;

        CreateSectionHeader("SearchResultHeader", searchResultRoot.GetComponent<RectTransform>(), boldFont, "검색 결과");
        searchCardSlot = CreateFixedTwoColumnGrid("SearchResultCardSlot", searchResultRoot.GetComponent<RectTransform>());
        notFoundRoot = CreateInlineEmptyRow("SearchNotFoundRow", searchResultRoot.GetComponent<RectTransform>(), bodyFont,
            "해당 UID의 단원을 찾을 수 없습니다.");
        notFoundTxt = notFoundRoot.GetComponentInChildren<TextMeshProUGUI>(true);
        searchResultRoot.SetActive(false);

        // Recommendations Header Row with Refresh button
        GameObject recHeaderRow = CreateUiObject("RecommendationsHeaderRow", contentRt);
        LayoutElement rhrLe = recHeaderRow.AddComponent<LayoutElement>();
        rhrLe.preferredHeight = 44f;

        TextMeshProUGUI recHeader = CreateTmpText("RecommendationsHeader", recHeaderRow.GetComponent<RectTransform>(), boldFont, 21f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        recHeader.text = "추천 단원 (서버 랜덤 최대 10명)";
        StretchFull(recHeader.rectTransform);
        recHeader.rectTransform.offsetMax = new Vector2(-160f, 0f);

        refreshRecBtn = CreatePillButton(
            "RefreshRecommendationsButton",
            recHeaderRow.GetComponent<RectTransform>(),
            new Vector2(1f, 0.5f),
            Vector2.zero,
            new Vector2(148f, 38f),
            EspressoDarkColor,
            "다른 단원 보기",
            boldFont,
            16f,
            IvoryActiveColor);
        refreshRecBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);

        recGrid = CreateFixedTwoColumnGrid("RecommendationsGrid", contentRt);
        recEmpty = CreateInlineEmptyRow("RecommendationsEmpty", contentRt, bodyFont, "현재 추천할 수 있는 새로운 단원이 없습니다.");
        recEmpty.SetActive(false);

        tabRoot.SetActive(false);
    }

    private static TMP_InputField CreateUidInputField(RectTransform parent, TMP_FontAsset font)
    {
        GameObject inputGo = CreateUiObject("UidInputField", parent);
        RectTransform rt = inputGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(150f, -23f);
        rt.offsetMax = new Vector2(-252f, 23f);

        Image bg = inputGo.AddComponent<Image>();
        ApplySlicedSprite(bg, InputBgColor);
        Outline outline = inputGo.AddComponent<Outline>();
        outline.effectColor = SepiaBorderColor;
        outline.effectDistance = new Vector2(1f, -1f);

        GameObject textArea = CreateUiObject("Text Area", rt);
        RectTransform areaRt = textArea.GetComponent<RectTransform>();
        StretchFull(areaRt);
        areaRt.offsetMin = new Vector2(16f, 4f);
        areaRt.offsetMax = new Vector2(-16f, -4f);
        textArea.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = CreateTmpText("Placeholder", areaRt, font, 19f, TaupeHintColor, TextAlignmentOptions.MidlineLeft);
        placeholder.text = "추가할 단원의 숫자 UID를 입력하세요 (예: 10042)";
        StretchFull(placeholder.rectTransform);

        TextMeshProUGUI text = CreateTmpText("Text", areaRt, font, 20f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        StretchFull(text.rectTransform);

        TMP_InputField inputField = inputGo.AddComponent<TMP_InputField>();
        inputField.textViewport = areaRt;
        inputField.textComponent = text;
        inputField.placeholder = placeholder;
        inputField.contentType = TMP_InputField.ContentType.IntegerNumber;
        inputField.characterLimit = 12;
        inputField.fontAsset = font;
        inputField.pointSize = 20f;
        return inputField;
    }

    private static void BuildTabSummaryHeader(
        string name,
        RectTransform parent,
        TMP_FontAsset boldFont,
        string defaultText,
        out TextMeshProUGUI summaryLbl,
        out Button refreshBtn)
    {
        GameObject headerGo = CreateUiObject(name, parent);
        RectTransform rt = headerGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, 52f);

        summaryLbl = CreateTmpText("SummaryText", rt, boldFont, 21f, EspressoInkColor, TextAlignmentOptions.MidlineLeft);
        summaryLbl.text = defaultText;
        StretchFull(summaryLbl.rectTransform);
        summaryLbl.rectTransform.offsetMax = new Vector2(-140f, 0f);

        refreshBtn = CreatePillButton(
            "RefreshButton",
            rt,
            new Vector2(1f, 0.5f),
            Vector2.zero,
            new Vector2(124f, 38f),
            EspressoDarkColor,
            "새로고침",
            boldFont,
            16f,
            IvoryActiveColor);
        refreshBtn.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);

        CreateRuleLine("Divider", rt, isTop: false, height: 1.5f, SepiaBorderColor);
    }

    private static void BuildScrollableGridArea(
        string name,
        RectTransform parent,
        float topOffset,
        out ScrollRect scrollRect,
        out RectTransform gridRoot)
    {
        GameObject scrollGo = CreateUiObject(name, parent);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = Vector2.zero;
        scrollRt.offsetMax = new Vector2(0f, -topOffset);

        scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 36f;

        GameObject viewportGo = CreateUiObject("Viewport", scrollRt);
        RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
        StretchFull(viewportRt);
        Image maskImg = viewportGo.AddComponent<Image>();
        maskImg.color = Color.white;
        Mask mask = viewportGo.AddComponent<Mask>();
        mask.showMaskGraphic = false;

        GameObject gridGo = CreateUiObject("GridContent", viewportRt);
        gridRoot = gridGo.GetComponent<RectTransform>();
        gridRoot.anchorMin = new Vector2(0f, 1f);
        gridRoot.anchorMax = new Vector2(1f, 1f);
        gridRoot.pivot = new Vector2(0.5f, 1f);
        gridRoot.anchoredPosition = Vector2.zero;
        gridRoot.sizeDelta = Vector2.zero;

        GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
        grid.padding = new RectOffset(8, 8, 8, 16);
        grid.cellSize = new Vector2(656f, 128f);
        grid.spacing = new Vector2(24f, 14f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 2;

        ContentSizeFitter fitter = gridGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRt;
        scrollRect.content = gridRoot;
    }

    private static void CreateVerticalScrollContent(
        string name,
        RectTransform parent,
        float topOffset,
        out ScrollRect scrollRect,
        out RectTransform contentRt)
    {
        GameObject scrollGo = CreateUiObject(name, parent);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = Vector2.zero;
        scrollRt.offsetMax = new Vector2(0f, -topOffset);

        scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 36f;

        GameObject viewportGo = CreateUiObject("Viewport", scrollRt);
        RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
        StretchFull(viewportRt);
        Image maskImg = viewportGo.AddComponent<Image>();
        maskImg.color = Color.white;
        Mask mask = viewportGo.AddComponent<Mask>();
        mask.showMaskGraphic = false;

        GameObject contentGo = CreateUiObject("Content", viewportRt);
        contentRt = contentGo.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        VerticalLayoutGroup vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(4, 4, 4, 16);
        vlg.spacing = 14f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter fitter = contentGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRt;
        scrollRect.content = contentRt;
    }

    private static TextMeshProUGUI CreateSectionHeader(string name, RectTransform parent, TMP_FontAsset boldFont, string text)
    {
        GameObject go = CreateUiObject(name, parent);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredHeight = 36f;
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (boldFont != null) tmp.font = boldFont;
        tmp.fontSize = 21f;
        tmp.color = EspressoInkColor;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.text = text;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static RectTransform CreateFixedTwoColumnGrid(string name, RectTransform parent)
    {
        GameObject gridGo = CreateUiObject(name, parent);
        RectTransform rt = gridGo.GetComponent<RectTransform>();
        GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
        grid.padding = new RectOffset(4, 4, 2, 4);
        grid.cellSize = new Vector2(656f, 128f);
        grid.spacing = new Vector2(24f, 14f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 2;

        ContentSizeFitter fitter = gridGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return rt;
    }

    private static GameObject CreateInlineEmptyRow(string name, RectTransform parent, TMP_FontAsset bodyFont, string message)
    {
        GameObject go = CreateUiObject(name, parent);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredHeight = 76f;
        Image bg = go.AddComponent<Image>();
        ApplySlicedSprite(bg, WarmCreamColor);
        bg.raycastTarget = false;

        TextMeshProUGUI tmp = CreateTmpText("Message", go.GetComponent<RectTransform>(), bodyFont, 18f, TaupeHintColor, TextAlignmentOptions.Center);
        tmp.text = message;
        StretchFull(tmp.rectTransform);
        return go;
    }

    private static GameObject CreateEmptyBanner(string name, RectTransform parent, TMP_FontAsset bodyFont, string message)
    {
        GameObject go = CreateUiObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, -20f);
        rt.sizeDelta = new Vector2(760f, 130f);

        Image bg = go.AddComponent<Image>();
        ApplySlicedSprite(bg, WarmCreamColor);
        bg.raycastTarget = false;

        TextMeshProUGUI tmp = CreateTmpText("Message", rt, bodyFont, 20f, UmberMutedColor, TextAlignmentOptions.Center);
        tmp.text = message;
        StretchFull(tmp.rectTransform);
        tmp.rectTransform.offsetMin = new Vector2(24f, 12f);
        tmp.rectTransform.offsetMax = new Vector2(-24f, -12f);
        return go;
    }

    private static void BuildIndexTab(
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
        out GameObject accentBar,
        out GameObject badgeRoot,
        out TextMeshProUGUI badgeText,
        bool withBadge = false)
    {
        GameObject tabGo = CreateUiObject(name, parent);
        RectTransform tabRt = tabGo.GetComponent<RectTransform>();
        tabRt.anchorMin = new Vector2(0f, 1f);
        tabRt.anchorMax = new Vector2(0f, 1f);
        tabRt.pivot = new Vector2(0f, 1f);
        tabRt.anchoredPosition = new Vector2(xOffset, yOffset);
        tabRt.sizeDelta = new Vector2(104f, 134f);

        bg = tabGo.AddComponent<Image>();
        ApplySlicedSprite(bg, initiallyActive ? PaperSheetColor : TabInactiveColor);
        Outline tabOutline = tabGo.AddComponent<Outline>();
        tabOutline.effectColor = SepiaBorderColor;
        tabOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(tabGo, new Vector2(-2f, -3f));
        btn = tabGo.AddComponent<Button>();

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

        lbl = CreateTmpText("Label", tabRt, boldFont, 24f, EspressoInkColor, TextAlignmentOptions.Center);
        lbl.lineSpacing = 4f;
        lbl.text = verticalLabel;
        RectTransform lblRt = lbl.rectTransform;
        lblRt.anchorMin = Vector2.zero;
        lblRt.anchorMax = Vector2.one;
        lblRt.offsetMin = new Vector2(10f, 6f);
        lblRt.offsetMax = new Vector2(-12f, -6f);

        badgeRoot = null;
        badgeText = null;
        if (withBadge)
        {
            badgeRoot = CreateUiObject("CountBadge", tabRt);
            RectTransform bRt = badgeRoot.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 1f);
            bRt.anchorMax = new Vector2(0f, 1f);
            bRt.pivot = new Vector2(0.5f, 0.5f);
            bRt.anchoredPosition = new Vector2(18f, -18f);
            bRt.sizeDelta = new Vector2(30f, 26f);
            Image bBg = badgeRoot.AddComponent<Image>();
            ApplySlicedSprite(bBg, StampCrimsonColor);
            bBg.raycastTarget = false;
            badgeText = CreateTmpText("CountText", bRt, boldFont, 15f, IvoryActiveColor, TextAlignmentOptions.Center);
            badgeText.text = "0";
            StretchFull(badgeText.rectTransform);
            badgeRoot.SetActive(false);
        }
    }

    private static void BuildMetalClipAssembly(RectTransform boardRt)
    {
        GameObject clipRoot = CreateUiObject("MetalClip", boardRt);
        RectTransform clipRt = clipRoot.GetComponent<RectTransform>();
        clipRt.anchorMin = new Vector2(0.5f, 1f);
        clipRt.anchorMax = new Vector2(0.5f, 1f);
        clipRt.pivot = new Vector2(0.5f, 1f);
        clipRt.anchoredPosition = new Vector2(0f, 14f);
        clipRt.sizeDelta = new Vector2(220f, 54f);

        GameObject archGo = CreateUiObject("ClipArch", clipRt);
        RectTransform archRt = archGo.GetComponent<RectTransform>();
        archRt.anchorMin = new Vector2(0.5f, 1f);
        archRt.anchorMax = new Vector2(0.5f, 1f);
        archRt.pivot = new Vector2(0.5f, 1f);
        archRt.anchoredPosition = Vector2.zero;
        archRt.sizeDelta = new Vector2(104f, 30f);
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

        GameObject barGo = CreateUiObject("ClampBar", clipRt);
        RectTransform barRt = barGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0.5f, 0f);
        barRt.anchorMax = new Vector2(0.5f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = Vector2.zero;
        barRt.sizeDelta = new Vector2(216f, 26f);
        Image barImg = barGo.AddComponent<Image>();
        ApplySlicedSprite(barImg, MetalClipColor);
        barImg.raycastTarget = false;
        Outline barOutline = barGo.AddComponent<Outline>();
        barOutline.effectColor = MetalClipEdgeColor;
        barOutline.effectDistance = new Vector2(1.5f, -1.5f);
        AddSoftShadow(barGo, new Vector2(0f, -4f));

        CreateRuleLine("ClampHighlight", barRt, isTop: true, height: 3f, new Color(1f, 1f, 1f, 0.45f));
    }

    private static void WireMainLobbyButton()
    {
        GameObject lobbyRoot = PrefabUtility.LoadPrefabContents(MainLobbyPrefabPath);
        if (lobbyRoot == null)
        {
            Debug.LogWarning($"[FriendPanelPrefabBuilder] MainLobbyPanel not found at '{MainLobbyPrefabPath}'.");
            return;
        }

        try
        {
            Transform bottomLeftNav = lobbyRoot.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t.name == "bottom-left-nav");
            if (bottomLeftNav == null)
            {
                Debug.LogWarning("[FriendPanelPrefabBuilder] 'bottom-left-nav' not found in MainLobbyPanel.");
                return;
            }

            // Copy icon sprite from dormant Clan button (3_93 people icon) if available
            Sprite friendIconSprite = null;
            Transform clanBtn = bottomLeftNav.Find("MainLobbyMiniButton (1)");
            if (clanBtn != null)
            {
                Transform iconTr = clanBtn.Find("icon");
                if (iconTr != null && iconTr.TryGetComponent<Image>(out var clanIcon))
                {
                    friendIconSprite = clanIcon.sprite;
                }
            }

            Transform existing = bottomLeftNav.Find("MainLobbyMiniButton_Friend");
            GameObject friendBtnGo;
            if (existing != null)
            {
                friendBtnGo = existing.gameObject;
            }
            else
            {
                GameObject miniPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MiniButtonPrefabPath);
                if (miniPrefab == null)
                {
                    Debug.LogWarning($"[FriendPanelPrefabBuilder] MiniButton prefab not found at '{MiniButtonPrefabPath}'.");
                    return;
                }
                friendBtnGo = (GameObject)PrefabUtility.InstantiatePrefab(miniPrefab, bottomLeftNav);
                friendBtnGo.name = "MainLobbyMiniButton_Friend";
            }

            friendBtnGo.SetActive(true);

            // Place right before Setting/Quest or after Shop for clean reading
            Transform shopBtn = bottomLeftNav.Find("MainLobbyMiniButton (2)");
            if (shopBtn != null)
            {
                friendBtnGo.transform.SetSiblingIndex(shopBtn.GetSiblingIndex() + 1);
            }

            if (friendIconSprite != null)
            {
                Transform iconTr = friendBtnGo.transform.Find("icon");
                if (iconTr != null && iconTr.TryGetComponent<Image>(out var iconImg))
                {
                    iconImg.sprite = friendIconSprite;
                }
            }

            Transform labelTr = friendBtnGo.transform.Find("badge-label");
            if (labelTr != null && labelTr.TryGetComponent<TextMeshProUGUI>(out var labelTmp))
            {
                LocalizedText loc = labelTmp.GetComponent<LocalizedText>();
                if (loc != null) Object.DestroyImmediate(loc);
                labelTmp.text = "친구";
            }

            UI_NavigateButton nav = friendBtnGo.GetComponentInChildren<UI_NavigateButton>(true);
            if (nav != null)
            {
                nav.targetPanel = OutGamePanelType.Friend;
            }

            RedDotBadge badge = friendBtnGo.GetComponentInChildren<RedDotBadge>(true);
            if (badge != null)
            {
                badge.gameObject.SetActive(true);
                SerializedObject badgeSo = new SerializedObject(badge);
                SerializedProperty catProp = badgeSo.FindProperty("category");
                if (catProp != null) catProp.intValue = (int)RedDotCategory.Friend;
                SerializedProperty grpProp = badgeSo.FindProperty("groupId");
                if (grpProp != null) grpProp.intValue = 0;
                SerializedProperty tgtProp = badgeSo.FindProperty("targetId");
                if (tgtProp != null) tgtProp.intValue = 0;
                badgeSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(lobbyRoot, MainLobbyPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(lobbyRoot);
        }
    }

    private static void WireInviteFriendEmptyState(TMP_FontAsset boldFont, TMP_FontAsset bodyFont)
    {
        GameObject inviteRoot = PrefabUtility.LoadPrefabContents(InviteFriendPopupPath);
        if (inviteRoot == null)
        {
            Debug.LogWarning($"[FriendPanelPrefabBuilder] InviteFriendPopup not found at '{InviteFriendPopupPath}'.");
            return;
        }

        try
        {
            InviteFriendPopup popup = inviteRoot.GetComponent<InviteFriendPopup>();
            Transform listArea = inviteRoot.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t.name == "친구 목록 영역");
            if (popup == null || listArea == null)
            {
                Debug.LogWarning("[FriendPanelPrefabBuilder] Could not find '친구 목록 영역' on InviteFriendPopup.");
                return;
            }

            Transform existingEmpty = listArea.Find("EmptyFriendState");
            GameObject emptyGo;
            if (existingEmpty != null)
            {
                emptyGo = existingEmpty.gameObject;
            }
            else
            {
                emptyGo = CreateUiObject("EmptyFriendState", listArea.GetComponent<RectTransform>());
            }

            RectTransform emptyRt = emptyGo.GetComponent<RectTransform>();
            emptyRt.anchorMin = new Vector2(0.5f, 0.5f);
            emptyRt.anchorMax = new Vector2(0.5f, 0.5f);
            emptyRt.pivot = new Vector2(0.5f, 0.5f);
            emptyRt.anchoredPosition = Vector2.zero;
            emptyRt.sizeDelta = new Vector2(560f, 180f);

            // Rebuild children cleanly if needed
            for (int i = emptyGo.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(emptyGo.transform.GetChild(i).gameObject);
            }

            TextMeshProUGUI emptyMsg = CreateTmpText("Message", emptyRt, bodyFont, 22f, UmberMutedColor, TextAlignmentOptions.Center);
            RectTransform msgRt = emptyMsg.rectTransform;
            msgRt.anchorMin = new Vector2(0f, 0.42f);
            msgRt.anchorMax = new Vector2(1f, 0.96f);
            msgRt.offsetMin = new Vector2(16f, 0f);
            msgRt.offsetMax = new Vector2(-16f, 0f);
            emptyMsg.text = "현재 접속 중인 친구가 없습니다.\n친구 관리에서 새 친구를 추가해 보세요.";

            Button openFriendBtn = CreatePillButton(
                "OpenFriendPanelButton",
                emptyRt,
                new Vector2(0.5f, 0f),
                new Vector2(0f, 28f),
                new Vector2(210f, 48f),
                OliveGreenColor,
                "친구 관리 열기",
                boldFont,
                19f,
                IvoryActiveColor);

            emptyGo.SetActive(false);

            SerializedObject so = new SerializedObject(popup);
            so.FindProperty("emptyStateRoot").objectReferenceValue = emptyGo;
            so.FindProperty("openFriendPanelButton").objectReferenceValue = openFriendBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(inviteRoot, InviteFriendPopupPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(inviteRoot);
        }
    }

    private static Sprite[] LoadSampleCharAvatars()
    {
        var list = new List<Sprite>();
        for (int i = 1; i <= 6; i++)
        {
            string path = $"Assets/Resources/char/char_00{i}_slot.png";
            Sprite spr = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (spr != null) list.Add(spr);
        }
        return list.ToArray();
    }

    private static void CreateBackingSheet(string name, RectTransform parent, Color color, float angleZ, Vector2 minOffset, Vector2 maxOffset)
    {
        GameObject sheet = CreateUiObject(name, parent);
        RectTransform rt = sheet.GetComponent<RectTransform>();
        StretchFull(rt);
        rt.offsetMin = minOffset;
        rt.offsetMax = maxOffset;
        rt.localEulerAngles = new Vector3(0f, 0f, angleZ);

        Image img = sheet.AddComponent<Image>();
        ApplySlicedSprite(img, color);
        img.raycastTarget = false;
        Outline outline = sheet.AddComponent<Outline>();
        outline.effectColor = SepiaBorderColor;
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private static void CreateMaskingTape(string name, RectTransform parent, Vector2 anchor, Vector2 anchoredPos, Vector2 size, float angleZ)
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

    private static void ApplySlicedSprite(Image image, Color color)
    {
        if (_roundedUiSprite != null)
        {
            image.sprite = _roundedUiSprite;
            image.type = Image.Type.Sliced;
        }
        image.color = color;
    }

    private static void BindTransitionSerializedFields(UI_Transition transition, UITransitionType type, CanvasGroup uiGroup, CanvasGroup bgGroup)
    {
        SerializedObject so = new SerializedObject(transition);
        so.FindProperty("transitionType").enumValueIndex = (int)type;
        so.FindProperty("uiCanvasGroup").objectReferenceValue = uiGroup;
        SerializedProperty bgList = so.FindProperty("backgroundCanvasGroups");
        if (bgGroup != null)
        {
            bgList.arraySize = 1;
            bgList.GetArrayElementAtIndex(0).objectReferenceValue = bgGroup;
        }
        else
        {
            bgList.arraySize = 0;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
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

    private static TMP_FontAsset LoadFont(string assetPath, TMP_FontAsset fallback = null)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (font == null)
        {
            Debug.LogWarning($"[FriendPanelPrefabBuilder] Font not found at '{assetPath}'. Using fallback.");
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
