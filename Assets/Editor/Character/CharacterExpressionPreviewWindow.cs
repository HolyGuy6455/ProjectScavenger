using System;
using System.Collections.Generic;
using Scavenger.UI;
using UnityEditor;
using UnityEngine;
using PortraitProfile = Scavenger.UI.CharacterExpressionProfile;
using PortraitExpressionEntry = Scavenger.UI.CharacterExpressionEntry;

public class CharacterExpressionPreviewWindow : EditorWindow
{
    private const string DefaultDbAssetPath = "Assets/Resources/Data/CharacterExpressionDatabase.asset";

    [SerializeField] private CharacterExpressionDatabase _db;
    [SerializeField] private int _selectedProfileIndex;
    [SerializeField] private string _selectedExpressionId = CharacterExpressionIds.Default;
    [SerializeField] private bool _zoomToFace = true;
    [SerializeField] private bool _flipX;
    [SerializeField] private bool _showFaceGuide = true;
    [SerializeField] private bool _autoBlink = true;
    [SerializeField] private bool _forceBlink;

    private Vector2 _rightScroll;

    // Blink simulation state
    private bool _isBlinkingClosed;
    private double _nextBlinkTime;
    private double _blinkPhaseEndTime;
    private int _blinkSubStep; // 0: waiting, 1: first close, 2: inter-blink gap, 3: second close

    // Motion simulation state
    private CharacterMotionPreset _activeMotion = CharacterMotionPreset.None;
    private double _motionStartTime;
    private float _motionDuration = 0.38f;

    [MenuItem("Tools/Character/Expression Previewer", priority = 20)]
    public static void OpenFromMenu()
    {
        Open();
    }

    public static void Open(
        CharacterExpressionDatabase db = null,
        string profileId = null,
        string expressionId = null)
    {
        var win = GetWindow<CharacterExpressionPreviewWindow>("표정 미리보기");
        win.minSize = new Vector2(680f, 470f);
        win.InitializeTarget(db, profileId, expressionId);
        win.Show();
        win.Focus();
    }

    private void OnEnable()
    {
        EnsureDatabaseLoaded();
        ScheduleNextBlink(EditorApplication.timeSinceStartup, immediate: false);
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
    }

    private void InitializeTarget(CharacterExpressionDatabase db, string profileId, string expressionId)
    {
        if (db != null)
        {
            _db = db;
        }
        EnsureDatabaseLoaded();

        if (!string.IsNullOrWhiteSpace(profileId) && _db != null && _db.profiles != null)
        {
            string normalized = CharacterExpressionDatabase.NormalizeProfileId(profileId);
            for (int i = 0; i < _db.profiles.Count; i++)
            {
                var p = _db.profiles[i];
                if (p != null && string.Equals(
                        CharacterExpressionDatabase.NormalizeProfileId(p.profileId),
                        normalized,
                        StringComparison.OrdinalIgnoreCase))
                {
                    _selectedProfileIndex = i;
                    break;
                }
            }
        }

        if (expressionId != null)
        {
            _selectedExpressionId = CharacterExpressionIds.Normalize(expressionId);
        }

        _isBlinkingClosed = false;
        _blinkSubStep = 0;
        ScheduleNextBlink(EditorApplication.timeSinceStartup, immediate: false);
        Repaint();
    }

    private void EnsureDatabaseLoaded()
    {
        if (_db != null) return;
        _db = AssetDatabase.LoadAssetAtPath<CharacterExpressionDatabase>(DefaultDbAssetPath);
        if (_db == null)
        {
            _db = CharacterExpressionDatabase.Instance;
        }
    }

    private PortraitProfile GetSelectedProfile()
    {
        if (_db == null || _db.profiles == null || _db.profiles.Count == 0)
        {
            return null;
        }
        _selectedProfileIndex = Mathf.Clamp(_selectedProfileIndex, 0, _db.profiles.Count - 1);
        return _db.profiles[_selectedProfileIndex];
    }

