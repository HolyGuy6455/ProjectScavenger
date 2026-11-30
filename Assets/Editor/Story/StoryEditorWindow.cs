using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Scavenger.Audio;
using Scavenger.Story;
using Scavenger.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class StoryEditorWindow : EditorWindow
{
    private const string StoriesDirRelative = "Assets/GameData/Stories";

    private readonly StoryEditorAssetCache _assets = new StoryEditorAssetCache();
    private readonly List<string> _scriptFiles = new List<string>();

    private StoryScriptData _currentScript;
    private string _currentFilePath;
    private int _selectedStepIndex = -1;
    private bool _isDirty;
    private bool _editPreviewEnabled = true;
    private LanguageCode _previewLanguage = LanguageCode.KO;

    // Inline localization editing buffer for the selected step
    private string _locBufferKey = string.Empty;
    private string _locKo = string.Empty;
    private string _locEn = string.Empty;
    private string _locJa = string.Empty;

    private string _newScriptName = "story_ch01_ep02";
    private Vector2 _fileListScroll;
    private Vector2 _timelineScroll;
    private Vector2 _inspectorScroll;

    [MenuItem("Tools/Story/Story Authoring Studio", priority = 10)]
    public static void ShowWindow()
    {
        var window = GetWindow<StoryEditorWindow>("Story Authoring Studio");
        window.minSize = new Vector2(1060f, 640f);
    }

    private void OnEnable()
    {
        LocalizationManager.ReloadEditorTsvCache();
        _previewLanguage = LocalizationManager.CurrentLanguage;
        _assets.Refresh();
        RefreshScriptFileList();
        if (_currentScript == null && _scriptFiles.Count > 0)
        {
            LoadScriptFromFile(_scriptFiles[0]);
        }
    }

    private void OnGUI()
    {
        DrawToolbar();

        EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
        DrawScriptFilePane();
        DrawTimelinePane();
        DrawInspectorPane();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (GUILayout.Button("씬 열기", EditorStyles.toolbarButton, GUILayout.Width(64f)))
        {
            OpenAuthoringScene();
        }

        using (new EditorGUI.DisabledScope(_currentScript == null))
        {
            string saveLabel = _isDirty ? "저장 *" : "저장";
            if (GUILayout.Button(saveLabel, EditorStyles.toolbarButton, GUILayout.Width(58f)))
            {
                SaveCurrentScript();
            }

            if (GUILayout.Button("유효성 검사", EditorStyles.toolbarButton, GUILayout.Width(84f)))
            {
                ValidateCurrentScript();
            }

            if (GUILayout.Button("Localization 동기화", EditorStyles.toolbarButton, GUILayout.Width(124f)))
            {
                SyncCurrentScriptLocalizationToTsv();
            }
        }

        if (GUILayout.Button("바이너리 빌드", EditorStyles.toolbarButton, GUILayout.Width(90f)))
        {
            DataConverterEditor.ConvertStoryScriptsStatic();
            LocalizationEditorUtility.ConvertLocalizationTsvToBytes();
        }

        GUILayout.FlexibleSpace();

        bool nextPreview = GUILayout.Toggle(_editPreviewEnabled, "Edit 미리보기", EditorStyles.toolbarButton, GUILayout.Width(96f));
        if (nextPreview != _editPreviewEnabled)
        {
            _editPreviewEnabled = nextPreview;
            if (_editPreviewEnabled) RefreshEditModePreview();
        }

        LanguageCode nextLang = (LanguageCode)EditorGUILayout.EnumPopup(_previewLanguage, EditorStyles.toolbarDropDown, GUILayout.Width(54f));
        if (nextLang != _previewLanguage)
        {
            _previewLanguage = nextLang;
            LocalizationManager.SetLanguage(_previewLanguage);
            _assets.Refresh();
            RefreshEditModePreview();
        }

        using (new EditorGUI.DisabledScope(_currentScript == null || _currentScript.steps.Count == 0))
        {
            if (GUILayout.Button("▶ 처음부터", EditorStyles.toolbarButton, GUILayout.Width(80f)))
            {
                PlayInAuthoringScene(0);
            }
            if (GUILayout.Button("▶ 선택 스텝부터", EditorStyles.toolbarButton, GUILayout.Width(106f)))
            {
                PlayInAuthoringScene(Mathf.Max(0, _selectedStepIndex));
            }
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawScriptFilePane()
    {
        EditorGUILayout.BeginVertical("box", GUILayout.Width(220f), GUILayout.ExpandHeight(true));
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("스토리 스크립트", EditorStyles.boldLabel);
        if (GUILayout.Button("새로고침", GUILayout.Width(60f)))
        {
            _assets.Refresh();
            RefreshScriptFileList();
        }
        EditorGUILayout.EndHorizontal();

        _fileListScroll = EditorGUILayout.BeginScrollView(_fileListScroll);
        foreach (string path in _scriptFiles)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            bool selected = string.Equals(path, _currentFilePath, StringComparison.OrdinalIgnoreCase);
            GUI.backgroundColor = selected ? new Color(0.45f, 0.78f, 0.95f) : Color.white;
            if (GUILayout.Button(name, GUILayout.Height(24f)))
            {
                if (!selected && ConfirmDiscardIfDirty())
                {
                    LoadScriptFromFile(path);
                }
            }
            GUI.backgroundColor = Color.white;
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(4f);
        GUILayout.Label("새 스토리 생성", EditorStyles.miniBoldLabel);
        _newScriptName = EditorGUILayout.TextField(_newScriptName);
        if (GUILayout.Button("+ 새 스크립트 생성"))
        {
            CreateNewScript(_newScriptName);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawTimelinePane()
    {
        EditorGUILayout.BeginVertical("box", GUILayout.Width(320f), GUILayout.ExpandHeight(true));

        if (_currentScript == null)
        {
            GUILayout.Label("왼쪽에서 스토리 파일을 선택하세요.");
            EditorGUILayout.EndVertical();
            return;
        }

        GUILayout.Label($"타임라인 ({_currentScript.scriptId}) · {_currentScript.steps.Count} 스텝", EditorStyles.boldLabel);

        _timelineScroll = EditorGUILayout.BeginScrollView(_timelineScroll);
        for (int i = 0; i < _currentScript.steps.Count; i++)
        {
            StoryStep step = _currentScript.steps[i];
            bool selected = i == _selectedStepIndex;
            GUI.backgroundColor = selected ? new Color(0.95f, 0.85f, 0.55f) : new Color(0.92f, 0.92f, 0.92f);
            EditorGUILayout.BeginVertical("box");
            GUI.backgroundColor = Color.white;

            string typeTag = step.stepType switch
            {
                StoryStepType.Dialogue => "대사",
                StoryStepType.Narration => "나레",
                _ => "연출"
            };
            string speaker = string.Empty;
            if (step.stepType == StoryStepType.Dialogue || step.stepType == StoryStepType.DirectorCut)
            {
                string speakerActorId = step.ResolveSpeakerActorId();
                speaker = !string.IsNullOrEmpty(speakerActorId)
                    ? _assets.GetActorLabel(speakerActorId)
                    : (step.stepType == StoryStepType.Dialogue ? step.customSpeakerFallback : string.Empty);
            }
            string badges = BuildActionBadges(step);
            string preview = step.stepType == StoryStepType.DirectorCut
                ? (step.waitForAdvance ? "(무대사 연출 · 클릭 대기)" : "(무대사 연출 컷)")
                : TrimPreview(step.GetLocalizedText(), 26);

            string header = $"#{i + 1:D2} [{typeTag}] {speaker}  {badges}";
            if (GUILayout.Button($"{header}\n{preview}", new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true }))
            {
                SelectStep(i);
            }

            EditorGUILayout.EndVertical();
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("+ 대사")) AddStep(StoryStepType.Dialogue);
        if (GUILayout.Button("+ 나레이션")) AddStep(StoryStepType.Narration);
        if (GUILayout.Button("+ 감정컷")) AddSilentReactionStep();
        if (GUILayout.Button("+ 연출")) AddStep(StoryStepType.DirectorCut);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(_selectedStepIndex <= 0))
        {
            if (GUILayout.Button("▲ 위로")) MoveStep(_selectedStepIndex, -1);
        }
        using (new EditorGUI.DisabledScope(_selectedStepIndex < 0 || _selectedStepIndex >= _currentScript.steps.Count - 1))
        {
            if (GUILayout.Button("▼ 아래로")) MoveStep(_selectedStepIndex, 1);
        }
        using (new EditorGUI.DisabledScope(_selectedStepIndex < 0))
        {
            if (GUILayout.Button("복제")) DuplicateStep(_selectedStepIndex);
            if (GUILayout.Button("삭제")) DeleteStep(_selectedStepIndex);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    private void DrawInspectorPane()
    {
        EditorGUILayout.BeginVertical("box", GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        if (_currentScript == null || _selectedStepIndex < 0 || _selectedStepIndex >= _currentScript.steps.Count)
        {
            GUILayout.Label("타임라인에서 스텝을 선택하면 상세 편집기와 연출 목록이 표시됩니다.");
            EditorGUILayout.EndVertical();
            return;
        }

        StoryStep step = _currentScript.steps[_selectedStepIndex];
        _inspectorScroll = EditorGUILayout.BeginScrollView(_inspectorScroll);

        EditorGUI.BeginChangeCheck();

        // 1. Step basic fields
        EditorGUILayout.BeginVertical("box");
        GUILayout.Label($"스텝 #{_selectedStepIndex + 1:D2} 설정", EditorStyles.boldLabel);
        step.stepId = EditorGUILayout.TextField("Step ID", step.stepId);
        step.stepType = (StoryStepType)EditorGUILayout.EnumPopup("Step Type", step.stepType);

        if (step.stepType == StoryStepType.Dialogue)
        {
            DrawSpeakerDropdown(step);
            if (step.speakerCharId <= 0)
            {
                step.speakerActorId = EditorGUILayout.TextField("NPC / 액터 ID", step.speakerActorId);
                step.customSpeakerLocKey = EditorGUILayout.TextField("커스텀 화자 LocKey", step.customSpeakerLocKey);
                step.customSpeakerFallback = EditorGUILayout.TextField("커스텀 화자 이름", step.customSpeakerFallback);
            }
            step.autoFocusSpeaker = EditorGUILayout.Toggle("화자 자동 강조 (비화자 Dim)", step.autoFocusSpeaker);
        }
        else if (step.stepType == StoryStepType.DirectorCut)
        {
            step.waitForAdvance = EditorGUILayout.Toggle("연출 후 클릭 대기 (대사창 없음)", step.waitForAdvance);
            DrawSpeakerDropdown(step);
            step.autoFocusSpeaker = EditorGUILayout.Toggle("강조 캐릭터만 밝게 (비대상 Dim)", step.autoFocusSpeaker);
        }
        EditorGUILayout.EndVertical();

        // 2. Text & Localization section
        if (step.stepType != StoryStepType.DirectorCut)
        {
            DrawLocalizationBlock(step);
        }

        bool stepChanged = EditorGUI.EndChangeCheck();

        // 3. Actions list
        EditorGUILayout.Space(6f);
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label($"연출 액션 ({step.actions.Count})", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("+ 연출 추가", GUILayout.Width(110f), GUILayout.Height(22f)))
        {
            ShowAddActionMenu(step);
        }
        EditorGUILayout.EndHorizontal();

        bool actionsChanged = DrawActionsList(step);

        EditorGUILayout.EndScrollView();

        if (stepChanged || actionsChanged)
        {
            _isDirty = true;
            RefreshEditModePreview();
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawSpeakerDropdown(StoryStep step)
    {
        var options = new List<string> { "0: 없음 / 커스텀 화자" };
        var actorIds = new List<string> { string.Empty };
        var playableIds = new List<int> { 0 };
        var displayNames = new List<string> { string.Empty };

        string currentActorId = step.ResolveSpeakerActorId();
        int currentIdx = 0;

        foreach (var actor in _assets.Actors)
        {
            if (!string.IsNullOrEmpty(currentActorId)
                && string.Equals(actor.actorId, currentActorId, StringComparison.OrdinalIgnoreCase))
            {
                currentIdx = actorIds.Count;
            }
            options.Add(actor.label);
            actorIds.Add(actor.actorId);
            playableIds.Add(actor.playableCharId);
            displayNames.Add(actor.label);
        }

        int nextIdx = EditorGUILayout.Popup("화자 (Char / NPC)", currentIdx, options.ToArray());
        if (nextIdx != currentIdx)
        {
            if (nextIdx == 0)
            {
                step.speakerCharId = 0;
                step.speakerActorId = string.Empty;
            }
            else if (playableIds[nextIdx] > 0)
            {
                step.speakerCharId = playableIds[nextIdx];
                step.speakerActorId = string.Empty;
            }
            else
            {
                step.speakerCharId = 0;
                step.speakerActorId = actorIds[nextIdx];
            }
        }
    }

    private void DrawLocalizationBlock(StoryStep step)
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginVertical("box");
        GUILayout.Label("대사 & 다국어 (locKey)", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        step.locKey = EditorGUILayout.TextField("LocKey", step.locKey);
        if (GUILayout.Button("자동 생성", GUILayout.Width(76f)))
        {
            string prefix = _currentScript.scriptId.ToUpperInvariant();
            step.locKey = $"{prefix}_{_selectedStepIndex + 1:D3}";
            LoadLocBufferForStep(step);
        }
        if (GUILayout.Button("TSV에서 읽기", GUILayout.Width(96f)))
        {
            LoadLocBufferForStep(step, force: true);
        }
        EditorGUILayout.EndHorizontal();

        if (!string.Equals(_locBufferKey, step.locKey, StringComparison.Ordinal))
        {
            LoadLocBufferForStep(step);
        }

        GUILayout.Label("한국어 (KO · Fallback 동시 반영)");
        _locKo = EditorGUILayout.TextArea(_locKo, GUILayout.Height(46f));
        step.fallbackText = _locKo;

        GUILayout.Label("영어 (EN)");
        _locEn = EditorGUILayout.TextArea(_locEn, GUILayout.Height(36f));

        GUILayout.Label("일본어 (JA)");
        _locJa = EditorGUILayout.TextArea(_locJa, GUILayout.Height(36f));

        EditorGUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(step.locKey)))
        {
            if (GUILayout.Button("이 키 Localization.tsv에 저장", GUILayout.Width(190f)))
            {
                UpsertStepLocalization(step, _selectedStepIndex, _locKo, _locEn, _locJa);
                RefreshEditModePreview();
            }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private bool DrawActionsList(StoryStep step)
    {
        bool changed = false;
        for (int i = 0; i < step.actions.Count; i++)
        {
            StoryAction action = step.actions[i];
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"[{i + 1}] {GetActionTitle(action.actionType)}", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(i == 0))
            {
                if (GUILayout.Button("▲", GUILayout.Width(24f))) { SwapActions(step.actions, i, i - 1); changed = true; break; }
            }
            using (new EditorGUI.DisabledScope(i == step.actions.Count - 1))
            {
                if (GUILayout.Button("▼", GUILayout.Width(24f))) { SwapActions(step.actions, i, i + 1); changed = true; break; }
            }
            if (GUILayout.Button("X", GUILayout.Width(24f)))
            {
                step.actions.RemoveAt(i);
                changed = true;
                break;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUI.BeginChangeCheck();
            DrawActionFields(action);
            if (EditorGUI.EndChangeCheck()) changed = true;

            EditorGUILayout.EndVertical();
        }
        return changed;
    }

    private void DrawActionFields(StoryAction action)
    {
        switch (action.actionType)
        {
            case StoryActionType.CharShow:
                DrawCharActionPicker(action, allowZeroAll: false);
                DrawSpriteDropdown("스탠딩 일러스트", ref action.spritePath, _assets.StandingSpritePaths, isSquareThumb: true);
                DrawExpressionField(action.ResolveActorId(), ref action.expression, allowKeepCurrent: false);
                action.slot = (StorySlot)EditorGUILayout.EnumPopup("슬롯 위치", action.slot);
                action.offsetX = EditorGUILayout.FloatField("오프셋 X", action.offsetX);
                action.offsetY = EditorGUILayout.FloatField("오프셋 Y", action.offsetY);
                action.scale = EditorGUILayout.Slider("크기 (Scale)", action.scale <= 0.01f ? 1f : action.scale, 0.5f, 1.5f);
                action.flipX = EditorGUILayout.Toggle("좌우 반전 (FlipX)", action.flipX);
                action.charTransition = (StoryCharTransition)EditorGUILayout.EnumPopup("등장 연출", action.charTransition);
                action.emoteType = (StoryEmoteType)EditorGUILayout.EnumPopup("감정 아이콘", action.emoteType);
                action.duration = EditorGUILayout.FloatField("재생 시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.CharMove:
                DrawCharActionPicker(action, allowZeroAll: false);
                action.slot = (StorySlot)EditorGUILayout.EnumPopup("목표 슬롯", action.slot);
                action.offsetX = EditorGUILayout.FloatField("오프셋 X", action.offsetX);
                action.offsetY = EditorGUILayout.FloatField("오프셋 Y", action.offsetY);
                action.duration = EditorGUILayout.FloatField("이동 시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.CharHide:
                DrawCharActionPicker(action, allowZeroAll: true);
                action.charTransition = (StoryCharTransition)EditorGUILayout.EnumPopup("퇴장 연출", action.charTransition);
                action.duration = EditorGUILayout.FloatField("퇴장 시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.CharAnim:
                DrawCharActionPicker(action, allowZeroAll: false);
                action.animPreset = (StoryCharAnimPreset)EditorGUILayout.EnumPopup("모션 프리셋", action.animPreset);
                DrawExpressionField(action.ResolveActorId(), ref action.expression, allowKeepCurrent: true);
                action.emoteType = (StoryEmoteType)EditorGUILayout.EnumPopup("감정 아이콘", action.emoteType);
                action.duration = EditorGUILayout.FloatField("재생 시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.CharExpression:
                DrawCharActionPicker(action, allowZeroAll: false);
                DrawExpressionField(action.ResolveActorId(), ref action.expression, allowKeepCurrent: false);
                action.emoteType = (StoryEmoteType)EditorGUILayout.EnumPopup("감정 아이콘 (선택)", action.emoteType);
                break;

            case StoryActionType.BgChange:
                DrawSpriteDropdown("배경 일러스트", ref action.bgPath, _assets.BackgroundPaths, isSquareThumb: false);
                action.bgTransition = (StoryBgTransition)EditorGUILayout.EnumPopup("전환 방식", action.bgTransition);
                action.duration = EditorGUILayout.FloatField("전환 시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.ScreenFade:
                action.fadeColor = EditorGUILayout.ColorField("페이드 색상", action.fadeColor);
                action.targetAlpha = EditorGUILayout.Slider("목표 불투명도 (1=암전, 0=밝아짐)", action.targetAlpha, 0f, 1f);
                action.duration = EditorGUILayout.FloatField("시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.ScreenEffect:
                action.screenEffect = (StoryScreenEffectType)EditorGUILayout.EnumPopup("화면 효과", action.screenEffect);
                action.intensity = EditorGUILayout.Slider("강도", action.intensity, 0.2f, 2.5f);
                action.duration = EditorGUILayout.FloatField("시간(초)", action.duration);
                action.waitForCompletion = EditorGUILayout.Toggle("완료 대기", action.waitForCompletion);
                break;

            case StoryActionType.PlayBgm:
            case StoryActionType.PlaySfx:
                action.soundKey = (SoundKey)EditorGUILayout.EnumPopup("SoundKey (FMOD)", action.soundKey);
                break;

            case StoryActionType.StopBgm:
                action.duration = EditorGUILayout.FloatField("페이드아웃 (0=즉시)", action.duration);
                break;

            case StoryActionType.Wait:
                action.duration = EditorGUILayout.FloatField("대기 시간(초)", action.duration);
                action.waitForCompletion = true;
                break;
        }
    }

    private void DrawCharActionPicker(StoryAction action, bool allowZeroAll)
    {
        var labels = new List<string>();
        var actorIds = new List<string>();
        var playableIds = new List<int>();

        labels.Add(allowZeroAll ? "ALL: 모든 캐릭터 퇴장" : "(Actor ID 직접 입력)");
        actorIds.Add(string.Empty);
        playableIds.Add(0);

        string currentActorId = action.ResolveActorId();
        int currentIdx = 0;

        foreach (var actor in _assets.Actors)
        {
            if (!string.IsNullOrEmpty(currentActorId)
                && string.Equals(actor.actorId, currentActorId, StringComparison.OrdinalIgnoreCase))
            {
                currentIdx = actorIds.Count;
            }
            labels.Add(actor.label);
            actorIds.Add(actor.actorId);
            playableIds.Add(actor.playableCharId);
        }

        int nextIdx = EditorGUILayout.Popup("대상 액터", currentIdx, labels.ToArray());
        if (nextIdx != currentIdx)
        {
            if (nextIdx == 0)
            {
                action.charId = 0;
                if (allowZeroAll) action.actorId = string.Empty;
            }
            else if (playableIds[nextIdx] > 0)
            {
                action.charId = playableIds[nextIdx];
                action.actorId = string.Empty;
            }
            else
            {
                action.charId = 0;
                action.actorId = actorIds[nextIdx];
            }

            if (action.actionType == StoryActionType.CharShow && nextIdx > 0)
            {
                string defaultStand = _assets.GetDefaultStandPath(action.ResolveActorId());
                if (!string.IsNullOrEmpty(defaultStand))
                {
                    action.spritePath = defaultStand;
                }
            }
        }

        if (action.charId <= 0)
        {
            action.actorId = EditorGUILayout.TextField(allowZeroAll ? "대상 Actor ID (비우면 전체)" : "대상 Actor ID", action.actorId);
        }
    }

    private void DrawSpriteDropdown(string label, ref string currentPath, List<string> choices, bool isSquareThumb)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.BeginVertical();
        if (choices.Count > 0)
        {
            var labels = new string[choices.Count + 1];
            labels[0] = "(직접 입력 / 선택 안 함)";
            int selectedIdx = 0;
            for (int i = 0; i < choices.Count; i++)
            {
                labels[i + 1] = Path.GetFileName(choices[i]);
                if (string.Equals(choices[i], currentPath, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i + 1;
                }
            }
            int nextIdx = EditorGUILayout.Popup(label, selectedIdx, labels);
            if (nextIdx > 0 && nextIdx != selectedIdx)
            {
                currentPath = choices[nextIdx - 1];
            }
        }
        currentPath = EditorGUILayout.TextField("경로", currentPath);
        EditorGUILayout.EndVertical();

        Texture2D tex = _assets.GetPreviewTexture(currentPath);
        float w = isSquareThumb ? 48f : 80f;
        float h = isSquareThumb ? 48f : 45f;
        GUILayout.Box(tex != null ? new GUIContent(tex) : GUIContent.none, GUILayout.Width(w), GUILayout.Height(h));
        EditorGUILayout.EndHorizontal();
    }

    private static void DrawExpressionField(string actorId, ref string expression, bool allowKeepCurrent)
    {
        var db = CharacterExpressionDatabase.Instance;
        var ids = new List<string>();
        var labels = new List<string>();

        if (allowKeepCurrent)
        {
            ids.Add(string.Empty);
            labels.Add("(기존 표정 유지)");
        }

        for (int i = 0; i < CharacterExpressionIds.StandardIds.Length; i++)
        {
            string stdId = CharacterExpressionIds.StandardIds[i];
            ids.Add(stdId);
            string memoText = string.Empty;
            if (db != null && db.TryGetMemo(actorId, stdId, out string m) && !string.IsNullOrWhiteSpace(m))
            {
                memoText = $" - {m}";
            }
            labels.Add(stdId + memoText);
        }

        if (db != null)
        {
            var profile = db.GetProfile(actorId);
            if (profile != null && profile.expressions != null)
            {
                for (int i = 0; i < profile.expressions.Count; i++)
                {
                    var entry = profile.expressions[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.expressionId)) continue;
                    string customId = entry.expressionId.Trim();
                    bool exists = false;
                    for (int j = 0; j < ids.Count; j++)
                    {
                        if (string.Equals(ids[j], customId, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        ids.Add(customId);
                        string memoText = !string.IsNullOrWhiteSpace(entry.memo) ? $" - {entry.memo}" : string.Empty;
                        labels.Add($"[고유] {customId}{memoText}");
                    }
                }
            }
        }

        int selectedIdx = allowKeepCurrent ? 0 : -1;
        string trimmed = expression != null ? expression.Trim() : string.Empty;
        for (int i = 0; i < ids.Count; i++)
        {
            if (string.Equals(ids[i], trimmed, StringComparison.OrdinalIgnoreCase))
            {
                selectedIdx = i;
                break;
            }
        }

        EditorGUILayout.BeginHorizontal();
        expression = EditorGUILayout.TextField("표정 ID", expression);
        if (ids.Count > 0)
        {
            int nextIdx = EditorGUILayout.Popup(selectedIdx >= 0 ? selectedIdx : 0, labels.ToArray(), GUILayout.Width(170f));
            if (nextIdx >= 0 && nextIdx != selectedIdx && nextIdx < ids.Count)
            {
                expression = ids[nextIdx];
            }
        }
        if (db != null && GUILayout.Button("미리보기", GUILayout.Width(64f)))
        {
            CharacterExpressionPreviewWindow.Open(db, actorId, expression);
        }
        if (db != null && GUILayout.Button("표정 DB 열기", GUILayout.Width(86f)))
        {
            EditorGUIUtility.PingObject(db);
            Selection.activeObject = db;
        }
        EditorGUILayout.EndHorizontal();

        string effectiveId = allowKeepCurrent && string.IsNullOrWhiteSpace(expression)
            ? string.Empty
            : CharacterExpressionIds.Normalize(expression);

        if (!string.IsNullOrEmpty(effectiveId) && db != null && db.TryGetMemo(actorId, effectiveId, out string activeMemo) && !string.IsNullOrWhiteSpace(activeMemo))
        {
            EditorGUILayout.HelpBox($"[{effectiveId}] {activeMemo}", MessageType.None);
        }
    }

    private void ShowAddActionMenu(StoryStep step)
    {
        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("캐릭터/등장 (CharShow)"), false, () => AddAction(step, StoryActionType.CharShow));
        menu.AddItem(new GUIContent("캐릭터/이동 (CharMove)"), false, () => AddAction(step, StoryActionType.CharMove));
        menu.AddItem(new GUIContent("캐릭터/퇴장 (CharHide)"), false, () => AddAction(step, StoryActionType.CharHide));
        menu.AddItem(new GUIContent("캐릭터/감정·모션 (CharAnim)"), false, () => AddAction(step, StoryActionType.CharAnim));
        menu.AddItem(new GUIContent("캐릭터/표정 변경 (CharExpression)"), false, () => AddAction(step, StoryActionType.CharExpression));
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("배경/배경 변경 (BgChange)"), false, () => AddAction(step, StoryActionType.BgChange));
        menu.AddItem(new GUIContent("화면/암전·밝아짐 (ScreenFade)"), false, () => AddAction(step, StoryActionType.ScreenFade));
        menu.AddItem(new GUIContent("화면/흔들림·플래시 (ScreenEffect)"), false, () => AddAction(step, StoryActionType.ScreenEffect));
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("사운드/BGM 재생 (PlayBgm)"), false, () => AddAction(step, StoryActionType.PlayBgm));
        menu.AddItem(new GUIContent("사운드/BGM 정지 (StopBgm)"), false, () => AddAction(step, StoryActionType.StopBgm));
        menu.AddItem(new GUIContent("사운드/효과음 (PlaySfx)"), false, () => AddAction(step, StoryActionType.PlaySfx));
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("흐름/대기 (Wait)"), false, () => AddAction(step, StoryActionType.Wait));
        menu.ShowAsContext();
    }

    private void AddAction(StoryStep step, StoryActionType type)
    {
        var action = new StoryAction { actionType = type, duration = 0.35f, scale = 1f, intensity = 1f, fadeColor = Color.black };
        if (type == StoryActionType.CharShow && _assets.Characters.Count > 0)
        {
            action.charId = _assets.Characters[0].id;
            action.spritePath = _assets.Characters[0].defaultStandPath;
        }
        else if (type == StoryActionType.CharAnim)
        {
            AssignDefaultTargetActor(action, step);
            action.animPreset = StoryCharAnimPreset.Bounce;
        }
        else if (type == StoryActionType.CharExpression)
        {
            AssignDefaultTargetActor(action, step);
            action.expression = CharacterExpressionIds.Default;
        }
        else if (type == StoryActionType.BgChange && _assets.BackgroundPaths.Count > 0)
        {
            action.bgPath = _assets.BackgroundPaths[0];
        }
        else if (type == StoryActionType.Wait)
        {
            action.duration = 0.5f;
            action.waitForCompletion = true;
        }
        step.actions.Add(action);
        _isDirty = true;
        RefreshEditModePreview();
    }

    private void AssignDefaultTargetActor(StoryAction action, StoryStep step)
    {
        if (step.speakerCharId > 0)
        {
            action.charId = step.speakerCharId;
            action.actorId = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(step.speakerActorId))
        {
            action.charId = 0;
            action.actorId = step.speakerActorId.Trim();
        }
        else if (_assets.Characters.Count > 0)
        {
            action.charId = _assets.Characters[0].id;
            action.actorId = string.Empty;
        }
        else
        {
            action.charId = 1;
        }
    }

    private void RefreshScriptFileList()
    {
        _scriptFiles.Clear();
        string fullDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", StoriesDirRelative));
        if (!Directory.Exists(fullDir)) Directory.CreateDirectory(fullDir);

        string[] files = Directory.GetFiles(fullDir, "*.json");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        _scriptFiles.AddRange(files);
    }

    private void LoadScriptFromFile(string filePath)
    {
        if (!File.Exists(filePath)) return;
        string json = File.ReadAllText(filePath);
        _currentScript = JsonUtility.FromJson<StoryScriptData>(json) ?? new StoryScriptData();
        if (string.IsNullOrWhiteSpace(_currentScript.scriptId))
        {
            _currentScript.scriptId = Path.GetFileNameWithoutExtension(filePath);
        }
        _currentFilePath = filePath;
        _isDirty = false;
        _locBufferKey = string.Empty;
        SelectStep(_currentScript.steps.Count > 0 ? 0 : -1);
    }

    private void CreateNewScript(string rawName)
    {
        string cleanId = string.IsNullOrWhiteSpace(rawName) ? "story_new" : rawName.Trim();
        string fullDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", StoriesDirRelative));
        if (!Directory.Exists(fullDir)) Directory.CreateDirectory(fullDir);

        string targetPath = Path.Combine(fullDir, $"{cleanId}.json");
        if (File.Exists(targetPath))
        {
            EditorUtility.DisplayDialog("중복 파일", $"이미 존재하는 파일입니다: {cleanId}.json", "확인");
            return;
        }

        if (!ConfirmDiscardIfDirty()) return;

        _currentScript = new StoryScriptData { scriptId = cleanId, version = 1 };
        _currentScript.steps.Add(new StoryStep
        {
            stepId = "step_001",
            stepType = StoryStepType.Dialogue,
            speakerCharId = _assets.Characters.Count > 0 ? _assets.Characters[0].id : 1,
            locKey = $"{cleanId.ToUpperInvariant()}_001",
            fallbackText = "새 스토리 대사를 입력하세요."
        });
        _currentFilePath = targetPath;
        SaveCurrentScript();
        RefreshScriptFileList();
        SelectStep(0);
    }

    private void SaveCurrentScript()
    {
        if (_currentScript == null || string.IsNullOrEmpty(_currentFilePath)) return;
        string json = JsonUtility.ToJson(_currentScript, true);
        File.WriteAllText(_currentFilePath, json, new UTF8Encoding(false));
        _isDirty = false;
        AssetDatabase.Refresh();
        Debug.Log($"[StoryEditor] Saved '{_currentFilePath}'.");
    }

    private void SelectStep(int index)
    {
        _selectedStepIndex = index;
        _locBufferKey = string.Empty;
        if (_currentScript != null && index >= 0 && index < _currentScript.steps.Count)
        {
            LoadLocBufferForStep(_currentScript.steps[index], force: true);
        }
        RefreshEditModePreview();
    }

    private void AddStep(StoryStepType type)
    {
        if (_currentScript == null) return;
        int insertIndex = _selectedStepIndex >= 0 ? _selectedStepIndex + 1 : _currentScript.steps.Count;
        var step = new StoryStep
        {
            stepId = $"step_{_currentScript.steps.Count + 1:D3}",
            stepType = type,
            speakerCharId = type == StoryStepType.Dialogue && _assets.Characters.Count > 0 ? _assets.Characters[0].id : 0,
            locKey = type == StoryStepType.DirectorCut ? string.Empty : $"{_currentScript.scriptId.ToUpperInvariant()}_{_currentScript.steps.Count + 1:D3}",
            fallbackText = type == StoryStepType.DirectorCut ? string.Empty : "새 대사"
        };
        _currentScript.steps.Insert(insertIndex, step);
        _isDirty = true;
        SelectStep(insertIndex);
    }

    private void AddSilentReactionStep()
    {
        if (_currentScript == null) return;
        int insertIndex = _selectedStepIndex >= 0 ? _selectedStepIndex + 1 : _currentScript.steps.Count;

        int charId = 0;
        string actorId = string.Empty;
        if (_selectedStepIndex >= 0 && _selectedStepIndex < _currentScript.steps.Count)
        {
            var prevStep = _currentScript.steps[_selectedStepIndex];
            if (prevStep != null)
            {
                charId = prevStep.speakerCharId;
                actorId = prevStep.speakerActorId ?? string.Empty;
            }
            if (charId <= 0 && string.IsNullOrWhiteSpace(actorId))
            {
                var snap = StoryStateSimulator.BuildSnapshot(_currentScript, _selectedStepIndex);
                foreach (var kvp in snap.characters)
                {
                    actorId = kvp.Key;
                }
            }
        }
        if (charId <= 0 && string.IsNullOrWhiteSpace(actorId))
        {
            if (_assets.Characters.Count > 0)
            {
                charId = _assets.Characters[0].id;
            }
            else if (_assets.Actors.Count > 0)
            {
                actorId = _assets.Actors[0].actorId;
            }
        }

        var step = new StoryStep
        {
            stepId = $"step_{_currentScript.steps.Count + 1:D3}",
            stepType = StoryStepType.DirectorCut,
            speakerCharId = charId,
            speakerActorId = charId > 0 ? string.Empty : actorId,
            autoFocusSpeaker = true,
            waitForAdvance = true
        };
        step.actions.Add(new StoryAction
        {
            actionType = StoryActionType.CharExpression,
            charId = charId,
            actorId = charId > 0 ? string.Empty : actorId,
            expression = CharacterExpressionIds.Smile,
            emoteType = StoryEmoteType.Exclamation
        });

        _currentScript.steps.Insert(insertIndex, step);
        _isDirty = true;
        SelectStep(insertIndex);
    }

    private void MoveStep(int index, int delta)
    {
        int target = index + delta;
        if (_currentScript == null || target < 0 || target >= _currentScript.steps.Count) return;
        (_currentScript.steps[index], _currentScript.steps[target]) = (_currentScript.steps[target], _currentScript.steps[index]);
        _isDirty = true;
        SelectStep(target);
    }

    private void DuplicateStep(int index)
    {
        if (_currentScript == null || index < 0 || index >= _currentScript.steps.Count) return;
        string json = JsonUtility.ToJson(_currentScript.steps[index]);
        var copy = JsonUtility.FromJson<StoryStep>(json);
        copy.stepId = $"step_{_currentScript.steps.Count + 1:D3}";
        _currentScript.steps.Insert(index + 1, copy);
        _isDirty = true;
        SelectStep(index + 1);
    }

    private void DeleteStep(int index)
    {
        if (_currentScript == null || index < 0 || index >= _currentScript.steps.Count) return;
        _currentScript.steps.RemoveAt(index);
        _isDirty = true;
        SelectStep(Mathf.Min(index, _currentScript.steps.Count - 1));
    }

    private void LoadLocBufferForStep(StoryStep step, bool force = false)
    {
        if (step == null) return;
        if (!force && string.Equals(_locBufferKey, step.locKey, StringComparison.Ordinal)) return;

        _locBufferKey = step.locKey ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(_locBufferKey) && LocalizationEditorUtility.TryGetRow(_locBufferKey, out var row))
        {
            _locKo = LocalizationManager.UnescapeText(row.ko);
            _locEn = LocalizationManager.UnescapeText(row.en);
            _locJa = LocalizationManager.UnescapeText(row.ja);
        }
        else
        {
            _locKo = step.fallbackText ?? string.Empty;
            _locEn = string.Empty;
            _locJa = string.Empty;
        }
    }

    private void UpsertStepLocalization(StoryStep step, int index, string ko, string en, string ja)
    {
        if (step == null || string.IsNullOrWhiteSpace(step.locKey)) return;
        string speaker = step.stepType == StoryStepType.Narration
            ? "나레이션"
            : _assets.GetActorLabel(step.ResolveSpeakerActorId());
        LocalizationEditorUtility.UpsertEntry(
            step.locKey,
            "Story",
            _currentScript.scriptId,
            $"Step {index + 1} {speaker}",
            ko,
            string.IsNullOrEmpty(en) ? null : en,
            string.IsNullOrEmpty(ja) ? null : ja);
    }

    private void SyncCurrentScriptLocalizationToTsv()
    {
        if (_currentScript == null) return;
        int synced = 0;
        for (int i = 0; i < _currentScript.steps.Count; i++)
        {
            StoryStep step = _currentScript.steps[i];
            if (step == null || step.stepType == StoryStepType.DirectorCut || string.IsNullOrWhiteSpace(step.locKey)) continue;

            if (i == _selectedStepIndex)
            {
                UpsertStepLocalization(step, i, _locKo, _locEn, _locJa);
            }
            else
            {
                string koText = !string.IsNullOrEmpty(step.fallbackText) ? step.fallbackText : null;
                if (koText != null || !LocalizationEditorUtility.TryGetRow(step.locKey, out _))
                {
                    UpsertStepLocalization(step, i, koText ?? string.Empty, null, null);
                }
            }
            synced++;
        }
        Debug.Log($"[StoryEditor] Synced {synced} localization keys for '{_currentScript.scriptId}'.");
    }

    private void ValidateCurrentScript()
    {
        if (_currentScript == null) return;
        var issues = new List<string>();
        var seenStepIds = new HashSet<string>();

        for (int i = 0; i < _currentScript.steps.Count; i++)
        {
            StoryStep step = _currentScript.steps[i];
            string prefix = $"Step #{i + 1}";
            if (string.IsNullOrWhiteSpace(step.stepId) || !seenStepIds.Add(step.stepId))
                issues.Add($"{prefix}: Step ID '{step.stepId}'가 비어 있거나 중복되었습니다.");

            if (step.stepType != StoryStepType.DirectorCut)
            {
                if (string.IsNullOrWhiteSpace(step.locKey))
                    issues.Add($"{prefix}: locKey가 비어 있습니다.");
                else if (!LocalizationManager.HasKey(step.locKey))
                    issues.Add($"{prefix}: locKey '{step.locKey}'가 Localization.tsv에 없습니다.");
            }

            foreach (var action in step.actions)
            {
                if (action.actionType == StoryActionType.CharShow)
                {
                    bool hasPathSprite = !string.IsNullOrWhiteSpace(action.spritePath) && Resources.Load<Sprite>(action.spritePath) != null;
                    bool hasDbSprite = CharacterExpressionDatabase.Instance != null
                        && CharacterExpressionDatabase.Instance.ResolveDefaultStandSprite(action.ResolveActorId()) != null;
                    if (!hasPathSprite && !hasDbSprite)
                    {
                        issues.Add($"{prefix}: 스탠딩 스프라이트 없음 (actor='{action.ResolveActorId()}', path='{action.spritePath}')");
                    }
                }
                if (action.actionType == StoryActionType.BgChange && !string.IsNullOrEmpty(action.bgPath) && Resources.Load<Sprite>(action.bgPath) == null)
                    issues.Add($"{prefix}: 배경 스프라이트 없음 '{action.bgPath}'");
            }
        }

        if (issues.Count == 0)
            EditorUtility.DisplayDialog("유효성 검사 통과", $"'{_currentScript.scriptId}' 스크립트에 문제가 없습니다 ({_currentScript.steps.Count} 스텝).", "확인");
        else
            EditorUtility.DisplayDialog("유효성 검사 경고", string.Join("\n", issues), "확인");
    }

    private void RefreshEditModePreview()
    {
        if (!_editPreviewEnabled || Application.isPlaying || _currentScript == null) return;

        StoryPlayerView view = FindFirstObjectByType<StoryPlayerView>();
        if (view == null) return;

        int idx = Mathf.Clamp(_selectedStepIndex, 0, _currentScript.steps.Count - 1);
        StoryStageSnapshot snapshot = StoryStateSimulator.BuildSnapshot(_currentScript, idx);
        StoryStep activeStep = idx >= 0 && idx < _currentScript.steps.Count ? _currentScript.steps[idx] : null;
        view.ApplySnapshotImmediate(snapshot, activeStep);
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    private void OpenAuthoringScene()
    {
        if (!File.Exists(StoryPrefabBuilder.AuthoringScenePath))
        {
            StoryPrefabBuilder.RebuildAll();
            return;
        }
        if (SceneManager.GetActiveScene().path != StoryPrefabBuilder.AuthoringScenePath && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(StoryPrefabBuilder.AuthoringScenePath);
        }
    }

    private void PlayInAuthoringScene(int startStep)
    {
        SaveCurrentScript();
        OpenAuthoringScene();

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..")) + Path.DirectorySeparatorChar;
        string relPath = _currentFilePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase)
            ? _currentFilePath.Substring(projectRoot.Length).Replace('\\', '/')
            : _currentFilePath;

        EditorPrefs.SetBool(StoryAuthoringRunner.PrefHasPendingPlay, true);
        EditorPrefs.SetString(StoryAuthoringRunner.PrefPendingScriptPath, relPath);
        EditorPrefs.SetInt(StoryAuthoringRunner.PrefPendingStartStep, startStep);
        EditorApplication.isPlaying = true;
    }

    private bool ConfirmDiscardIfDirty()
    {
        if (!_isDirty) return true;
        int choice = EditorUtility.DisplayDialogComplex("저장되지 않은 변경", "현재 스토리 변경사항을 저장할까요?", "저장", "취소", "저장 안 함");
        if (choice == 0) { SaveCurrentScript(); return true; }
        return choice == 2;
    }

    private static string BuildActionBadges(StoryStep step)
    {
        if (step.actions == null || step.actions.Count == 0) return string.Empty;
        var tags = new HashSet<string>();
        foreach (var a in step.actions)
        {
            switch (a.actionType)
            {
                case StoryActionType.BgChange: tags.Add("[BG]"); break;
                case StoryActionType.CharShow:
                case StoryActionType.CharMove:
                case StoryActionType.CharHide:
                case StoryActionType.CharAnim:
                case StoryActionType.CharExpression: tags.Add("[인물]"); break;
                case StoryActionType.ScreenFade: tags.Add("[암전]"); break;
                case StoryActionType.ScreenEffect: tags.Add("[효과]"); break;
                case StoryActionType.PlayBgm:
                case StoryActionType.StopBgm: tags.Add("[BGM]"); break;
                case StoryActionType.PlaySfx: tags.Add("[SFX]"); break;
                case StoryActionType.Wait: tags.Add("[대기]"); break;
            }
        }
        return string.Join(" ", tags);
    }

    private static string GetActionTitle(StoryActionType type) => type switch
    {
        StoryActionType.CharShow => "캐릭터 등장 (CharShow)",
        StoryActionType.CharMove => "캐릭터 이동 (CharMove)",
        StoryActionType.CharHide => "캐릭터 퇴장 (CharHide)",
        StoryActionType.CharAnim => "캐릭터 모션/감정 (CharAnim)",
        StoryActionType.CharExpression => "캐릭터 표정 변경 (CharExpression)",
        StoryActionType.BgChange => "배경 변경 (BgChange)",
        StoryActionType.ScreenFade => "화면 암전/밝아짐 (ScreenFade)",
        StoryActionType.ScreenEffect => "화면 효과 (ScreenEffect)",
        StoryActionType.PlayBgm => "BGM 재생 (PlayBgm)",
        StoryActionType.StopBgm => "BGM 정지 (StopBgm)",
        StoryActionType.PlaySfx => "효과음 재생 (PlaySfx)",
        StoryActionType.Wait => "대기 (Wait)",
        _ => type.ToString()
    };

    private static void SwapActions(List<StoryAction> list, int a, int b)
    {
        (list[a], list[b]) = (list[b], list[a]);
    }

    private static string TrimPreview(string text, int maxLen)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string single = text.Replace("\n", " ");
        return single.Length <= maxLen ? single : single.Substring(0, maxLen) + "…";
    }
}