    private void OnEditorUpdate()
    {
        double now = EditorApplication.timeSinceStartup;
        bool needsRepaint = false;

        if (_activeMotion != CharacterMotionPreset.None)
        {
            if (now - _motionStartTime >= _motionDuration)
            {
                _activeMotion = CharacterMotionPreset.None;
            }
            needsRepaint = true;
        }

        var profile = GetSelectedProfile();
        bool canRunBlinkTick = profile != null && !_forceBlink
            && ((_autoBlink && CharacterExpressionIds.IsDefault(_selectedExpressionId)) || _blinkSubStep > 0);

        if (canRunBlinkTick)
        {
            if (UpdateBlinkState(profile, now))
            {
                needsRepaint = true;
            }
        }
        else if (_isBlinkingClosed && !_forceBlink)
        {
            _isBlinkingClosed = false;
            _blinkSubStep = 0;
            needsRepaint = true;
        }

        if (needsRepaint)
        {
            Repaint();
        }
    }

    private bool UpdateBlinkState(PortraitProfile profile, double now)
    {
        float minInt = Mathf.Max(0.4f, profile.blinkIntervalMin);
        float maxInt = Mathf.Max(minInt, profile.blinkIntervalMax);
        float closeDur = Mathf.Max(0.03f, profile.blinkCloseDuration);
        float doubleChance = Mathf.Clamp01(profile.doubleBlinkChance);

        if (_blinkSubStep == 0)
        {
            if (now >= _nextBlinkTime)
            {
                _blinkSubStep = 1;
                _isBlinkingClosed = true;
                _blinkPhaseEndTime = now + closeDur;
                return true;
            }
            return false;
        }

        if (now < _blinkPhaseEndTime)
        {
            return false;
        }

        if (_blinkSubStep == 1)
        {
            _isBlinkingClosed = false;
            if (doubleChance > 0f && UnityEngine.Random.value < doubleChance)
            {
                _blinkSubStep = 2;
                _blinkPhaseEndTime = now + 0.09f;
            }
            else
            {
                _blinkSubStep = 0;
                _nextBlinkTime = now + UnityEngine.Random.Range(minInt, maxInt);
            }
            return true;
        }

        if (_blinkSubStep == 2)
        {
            _blinkSubStep = 3;
            _isBlinkingClosed = true;
            _blinkPhaseEndTime = now + closeDur * 0.85f;
            return true;
        }

        _isBlinkingClosed = false;
        _blinkSubStep = 0;
        _nextBlinkTime = now + UnityEngine.Random.Range(minInt, maxInt);
        return true;
    }

    private void ScheduleNextBlink(double now, bool immediate)
    {
        var profile = GetSelectedProfile();
        float minInt = profile != null ? Mathf.Max(0.4f, profile.blinkIntervalMin) : 2.6f;
        float maxInt = profile != null ? Mathf.Max(minInt, profile.blinkIntervalMax) : 5.2f;
        float closeDur = profile != null ? Mathf.Max(0.03f, profile.blinkCloseDuration) : 0.11f;

        if (immediate)
        {
            _blinkSubStep = 1;
            _isBlinkingClosed = true;
            _blinkPhaseEndTime = now + closeDur;
        }
        else
        {
            _blinkSubStep = 0;
            _isBlinkingClosed = false;
            _nextBlinkTime = now + UnityEngine.Random.Range(minInt * 0.4f, maxInt * 0.7f);
        }
    }

    private void OnGUI()
    {
        EnsureDatabaseLoaded();

        EditorGUILayout.BeginHorizontal();
        DrawPreviewPane();
        DrawControlsPane();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawPreviewPane()
    {
        EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        // Toolbar
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Toggle(!_zoomToFace, "전신", EditorStyles.toolbarButton, GUILayout.Width(52f)))
        {
            _zoomToFace = false;
        }
        if (GUILayout.Toggle(_zoomToFace, "얼굴 확대", EditorStyles.toolbarButton, GUILayout.Width(68f)))
        {
            _zoomToFace = true;
        }
        GUILayout.Space(6f);
        _flipX = GUILayout.Toggle(_flipX, "좌우 반전", EditorStyles.toolbarButton, GUILayout.Width(68f));
        _showFaceGuide = GUILayout.Toggle(_showFaceGuide, "영역 가이드", EditorStyles.toolbarButton, GUILayout.Width(78f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        Rect canvasRect = GUILayoutUtility.GetRect(280f, 320f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        EditorGUI.DrawRect(canvasRect, new Color(0.15f, 0.16f, 0.18f, 1f));

        var profile = GetSelectedProfile();
        string statusMessage;
        MessageType statusType;
        RenderPreviewStage(canvasRect, profile, out statusMessage, out statusType);

        if (!string.IsNullOrEmpty(statusMessage))
        {
            EditorGUILayout.HelpBox(statusMessage, statusType);
        }

        EditorGUILayout.EndVertical();
    }

    private void RenderPreviewStage(
        Rect canvasRect,
        PortraitProfile profile,
        out string statusMessage,
        out MessageType statusType)
    {
        statusType = MessageType.Info;

        if (_db == null)
        {
            statusMessage = "CharacterExpressionDatabase 에셋이 선택되지 않았습니다.";
            statusType = MessageType.Warning;
            return;
        }

        if (profile == null || string.IsNullOrWhiteSpace(profile.profileId))
        {
            statusMessage = "표시할 캐릭터 프로필이 없습니다.";
            statusType = MessageType.Warning;
            return;
        }

        Sprite baseSprite = _db.ResolveDefaultStandSprite(profile.profileId);
        if (baseSprite == null)
        {
            statusMessage = $"[{profile.profileId}] 기본 스탠딩 스프라이트가 없습니다.";
            statusType = MessageType.Warning;
            return;
        }

        string normalizedExpr = CharacterExpressionIds.Normalize(_selectedExpressionId);
        bool showBlink = _forceBlink || (_isBlinkingClosed && (CharacterExpressionIds.IsDefault(normalizedExpr) || _blinkSubStep > 0));

        Sprite overlaySprite = null;
        Rect normalizedRect = SanitizeRect(profile.faceNormalizedRect);
        bool resolvedOverlay = false;

        if (showBlink)
        {
            resolvedOverlay = _db.TryResolveBlink(profile.profileId, out overlaySprite, out normalizedRect, out _, out _, out _, out _);
        }
        else if (!CharacterExpressionIds.IsDefault(normalizedExpr))
        {
            resolvedOverlay = _db.TryResolveExpression(profile.profileId, normalizedExpr, out overlaySprite, out normalizedRect);
        }

        normalizedRect = SanitizeRect(normalizedRect);
        Rect guideRectNorm = normalizedRect;
        if (!showBlink && !CharacterExpressionIds.IsDefault(normalizedExpr))
        {
            var entry = FindEntry(profile, normalizedExpr);
            if (entry != null && entry.overrideFaceRect)
            {
                guideRectNorm = SanitizeRect(entry.customFaceNormalizedRect);
            }
        }

        GUI.BeginClip(canvasRect);
        {
            Rect localCanvas = new Rect(0f, 0f, canvasRect.width, canvasRect.height);
            Rect fitRect = FitAspectRect(baseSprite.rect, localCanvas, 12f);
            Rect drawnRect = _zoomToFace ? ComputeFaceZoomRect(fitRect, localCanvas, guideRectNorm) : fitRect;

            EvaluateMotion(out Vector2 motionOffset, out float motionRotDeg);
            float motionScale = fitRect.height / 700f;
            drawnRect.position += new Vector2(motionOffset.x * motionScale, -motionOffset.y * motionScale);

            Matrix4x4 prevMatrix = GUI.matrix;
            if (Mathf.Abs(motionRotDeg) > 0.01f)
            {
                Vector2 rotPivot = new Vector2(drawnRect.center.x, drawnRect.yMax);
                GUIUtility.RotateAroundPivot(-motionRotDeg, rotPivot);
            }
            if (_flipX)
            {
                GUIUtility.ScaleAroundPivot(new Vector2(-1f, 1f), drawnRect.center);
            }

            bool canSnapPixels = !_flipX && Mathf.Abs(motionRotDeg) <= 0.01f;
            DrawSprite(drawnRect, baseSprite, canvasRect.position, canSnapPixels);

            Rect overlaySlot = ToTopDownSlotRect(drawnRect, guideRectNorm);
            if (overlaySprite != null)
            {
                DrawSprite(overlaySlot, overlaySprite, canvasRect.position, canSnapPixels);
            }

            if (_showFaceGuide)
            {
                DrawWireRect(overlaySlot, new Color(0.22f, 0.88f, 1f, 0.9f), 1.5f);
            }

            GUI.matrix = prevMatrix;
        }
        GUI.EndClip();

        string displayName = string.IsNullOrWhiteSpace(profile.displayName) ? profile.profileId : profile.displayName;
        string memo;
        _db.TryGetMemo(profile.profileId, normalizedExpr, out memo);
        string memoPart = string.IsNullOrWhiteSpace(memo) ? string.Empty : $" — {memo}";

        if (showBlink && !resolvedOverlay)
        {
            statusMessage = $"[{profile.profileId}] {displayName} | 눈 감김(blink) 스프라이트가 아직 연결되지 않았습니다.";
            statusType = MessageType.Warning;
        }
        else if (!showBlink && !CharacterExpressionIds.IsDefault(normalizedExpr) && !resolvedOverlay)
        {
            statusMessage = $"[{profile.profileId}] {displayName} | 표정 '{normalizedExpr}' 오버레이 스프라이트가 미등록 상태입니다.";
            statusType = MessageType.Warning;
        }
        else if (showBlink)
        {
            statusMessage = $"[{profile.profileId}] {displayName} | 눈 감김(blink) 미리보기 중";
        }
        else
        {
            statusMessage = $"[{profile.profileId}] {displayName} | 표정: {normalizedExpr}{memoPart}";
        }
    }

    private void DrawControlsPane()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(330f), GUILayout.ExpandHeight(true));
        _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);

        DrawProfileSection();
        EditorGUILayout.Space(6f);

        var profile = GetSelectedProfile();
        if (profile != null)
        {
            DrawExpressionListSection(profile);
            EditorGUILayout.Space(6f);
            DrawBlinkSection(profile);
            EditorGUILayout.Space(6f);
            DrawMotionSection();
            EditorGUILayout.Space(6f);
            DrawFaceRectSection(profile);
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawProfileSection()
    {
        EditorGUILayout.LabelField("DB & 캐릭터 선택", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        _db = (CharacterExpressionDatabase)EditorGUILayout.ObjectField(_db, typeof(CharacterExpressionDatabase), false);
        using (new EditorGUI.DisabledScope(_db == null))
        {
            if (GUILayout.Button("DB 선택", GUILayout.Width(64f)))
            {
                EditorGUIUtility.PingObject(_db);
                Selection.activeObject = _db;
            }
        }
        EditorGUILayout.EndHorizontal();

        if (_db == null || _db.profiles == null || _db.profiles.Count == 0)
        {
            EditorGUILayout.HelpBox("등록된 캐릭터 프로필이 없습니다.", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        var labels = new string[_db.profiles.Count];
        for (int i = 0; i < _db.profiles.Count; i++)
        {
            var p = _db.profiles[i];
            if (p == null)
            {
                labels[i] = $"(null #{i})";
                continue;
            }
            string namePart = string.IsNullOrWhiteSpace(p.displayName) ? string.Empty : $" ({p.displayName})";
            labels[i] = p.profileId + namePart;
        }

        _selectedProfileIndex = Mathf.Clamp(_selectedProfileIndex, 0, labels.Length - 1);
        int nextIdx = EditorGUILayout.Popup("캐릭터", _selectedProfileIndex, labels);
        if (nextIdx != _selectedProfileIndex)
        {
            _selectedProfileIndex = nextIdx;
            _selectedExpressionId = CharacterExpressionIds.Default;
            ScheduleNextBlink(EditorApplication.timeSinceStartup, immediate: false);
        }

        var activeProfile = _db.profiles[_selectedProfileIndex];
        if (activeProfile != null && !string.IsNullOrWhiteSpace(activeProfile.characterMemo))
        {
            EditorGUILayout.LabelField(activeProfile.characterMemo, EditorStyles.wordWrappedMiniLabel);
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawExpressionListSection(PortraitProfile profile)
    {
        EditorGUILayout.LabelField("표정 목록", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        DrawExpressionRow(profile, CharacterExpressionIds.Default, "기본 표정 (주기적 눈 깜빡임)", isDefault: true);

        if (profile.expressions != null)
        {
            for (int i = 0; i < profile.expressions.Count; i++)
            {
                var entry = profile.expressions[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.expressionId)) continue;
                DrawExpressionRow(profile, entry.expressionId.Trim(), entry.memo, isDefault: false);
            }
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawExpressionRow(PortraitProfile profile, string exprId, string memo, bool isDefault)
    {
        bool isSelected = string.Equals(
            CharacterExpressionIds.Normalize(_selectedExpressionId),
            CharacterExpressionIds.Normalize(exprId),
            StringComparison.OrdinalIgnoreCase);

        bool hasSprite = isDefault
            ? _db.ResolveDefaultStandSprite(profile.profileId) != null
            : _db.TryResolveExpression(profile.profileId, exprId, out _, out _);

        Color prevBg = GUI.backgroundColor;
        if (isSelected)
        {
            GUI.backgroundColor = new Color(0.55f, 0.85f, 1f, 1f);
        }

        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        string statusDot = hasSprite ? "●" : "○";
        Color prevColor = GUI.contentColor;
        GUI.contentColor = hasSprite ? new Color(0.45f, 0.92f, 0.55f) : new Color(0.65f, 0.65f, 0.65f);
        GUILayout.Label(statusDot, GUILayout.Width(14f));
        GUI.contentColor = prevColor;

        string label = string.IsNullOrWhiteSpace(memo) ? exprId : $"{exprId}  ({memo})";
        if (GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(true)))
        {
            _selectedExpressionId = exprId;
            _forceBlink = false;
            ScheduleNextBlink(EditorApplication.timeSinceStartup, immediate: false);
        }
        EditorGUILayout.EndHorizontal();

        GUI.backgroundColor = prevBg;
    }

    private void DrawBlinkSection(PortraitProfile profile)
    {
        EditorGUILayout.LabelField("눈 깜빡임 테스트", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        bool hasBlink = _db.TryResolveBlink(profile.profileId, out _, out _, out _, out _, out _, out _);
        EditorGUILayout.LabelField("깜빡임 파츠", hasBlink ? "연결됨" : "미등록");

        _autoBlink = EditorGUILayout.Toggle("자동 깜빡임 (default)", _autoBlink);
        _forceBlink = EditorGUILayout.Toggle("눈 감김 강제 유지", _forceBlink);

        using (new EditorGUI.DisabledScope(!hasBlink))
        {
            if (GUILayout.Button("지금 1회 깜빡임"))
            {
                _forceBlink = false;
                ScheduleNextBlink(EditorApplication.timeSinceStartup, immediate: true);
            }
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawMotionSection()
    {
        EditorGUILayout.LabelField("모션 테스트", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();

        DrawMotionButton("Bounce", CharacterMotionPreset.Bounce, 0.35f);
        DrawMotionButton("Jump", CharacterMotionPreset.Jump, 0.42f);
        DrawMotionButton("Nod", CharacterMotionPreset.Nod, 0.38f);
        DrawMotionButton("Shake", CharacterMotionPreset.Shake, 0.42f);
        DrawMotionButton("Tilt", CharacterMotionPreset.Tilt, 0.40f);

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void DrawMotionButton(string label, CharacterMotionPreset preset, float duration)
    {
        if (GUILayout.Button(label, EditorStyles.miniButton))
        {
            _activeMotion = preset;
            _motionDuration = duration;
            _motionStartTime = EditorApplication.timeSinceStartup;
        }
    }

    private void DrawFaceRectSection(PortraitProfile profile)
    {
        string normalizedExpr = CharacterExpressionIds.Normalize(_selectedExpressionId);
        PortraitExpressionEntry entry = !CharacterExpressionIds.IsDefault(normalizedExpr)
            ? FindEntry(profile, normalizedExpr)
            : null;
        bool editingEntryCustomRect = entry != null && entry.overrideFaceRect;

        string header = editingEntryCustomRect
            ? $"얼굴 영역 (표정 '{normalizedExpr}' 커스텀)"
            : "얼굴 영역 (캐릭터 공용 faceNormalizedRect)";
        EditorGUILayout.LabelField(header, EditorStyles.boldLabel);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        Rect targetRect = editingEntryCustomRect ? entry.customFaceNormalizedRect : profile.faceNormalizedRect;
        EditorGUI.BeginChangeCheck();
        float x = EditorGUILayout.Slider("X", targetRect.x, 0f, 1f);
        float y = EditorGUILayout.Slider("Y", targetRect.y, 0f, 1f);
        float w = EditorGUILayout.Slider("Width", targetRect.width, 0.01f, 1f);
        float h = EditorGUILayout.Slider("Height", targetRect.height, 0.01f, 1f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_db, "Adjust Face Normalized Rect");
            Rect updated = new Rect(x, y, w, h);
            if (editingEntryCustomRect)
            {
                entry.customFaceNormalizedRect = updated;
            }
            else
            {
                profile.faceNormalizedRect = updated;
            }
            EditorUtility.SetDirty(_db);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("전체 캔버스 (0,0,1,1)", EditorStyles.miniButton))
        {
            Undo.RecordObject(_db, "Reset Face Normalized Rect");
            var full = new Rect(0f, 0f, 1f, 1f);
            if (editingEntryCustomRect)
            {
                entry.customFaceNormalizedRect = full;
            }
            else
            {
                profile.faceNormalizedRect = full;
            }
            EditorUtility.SetDirty(_db);
        }
        if (GUILayout.Button("변경사항 저장", EditorStyles.miniButton))
        {
            EditorUtility.SetDirty(_db);
            AssetDatabase.SaveAssets();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    private void EvaluateMotion(out Vector2 offset, out float rotDeg)
    {
        offset = Vector2.zero;
        rotDeg = 0f;
        if (_activeMotion == CharacterMotionPreset.None) return;

        float t = Mathf.Clamp01((float)(EditorApplication.timeSinceStartup - _motionStartTime) / Mathf.Max(0.15f, _motionDuration));
        switch (_activeMotion)
        {
            case CharacterMotionPreset.Bounce:
                offset = new Vector2(0f, Mathf.Sin(t * Mathf.PI) * 28f);
                break;
            case CharacterMotionPreset.Jump:
                offset = new Vector2(0f, Mathf.Sin(t * Mathf.PI) * 58f);
                break;
            case CharacterMotionPreset.Nod:
                float wave = Mathf.Sin(t * Mathf.PI * 2f);
                offset = new Vector2(0f, wave > 0f ? -wave * 18f : -Mathf.Abs(wave) * 10f);
                break;
            case CharacterMotionPreset.Shake:
                offset = new Vector2(Mathf.Sin(t * Mathf.PI * 8f) * 20f * (1f - t), 0f);
                break;
            case CharacterMotionPreset.Tilt:
                rotDeg = Mathf.Sin(t * Mathf.PI) * 5.5f;
                break;
        }
    }

    private static Rect ComputeFaceZoomRect(Rect fitRect, Rect canvasRect, Rect faceNorm)
    {
        float targetFill = 0.56f;
        float zoom = Mathf.Clamp(
            Mathf.Min(targetFill / Mathf.Max(0.12f, faceNorm.width), targetFill / Mathf.Max(0.12f, faceNorm.height)),
            1.4f,
            3.6f);

        float zoomedW = fitRect.width * zoom;
        float zoomedH = fitRect.height * zoom;
        float cxNorm = faceNorm.center.x;
        float cyTopNorm = 1f - faceNorm.center.y;

        float x = canvasRect.center.x - cxNorm * zoomedW;
        float y = canvasRect.center.y - cyTopNorm * zoomedH;
        return new Rect(x, y, zoomedW, zoomedH);
    }

    private static Rect FitAspectRect(Rect sourceRect, Rect container, float padding)
    {
        float availW = Mathf.Max(1f, container.width - padding * 2f);
        float availH = Mathf.Max(1f, container.height - padding * 2f);
        float spriteAspect = sourceRect.width / Mathf.Max(1f, sourceRect.height);
        float containerAspect = availW / availH;

        float w, h;
        if (spriteAspect > containerAspect)
        {
            w = availW;
            h = availW / spriteAspect;
        }
        else
        {
            h = availH;
            w = availH * spriteAspect;
        }

        return new Rect(
            container.x + (container.width - w) * 0.5f,
            container.y + (container.height - h) * 0.5f,
            w,
            h);
    }

    private static Rect ToTopDownSlotRect(Rect drawnRect, Rect normalizedBottomUp)
    {
        return new Rect(
            drawnRect.x + normalizedBottomUp.xMin * drawnRect.width,
            drawnRect.yMax - normalizedBottomUp.yMax * drawnRect.height,
            normalizedBottomUp.width * drawnRect.width,
            normalizedBottomUp.height * drawnRect.height);
    }

    private static void DrawSprite(Rect rect, Sprite sprite, Vector2 clipOrigin, bool snapPixels)
    {
        if (sprite == null || sprite.texture == null) return;
        Texture tex = sprite.texture;
        Rect sr = sprite.rect;
        if (sr.width <= 0.001f || sr.height <= 0.001f || rect.width <= 0.001f || rect.height <= 0.001f) return;

        bool usePackedRect = sprite.packed;
        Rect tr = usePackedRect ? sprite.textureRect : sr;
        Vector2 offset = usePackedRect ? sprite.textureRectOffset : Vector2.zero;

        float scaleX = rect.width / sr.width;
        float scaleY = rect.height / sr.height;
        Rect drawRect = new Rect(
            rect.x + offset.x * scaleX,
            rect.yMax - (offset.y + tr.height) * scaleY,
            tr.width * scaleX,
            tr.height * scaleY);

        Rect uv = new Rect(
            tr.x / tex.width,
            tr.y / tex.height,
            tr.width / tex.width,
            tr.height / tex.height);

        if (snapPixels)
        {
            float ppp = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float snapXMin = Mathf.Ceil((drawRect.xMin + clipOrigin.x) * ppp) / ppp - clipOrigin.x;
            float snapXMax = Mathf.Floor((drawRect.xMax + clipOrigin.x) * ppp) / ppp - clipOrigin.x;
            float snapYMin = Mathf.Ceil((drawRect.yMin + clipOrigin.y) * ppp) / ppp - clipOrigin.y;
            float snapYMax = Mathf.Floor((drawRect.yMax + clipOrigin.y) * ppp) / ppp - clipOrigin.y;

            if (snapXMax > snapXMin + 0.5f && snapYMax > snapYMin + 0.5f)
            {
                float tLeft = Mathf.Clamp01((snapXMin - drawRect.xMin) / drawRect.width);
                float tRight = Mathf.Clamp01((drawRect.xMax - snapXMax) / drawRect.width);
                float tTop = Mathf.Clamp01((snapYMin - drawRect.yMin) / drawRect.height);
                float tBottom = Mathf.Clamp01((drawRect.yMax - snapYMax) / drawRect.height);

                uv = Rect.MinMaxRect(
                    uv.xMin + tLeft * uv.width,
                    uv.yMin + tBottom * uv.height,
                    uv.xMax - tRight * uv.width,
                    uv.yMax - tTop * uv.height);
                drawRect = Rect.MinMaxRect(snapXMin, snapYMin, snapXMax, snapYMax);
            }
        }

        GUI.DrawTextureWithTexCoords(drawRect, tex, uv, alphaBlend: true);
    }

    private static void DrawWireRect(Rect r, Color color, float thickness)
    {
        EditorGUI.DrawRect(new Rect(r.xMin, r.yMin, r.width, thickness), color);
        EditorGUI.DrawRect(new Rect(r.xMin, r.yMax - thickness, r.width, thickness), color);
        EditorGUI.DrawRect(new Rect(r.xMin, r.yMin, thickness, r.height), color);
        EditorGUI.DrawRect(new Rect(r.xMax - thickness, r.yMin, thickness, r.height), color);
    }

    private static PortraitExpressionEntry FindEntry(PortraitProfile profile, string exprId)
    {
        if (profile == null || profile.expressions == null) return null;
        for (int i = 0; i < profile.expressions.Count; i++)
        {
            var e = profile.expressions[i];
            if (e == null || string.IsNullOrWhiteSpace(e.expressionId)) continue;
            if (string.Equals(e.expressionId.Trim(), exprId, StringComparison.OrdinalIgnoreCase))
            {
                return e;
            }
        }
        return null;
    }

    private static Rect SanitizeRect(Rect r)
    {
        if (r.width <= 0.001f || r.height <= 0.001f)
        {
            return new Rect(0f, 0f, 1f, 1f);
        }
        return r;
    }
}
