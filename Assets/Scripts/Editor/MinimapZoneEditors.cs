using System.Collections.Generic;
using System.IO;
using Scavenger.Environment;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// SceneView resize handles and Inspector utilities for MapZoneVolume.
/// </summary>
[CustomEditor(typeof(MapZoneVolume))]
[CanEditMultipleObjects]
public class MapZoneVolumeEditor : Editor
{
    private readonly BoxBoundsHandle _boundsHandle = new BoxBoundsHandle();
    private GUIStyle _labelStyle;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var volume = (MapZoneVolume)target;
        EditorGUILayout.Space(6f);

        string rawKey = volume.ZoneNameKey != null ? volume.ZoneNameKey.Trim() : string.Empty;
        bool hasLocKey = !string.IsNullOrEmpty(rawKey) && LocalizationManager.HasKey(rawKey);
        string resolvedName = volume.GetDisplayName();
        string sourceLabel = hasLocKey
            ? "로컬라이제이션 키 매칭됨"
            : (string.IsNullOrEmpty(rawKey) ? "Fallback / 오브젝트명 사용" : "직접 텍스트 사용 (키 미등록)");

        EditorGUILayout.HelpBox(
            $"표시 이름 미리보기: {resolvedName}\n" +
            $"논리 구역 ID: {volume.GetZoneId()}\n" +
            $"상태: {sourceLabel}",
            MessageType.Info);

        if (targets.Length == 1)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("옆에 구역 복제 생성", GUILayout.Height(24f)))
            {
                DuplicateZoneAdjacent(volume);
            }

            if (GUILayout.Button("로컬 Center 초기화", GUILayout.Height(24f)))
            {
                BakeCenterIntoTransform(volume);
            }
            EditorGUILayout.EndHorizontal();
        }
    }

    private void OnSceneGUI()
    {
        var volume = (MapZoneVolume)target;
        if (volume == null) return;

        DrawSiblingOutlines(volume);

        Color handleColor = new Color(
            Mathf.Max(0.25f, volume.GizmoColor.r),
            Mathf.Max(0.25f, volume.GizmoColor.g),
            Mathf.Max(0.25f, volume.GizmoColor.b),
            1f);

        using (new Handles.DrawingScope(handleColor, volume.transform.localToWorldMatrix))
        {
            _boundsHandle.center = volume.Center;
            _boundsHandle.size = volume.Size;
            _boundsHandle.handleColor = new Color(1f, 0.95f, 0.35f, 1f);
            _boundsHandle.wireframeColor = handleColor;

            EditorGUI.BeginChangeCheck();
            _boundsHandle.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(volume, "Resize Map Zone Volume");
                volume.Center = _boundsHandle.center;
                volume.Size = _boundsHandle.size;
                EditorUtility.SetDirty(volume);
            }

            Vector3 labelLocalPos = volume.Center + Vector3.up * (volume.Size.y * 0.5f + 0.6f);
            string labelText = $"[P:{volume.Priority}] {volume.GetDisplayName()}\n({volume.Size.x:F1}m × {volume.Size.z:F1}m)";
            Handles.Label(labelLocalPos, labelText, GetLabelStyle());
        }
    }

    private void DrawSiblingOutlines(MapZoneVolume activeVolume)
    {
        var allVolumes = MapZoneVolume.Volumes;
        for (int i = 0; i < allVolumes.Count; i++)
        {
            var other = allVolumes[i];
            if (other == null || other == activeVolume || !other.isActiveAndEnabled) continue;
            if (other.gameObject.scene != activeVolume.gameObject.scene) continue;

            Color c = new Color(other.GizmoColor.r, other.GizmoColor.g, other.GizmoColor.b, 0.45f);
            using (new Handles.DrawingScope(c, other.transform.localToWorldMatrix))
            {
                Handles.DrawWireCube(other.Center, other.Size);
                Vector3 pos = other.Center + Vector3.up * (other.Size.y * 0.5f + 0.3f);
                Handles.Label(pos, $"[{other.Priority}] {other.GetDisplayName()}");
            }
        }
    }

    private GUIStyle GetLabelStyle()
    {
        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
        }
        return _labelStyle;
    }

    private static void DuplicateZoneAdjacent(MapZoneVolume source)
    {
        var copy = Instantiate(source.gameObject, source.transform.parent);
        copy.name = GameObjectUtility.GetUniqueNameForSibling(source.transform.parent, source.gameObject.name);
        Undo.RegisterCreatedObjectUndo(copy, "Duplicate Map Zone Volume");

        Vector3 offset = source.transform.right * Mathf.Max(2f, source.Size.x * 0.8f);
        copy.transform.position = source.transform.position + offset;
        Selection.activeGameObject = copy;
    }

    private static void BakeCenterIntoTransform(MapZoneVolume volume)
    {
        if (volume.Center.sqrMagnitude < 1e-6f) return;

        Undo.RecordObjects(new Object[] { volume.transform, volume }, "Reset Map Zone Local Center");
        volume.transform.position += volume.transform.TransformVector(volume.Center);
        volume.Center = Vector3.zero;
        EditorUtility.SetDirty(volume);
    }
}

/// <summary>
/// SceneView resize handles, minimap overlay preview, and setup helpers for StageMinimapBounds.
/// </summary>
[CustomEditor(typeof(StageMinimapBounds))]
public class StageMinimapBoundsEditor : Editor
{
    private const string OverlayEnabledPrefKey = "Scavenger.Minimap.SceneOverlayEnabled";
    private const string OverlayAlphaPrefKey = "Scavenger.Minimap.SceneOverlayAlpha";
    private const string OverlayYOffsetPrefKey = "Scavenger.Minimap.SceneOverlayYOffset";

    private const string BakeResolutionPrefKey = "Scavenger.Minimap.BakeResolution";
    private const string BakeTransparentPrefKey = "Scavenger.Minimap.BakeTransparentBg";
    private const string BakeBgColorPrefKey = "Scavenger.Minimap.BakeBgColor";
    private const string BakeHideCeilingsPrefKey = "Scavenger.Minimap.BakeHideCeilings";
    private const string BakeShadowsPrefKey = "Scavenger.Minimap.BakeShadows";

    private static readonly int[] BakeResolutionValues = { 512, 1024, 2048, 4096 };
    private static readonly string[] BakeResolutionLabels = { "512 px", "1024 px (권장)", "2048 px", "4096 px" };

    private readonly BoxBoundsHandle _boundsHandle = new BoxBoundsHandle();
    private Material _overlayMaterial;
    private Mesh _overlayQuadMesh;
    private GUIStyle _zoneLabelStyle;

    private void OnDisable()
    {
        if (_overlayMaterial != null)
        {
            DestroyImmediate(_overlayMaterial);
            _overlayMaterial = null;
        }

        if (_overlayQuadMesh != null)
        {
            DestroyImmediate(_overlayQuadMesh);
            _overlayQuadMesh = null;
        }
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var bounds = (StageMinimapBounds)target;
        EditorGUILayout.Space(8f);

        StageData stageData = bounds.ResolveStageData();
        string resolvedPath = bounds.ResolveMinimapResourcePath();
        Sprite minimapSprite = bounds.LoadMinimapSprite();
        string defaultName = bounds.ResolveDefaultLocationName();

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("미니맵 설정 상태", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Stage ID", bounds.ResolveStageId().ToString());
        EditorGUILayout.LabelField("StageData", stageData != null ? $"{stageData.name} ({stageData.sceneName})" : "에디터 단독 모드 / 미로드");
        EditorGUILayout.LabelField("리소스 경로", string.IsNullOrEmpty(resolvedPath) ? "(없음)" : resolvedPath);
        EditorGUILayout.LabelField("스프라이트", minimapSprite != null ? $"{minimapSprite.name} ({minimapSprite.rect.width:F0}×{minimapSprite.rect.height:F0})" : "로드 실패");
        EditorGUILayout.LabelField("구역 밖 기본 이름", string.IsNullOrEmpty(defaultName) ? "(빈 문자열)" : defaultName);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("씬 뷰 미니맵 오버레이 (정렬 확인용)", EditorStyles.boldLabel);

        bool overlayEnabled = SessionState.GetBool(OverlayEnabledPrefKey, false);
        float overlayAlpha = SessionState.GetFloat(OverlayAlphaPrefKey, 0.45f);
        float overlayYOffset = SessionState.GetFloat(OverlayYOffsetPrefKey, 0.25f);

        EditorGUI.BeginChangeCheck();
        bool nextOverlayEnabled = EditorGUILayout.Toggle("미니맵 이미지 오버레이 표시", overlayEnabled);
        float nextAlpha = EditorGUILayout.Slider("투명도 (Alpha)", overlayAlpha, 0.1f, 0.95f);
        float nextYOffset = EditorGUILayout.Slider("오버레이 높이 (Y Offset)", overlayYOffset, -5f, 30f);
        if (EditorGUI.EndChangeCheck())
        {
            SessionState.SetBool(OverlayEnabledPrefKey, nextOverlayEnabled);
            SessionState.SetFloat(OverlayAlphaPrefKey, nextAlpha);
            SessionState.SetFloat(OverlayYOffsetPrefKey, nextYOffset);
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);

        EditorGUILayout.BeginHorizontal();
        var worldNorthContent = new GUIContent(
            "인게임 북쪽(Y=0°) 경계 맞춤",
            "인게임 카메라 방향(W = 월드 +Z)에 맞춰 Y=0° 축 정렬 경계를 계산합니다.");
        if (GUILayout.Button(worldNorthContent, GUILayout.Height(26f)))
        {
            if (!AutoFitToStageMeshes(bounds, alignToStageRotation: false))
            {
                EditorUtility.DisplayDialog("자동 맞춤 실패", "현재 씬에서 활성 MeshRenderer를 찾지 못했습니다.", "확인");
            }
        }

        var stageAngleContent = new GUIContent(
            "스테이지 모델 각도 맞춤 (여백 최소화)",
            "주 스테이지 루트 회전(±45° 내 북쪽 유지)에 맞춰 빈 여백이 최소화된 경계를 계산합니다.");
        if (GUILayout.Button(stageAngleContent, GUILayout.Height(26f)))
        {
            if (!AutoFitToStageMeshes(bounds, alignToStageRotation: true))
            {
                EditorUtility.DisplayDialog("자동 맞춤 실패", "현재 씬에서 활성 MeshRenderer를 찾지 못했습니다.", "확인");
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6f);
        DrawMinimapBakePanel(bounds);
        EditorGUILayout.Space(6f);

        if (GUILayout.Button("+ 새 구역(MapZoneVolume) 추가", GUILayout.Height(28f)))
        {
            MapZoneVolume created = CreateZoneUnderBounds(bounds);
            Selection.activeGameObject = created.gameObject;
        }
    }

    private static void DrawMinimapBakePanel(StageMinimapBounds bounds)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("미니맵 PNG 자동 촬영 (Orthographic Bake)", EditorStyles.boldLabel);

        int resolution = EditorPrefs.GetInt(BakeResolutionPrefKey, 1024);
        int nextResolution = EditorGUILayout.IntPopup("최대 해상도", resolution, BakeResolutionLabels, BakeResolutionValues);
        if (nextResolution != resolution)
        {
            EditorPrefs.SetInt(BakeResolutionPrefKey, nextResolution);
        }

        bool transparentBg = EditorPrefs.GetBool(BakeTransparentPrefKey, false);
        bool nextTransparentBg = EditorGUILayout.Toggle("투명 배경 (Transparent)", transparentBg);
        if (nextTransparentBg != transparentBg)
        {
            EditorPrefs.SetBool(BakeTransparentPrefKey, nextTransparentBg);
        }

        Color bgColor = GetBakedBgColor();
        if (!nextTransparentBg)
        {
            Color nextBgColor = EditorGUILayout.ColorField("배경 색상", bgColor);
            if (nextBgColor != bgColor)
            {
                bgColor = nextBgColor;
                EditorPrefs.SetString(BakeBgColorPrefKey, ColorUtility.ToHtmlStringRGBA(nextBgColor));
            }
        }

        bool hideCeilings = EditorPrefs.GetBool(BakeHideCeilingsPrefKey, false);
        bool nextHideCeilings = EditorGUILayout.Toggle("천장 숨김 (ObscurableCeiling)", hideCeilings);
        if (nextHideCeilings != hideCeilings)
        {
            EditorPrefs.SetBool(BakeHideCeilingsPrefKey, nextHideCeilings);
        }

        bool renderShadows = EditorPrefs.GetBool(BakeShadowsPrefKey, true);
        bool nextRenderShadows = EditorGUILayout.Toggle("그림자 포함 (Shadows)", renderShadows);
        if (nextRenderShadows != renderShadows)
        {
            EditorPrefs.SetBool(BakeShadowsPrefKey, nextRenderShadows);
        }

        string targetAssetPath = ResolveBakeAssetPath(bounds);
        EditorGUILayout.LabelField("저장 경로", targetAssetPath, EditorStyles.miniLabel);

        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.45f, 0.85f, 0.55f, 1f);
        if (GUILayout.Button("미니맵 PNG 자동 촬영 & 저장 (Bake Minimap)", GUILayout.Height(30f)))
        {
            string fullPath = Path.GetFullPath(targetAssetPath);
            bool confirmed = !File.Exists(fullPath) || EditorUtility.DisplayDialog(
                "미니맵 덮어쓰기 확인",
                $"기존 미니맵 이미지를 새 정사영 캡처로 덮어쓰시겠습니까?\n\n{targetAssetPath}",
                "촬영 및 덮어쓰기",
                "취소");

            if (confirmed)
            {
                string bakedPath = BakeMinimapToPng(
                    bounds,
                    nextResolution,
                    bgColor,
                    nextTransparentBg,
                    nextHideCeilings,
                    nextRenderShadows,
                    targetAssetPath);

                if (!string.IsNullOrEmpty(bakedPath))
                {
                    SessionState.SetBool(OverlayEnabledPrefKey, true);
                    Sprite bakedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(bakedPath);
                    if (bakedSprite != null)
                    {
                        EditorGUIUtility.PingObject(bakedSprite);
                    }
                    Debug.Log($"[MinimapBake] 정사영 미니맵 캡처 완료: {bakedPath} ({nextResolution}px)");
                }
            }
        }
        GUI.backgroundColor = prevBg;
        EditorGUILayout.EndVertical();
    }

    private static Color GetBakedBgColor()
    {
        string hex = EditorPrefs.GetString(BakeBgColorPrefKey, "14171CFF");
        return ColorUtility.TryParseHtmlString("#" + hex, out Color color)
            ? color
            : new Color(0.08f, 0.09f, 0.11f, 1f);
    }

    private void OnSceneGUI()
    {
        var bounds = (StageMinimapBounds)target;
        if (bounds == null) return;

        DrawOverlayIfEnabled(bounds);

        using (new Handles.DrawingScope(bounds.BoundsColor, bounds.transform.localToWorldMatrix))
        {
            _boundsHandle.center = bounds.Center;
            _boundsHandle.size = bounds.Size;
            _boundsHandle.handleColor = new Color(1f, 0.88f, 0.2f, 1f);
            _boundsHandle.wireframeColor = bounds.BoundsColor;

            EditorGUI.BeginChangeCheck();
            _boundsHandle.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(bounds, "Resize Stage Minimap Bounds");
                bounds.Center = _boundsHandle.center;
                bounds.Size = _boundsHandle.size;
                EditorUtility.SetDirty(bounds);
            }

            DrawFootprintGuides(bounds);
        }

        DrawZoneLabels(bounds);
    }

    private void DrawZoneLabels(StageMinimapBounds bounds)
    {
        if (Event.current.type != EventType.Repaint) return;

        GUIStyle style = GetZoneLabelStyle();
        Scene targetScene = bounds.gameObject.scene;
        IReadOnlyList<MapZoneVolume> volumes = MapZoneVolume.Volumes;

        for (int i = 0; i < volumes.Count; i++)
        {
            MapZoneVolume volume = volumes[i];
            if (volume == null || !volume.isActiveAndEnabled) continue;
            if (volume.gameObject.scene != targetScene) continue;

            string displayName = volume.GetDisplayName();
            if (string.IsNullOrEmpty(displayName)) continue;

            Vector3 labelPos = volume.transform.TransformPoint(volume.Center) + Vector3.up * 2.5f;
            Handles.Label(labelPos, displayName, style);
        }
    }

    private GUIStyle GetZoneLabelStyle()
    {
        if (_zoneLabelStyle == null)
        {
            _zoneLabelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11
            };
            _zoneLabelStyle.normal.textColor = Color.white;
        }
        return _zoneLabelStyle;
    }

    private void DrawFootprintGuides(StageMinimapBounds bounds)
    {
        Vector3 half = bounds.Size * 0.5f;
        float groundY = bounds.Center.y - half.y;

        Vector3 minCorner = new Vector3(
            bounds.Center.x + (bounds.FlipU ? half.x : -half.x),
            groundY,
            bounds.Center.z + (bounds.FlipV ? half.z : -half.z));
        Vector3 maxCorner = new Vector3(
            bounds.Center.x + (bounds.FlipU ? -half.x : half.x),
            groundY,
            bounds.Center.z + (bounds.FlipV ? -half.z : half.z));
        Vector3 topCenter = new Vector3(
            bounds.Center.x,
            groundY,
            bounds.Center.z + (bounds.FlipV ? -half.z : half.z));

        Handles.Label(minCorner, "UV (0, 0)");
        Handles.Label(maxCorner, "UV (1, 1)");
        Handles.Label(topCenter, "Map Top (V = 1)");

        Vector3 arrowDir = bounds.FlipV ? Vector3.back : Vector3.forward;
        float arrowSize = Mathf.Clamp(Mathf.Min(bounds.Size.x, bounds.Size.z) * 0.08f, 2f, 8f);
        Vector3 arrowStart = new Vector3(bounds.Center.x, groundY + 0.1f, bounds.Center.z);
        Handles.ArrowHandleCap(0, arrowStart, Quaternion.LookRotation(arrowDir, Vector3.up), arrowSize, EventType.Repaint);
    }

    private void DrawOverlayIfEnabled(StageMinimapBounds bounds)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (!SessionState.GetBool(OverlayEnabledPrefKey, false)) return;

        Sprite sprite = bounds.LoadMinimapSprite();
        if (sprite == null || sprite.texture == null) return;

        Material mat = GetOrCreateOverlayMaterial();
        Mesh quad = GetOrCreateOverlayMesh();
        if (mat == null || quad == null) return;

        float alpha = SessionState.GetFloat(OverlayAlphaPrefKey, 0.45f);
        float yOffset = SessionState.GetFloat(OverlayYOffsetPrefKey, 0.25f);

        UpdateOverlayMesh(quad, bounds, sprite, yOffset, alpha);
        mat.mainTexture = sprite.texture;
        mat.color = Color.white;
        if (mat.HasProperty("_RendererColor")) mat.SetColor("_RendererColor", Color.white);
        if (mat.HasProperty("_Flip")) mat.SetVector("_Flip", Vector4.one);
        if (mat.SetPass(0))
        {
            Graphics.DrawMeshNow(quad, bounds.transform.localToWorldMatrix);
        }
    }

    private Material GetOrCreateOverlayMaterial()
    {
        if (_overlayMaterial != null) return _overlayMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        }
        if (shader == null) return null;

        _overlayMaterial = new Material(shader)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        return _overlayMaterial;
    }

    private Mesh GetOrCreateOverlayMesh()
    {
        if (_overlayQuadMesh != null) return _overlayQuadMesh;

        _overlayQuadMesh = new Mesh
        {
            name = "StageMinimapOverlayPreview",
            hideFlags = HideFlags.HideAndDontSave
        };
        return _overlayQuadMesh;
    }

    private static void UpdateOverlayMesh(Mesh mesh, StageMinimapBounds bounds, Sprite sprite, float yOffset, float alpha)
    {
        Vector3 half = bounds.Size * 0.5f;
        float y = bounds.Center.y + half.y + yOffset;

        float x0 = bounds.Center.x - half.x;
        float x1 = bounds.Center.x + half.x;
        float z0 = bounds.Center.z - half.z;
        float z1 = bounds.Center.z + half.z;

        Texture tex = sprite.texture;
        Rect texRect = sprite.textureRect;
        float uMin = texRect.xMin / tex.width;
        float uMax = texRect.xMax / tex.width;
        float vMin = texRect.yMin / tex.height;
        float vMax = texRect.yMax / tex.height;

        float uLeft = bounds.FlipU ? uMax : uMin;
        float uRight = bounds.FlipU ? uMin : uMax;
        float vBottom = bounds.FlipV ? vMax : vMin;
        float vTop = bounds.FlipV ? vMin : vMax;

        mesh.vertices = new[]
        {
            new Vector3(x0, y, z0),
            new Vector3(x0, y, z1),
            new Vector3(x1, y, z1),
            new Vector3(x1, y, z0)
        };
        if (mesh.subMeshCount == 0 || mesh.GetIndexCount(0) == 0)
        {
            mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3 }, MeshTopology.Triangles, 0);
        }
        mesh.uv = new[]
        {
            new Vector2(uLeft, vBottom),
            new Vector2(uLeft, vTop),
            new Vector2(uRight, vTop),
            new Vector2(uRight, vBottom)
        };
        Color tint = new Color(1f, 1f, 1f, alpha);
        mesh.colors = new[]
        {
            tint,
            tint,
            tint,
            tint
        };
        mesh.RecalculateBounds();
    }

    /// <summary>
    /// Computes combined MeshRenderer bounds in the same scene and fits StageMinimapBounds around them.
    /// Set alignToStageRotation to true to rotate bounds to match the stage model grid (within +-45 deg of +Z).
    /// </summary>
    public static bool AutoFitToStageMeshes(
        StageMinimapBounds bounds,
        bool alignToStageRotation = false,
        float xzPadding = 2f,
        float yPadding = 4f)
    {
        if (bounds == null) return false;

        Scene targetScene = bounds.gameObject.scene;
        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);

        float yaw = alignToStageRotation
            ? FindDominantStageYaw(renderers, bounds.transform, targetScene)
            : 0f;
        Quaternion targetRot = Quaternion.Euler(0f, yaw, 0f);

        if (!ComputeRotatedStageBounds(renderers, bounds.transform, targetScene, targetRot, out Bounds localCombined))
            return false;

        int childCount = bounds.transform.childCount;
        var childWorldPos = new Vector3[childCount];
        var childWorldRot = new Quaternion[childCount];
        var undoTargets = new List<Object>(2 + childCount) { bounds.transform, bounds };
        for (int i = 0; i < childCount; i++)
        {
            Transform child = bounds.transform.GetChild(i);
            childWorldPos[i] = child.position;
            childWorldRot[i] = child.rotation;
            undoTargets.Add(child);
        }

        Undo.RecordObjects(undoTargets.ToArray(), "Auto-Fit Stage Minimap Bounds");
        bounds.transform.position = targetRot * localCombined.center;
        bounds.transform.rotation = targetRot;
        bounds.transform.localScale = Vector3.one;
        bounds.Center = Vector3.zero;
        bounds.Size = new Vector3(
            localCombined.size.x + xzPadding * 2f,
            Mathf.Max(10f, localCombined.size.y + yPadding * 2f),
            localCombined.size.z + xzPadding * 2f);

        for (int i = 0; i < childCount; i++)
        {
            bounds.transform.GetChild(i).SetPositionAndRotation(childWorldPos[i], childWorldRot[i]);
        }

        EditorUtility.SetDirty(bounds);
        SceneView.RepaintAll();
        return true;
    }

    /// <summary>
    /// Resolves the Assets/Resources/...png path targeted by BakeMinimapToPng for this StageMinimapBounds.
    /// </summary>
    public static string ResolveBakeAssetPath(StageMinimapBounds bounds)
    {
        string resourcePath = bounds != null ? bounds.ResolveMinimapResourcePath() : null;
        if (string.IsNullOrWhiteSpace(resourcePath))
        {
            int stageId = bounds != null && bounds.DefaultStageId > 0 ? bounds.DefaultStageId : 2;
            resourcePath = $"Minimap/stage{stageId:D3}_minimap";
        }

        string trimmed = resourcePath.Trim().TrimStart('/');
        if (trimmed.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed.Substring(0, trimmed.Length - 4);
        }

        return $"Assets/Resources/{trimmed}.png";
    }

    /// <summary>
    /// Captures a top-down orthographic minimap matching StageMinimapBounds orientation and saves it as a Sprite PNG.
    /// </summary>
    public static string BakeMinimapToPng(
        StageMinimapBounds bounds,
        int maxResolution = 1024,
        Color? backgroundColor = null,
        bool transparentBackground = false,
        bool hideCeilings = false,
        bool renderShadows = true,
        string customAssetPath = null)
    {
        if (bounds == null) return null;

        Vector3 lossyScale = bounds.transform.lossyScale;
        float worldWidth = Mathf.Max(0.01f, Mathf.Abs(bounds.Size.x * lossyScale.x));
        float worldHeight = Mathf.Max(0.01f, Mathf.Abs(bounds.Size.y * lossyScale.y));
        float worldDepth = Mathf.Max(0.01f, Mathf.Abs(bounds.Size.z * lossyScale.z));
        Vector3 worldCenter = bounds.transform.TransformPoint(bounds.Center);

        int clampedMaxRes = Mathf.Clamp(maxResolution, 128, 4096);
        float aspect = worldWidth / worldDepth;
        int texWidth = aspect >= 1f ? clampedMaxRes : Mathf.Max(64, Mathf.RoundToInt(clampedMaxRes * aspect));
        int texHeight = aspect >= 1f ? Mathf.Max(64, Mathf.RoundToInt(clampedMaxRes / aspect)) : clampedMaxRes;

        string assetPath = string.IsNullOrWhiteSpace(customAssetPath)
            ? ResolveBakeAssetPath(bounds)
            : customAssetPath.Replace('\\', '/');

        Scene targetScene = bounds.gameObject.scene;
        bool prevFog = RenderSettings.fog;
        var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        float prevShadowDistance = urpAsset != null ? urpAsset.shadowDistance : 0f;
        RenderTexture prevActiveRt = RenderTexture.active;
        RenderTexture rt = null;
        Texture2D tex = null;
        GameObject camGo = null;
        var disabledCeilings = new List<MeshRenderer>();

        try
        {
            RenderSettings.fog = false;
            if (renderShadows && urpAsset != null)
            {
                urpAsset.shadowDistance = Mathf.Max(prevShadowDistance, worldHeight + 250f);
            }

            if (hideCeilings)
            {
                DisableCeilingRenderers(targetScene, disabledCeilings);
            }

            camGo = new GameObject("__MinimapBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.cameraType = CameraType.Game;
            cam.orthographic = true;
            cam.orthographicSize = worldDepth * 0.5f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = worldHeight + 200f;
            cam.cullingMask = ~LayerMask.GetMask("UI");
            cam.useOcclusionCulling = false;
            cam.allowMSAA = true;
            cam.clearFlags = CameraClearFlags.SolidColor;

            Color bg = backgroundColor ?? new Color(0.08f, 0.09f, 0.11f, 1f);
            cam.backgroundColor = transparentBackground
                ? new Color(0f, 0f, 0f, 0f)
                : new Color(bg.r, bg.g, bg.b, 1f);

            UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = false;
            camData.renderShadows = renderShadows;
            camData.antialiasing = AntialiasingMode.None;

            Vector3 upAxis = bounds.transform.up.normalized;
            Vector3 forwardAxis = bounds.transform.forward.normalized;
            cam.transform.SetPositionAndRotation(
                worldCenter + upAxis * (worldHeight * 0.5f + 80f),
                Quaternion.LookRotation(-upAxis, forwardAxis));

            rt = RenderTexture.GetTemporary(
                texWidth,
                texHeight,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB,
                4);
            cam.targetTexture = rt;
            cam.aspect = aspect;
            cam.Render();

            RenderTexture.active = rt;
            tex = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, texWidth, texHeight), 0, 0, false);

            if (bounds.FlipU || bounds.FlipV)
            {
                FlipTexturePixels(tex, bounds.FlipU, bounds.FlipV);
            }

            tex.Apply(false, false);

            string fullPath = Path.GetFullPath(assetPath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = prevActiveRt;
            if (rt != null) RenderTexture.ReleaseTemporary(rt);
            if (tex != null) Object.DestroyImmediate(tex);
            if (camGo != null) Object.DestroyImmediate(camGo);

            for (int i = 0; i < disabledCeilings.Count; i++)
            {
                if (disabledCeilings[i] != null)
                {
                    disabledCeilings[i].enabled = true;
                }
            }

            if (urpAsset != null)
            {
                urpAsset.shadowDistance = prevShadowDistance;
            }
            RenderSettings.fog = prevFog;
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = Mathf.Max(2048, Mathf.NextPowerOfTwo(clampedMaxRes));
            importer.SaveAndReimport();
        }

        if (SpriteManager.Instance != null)
        {
            SpriteManager.Instance.ClearSceneCache();
        }
        SceneView.RepaintAll();
        return assetPath;
    }

    private static float FindDominantStageYaw(MeshRenderer[] renderers, Transform ignoreRoot, Scene targetScene)
    {
        double sumCos4 = 0.0;
        double sumSin4 = 0.0;

        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            if (mr.gameObject.scene != targetScene) continue;
            if (ignoreRoot != null && mr.transform.IsChildOf(ignoreRoot)) continue;

            Vector3 horizontalAxis = SelectMostHorizontalAxis(mr.transform);
            horizontalAxis.y = 0f;
            if (horizontalAxis.sqrMagnitude < 1e-6f) continue;

            Vector3 size = mr.bounds.size;
            double area = Mathf.Max(0.01f, size.x * size.z);
            double rad = Mathf.Atan2(horizontalAxis.x, horizontalAxis.z);

            sumCos4 += area * System.Math.Cos(4.0 * rad);
            sumSin4 += area * System.Math.Sin(4.0 * rad);
        }

        if (sumCos4 == 0.0 && sumSin4 == 0.0) return 0f;

        // 4-fold circular mean automatically maps yaw into [-45, +45] deg for orthogonal city grids.
        return (float)(System.Math.Atan2(sumSin4, sumCos4) * 0.25 * Mathf.Rad2Deg);
    }

    private static Vector3 SelectMostHorizontalAxis(Transform t)
    {
        Vector3 r = t.right;
        Vector3 u = t.up;
        Vector3 f = t.forward;

        float ar = Mathf.Abs(r.y);
        float au = Mathf.Abs(u.y);
        float af = Mathf.Abs(f.y);

        if (ar <= au && ar <= af) return r;
        return au <= af ? u : f;
    }

    private static bool ComputeRotatedStageBounds(
        MeshRenderer[] renderers,
        Transform ignoreRoot,
        Scene targetScene,
        Quaternion targetRot,
        out Bounds localCombined)
    {
        Quaternion invRot = Quaternion.Inverse(targetRot);
        bool hasAny = false;
        localCombined = default;

        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            if (mr.gameObject.scene != targetScene) continue;
            if (ignoreRoot != null && mr.transform.IsChildOf(ignoreRoot)) continue;

            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds meshBounds = mf.sharedMesh.bounds;
                EncapsulateBoxCorners(meshBounds.center, meshBounds.extents, mr.transform, invRot, ref hasAny, ref localCombined);
            }
            else
            {
                Bounds worldBounds = mr.bounds;
                EncapsulateBoxCorners(worldBounds.center, worldBounds.extents, null, invRot, ref hasAny, ref localCombined);
            }
        }

        return hasAny;
    }

    private static void EncapsulateBoxCorners(
        Vector3 center,
        Vector3 extents,
        Transform localTransform,
        Quaternion invTargetRot,
        ref bool hasAny,
        ref Bounds localCombined)
    {
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    var corner = new Vector3(
                        center.x + extents.x * x,
                        center.y + extents.y * y,
                        center.z + extents.z * z);

                    Vector3 worldCorner = localTransform != null ? localTransform.TransformPoint(corner) : corner;
                    Vector3 targetCorner = invTargetRot * worldCorner;

                    if (!hasAny)
                    {
                        localCombined = new Bounds(targetCorner, Vector3.zero);
                        hasAny = true;
                    }
                    else
                    {
                        localCombined.Encapsulate(targetCorner);
                    }
                }
            }
        }
    }

    private static void DisableCeilingRenderers(Scene targetScene, List<MeshRenderer> disabledOut)
    {
        ObscurableCeiling[] ceilings = Object.FindObjectsByType<ObscurableCeiling>(FindObjectsSortMode.None);
        for (int i = 0; i < ceilings.Length; i++)
        {
            ObscurableCeiling ceiling = ceilings[i];
            if (ceiling == null || ceiling.gameObject.scene != targetScene) continue;

            MeshRenderer[] renderers = ceiling.GetComponentsInChildren<MeshRenderer>(false);
            for (int j = 0; j < renderers.Length; j++)
            {
                MeshRenderer mr = renderers[j];
                if (mr != null && mr.enabled)
                {
                    mr.enabled = false;
                    disabledOut.Add(mr);
                }
            }
        }
    }

    private static void FlipTexturePixels(Texture2D tex, bool flipX, bool flipY)
    {
        int w = tex.width;
        int h = tex.height;
        Color32[] src = tex.GetPixels32();
        var dst = new Color32[src.Length];

        for (int y = 0; y < h; y++)
        {
            int srcY = flipY ? (h - 1 - y) : y;
            int dstRow = y * w;
            int srcRow = srcY * w;
            for (int x = 0; x < w; x++)
            {
                int srcX = flipX ? (w - 1 - x) : x;
                dst[dstRow + x] = src[srcRow + srcX];
            }
        }

        tex.SetPixels32(dst);
    }

    /// <summary>
    /// Creates a new MapZoneVolume GameObject grouped under a "Zones" child of the minimap bounds root.
    /// </summary>
    public static MapZoneVolume CreateZoneUnderBounds(StageMinimapBounds bounds, string initialName = null, Vector3? worldPos = null)
    {
        Transform zonesRoot = bounds.transform.Find("Zones");
        if (zonesRoot == null)
        {
            var zonesGo = new GameObject("Zones");
            Undo.RegisterCreatedObjectUndo(zonesGo, "Create Zones Group");
            zonesGo.transform.SetParent(bounds.transform, false);
            zonesRoot = zonesGo.transform;
        }

        string baseName = string.IsNullOrWhiteSpace(initialName) ? "Zone_New" : initialName.Trim();
        string uniqueName = GameObjectUtility.GetUniqueNameForSibling(zonesRoot, baseName);

        var zoneGo = new GameObject(uniqueName);
        Undo.RegisterCreatedObjectUndo(zoneGo, "Create Map Zone Volume");
        zoneGo.transform.SetParent(zonesRoot, false);

        Vector3 spawnPos;
        if (worldPos.HasValue)
        {
            spawnPos = worldPos.Value;
        }
        else if (SceneView.lastActiveSceneView != null)
        {
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            Vector2 clampedUV = bounds.WorldToNormalizedUV(pivot, clamp01: true);
            spawnPos = bounds.NormalizedUVToWorld(clampedUV, 0f);
        }
        else
        {
            spawnPos = bounds.transform.TransformPoint(bounds.Center);
        }

        zoneGo.transform.position = spawnPos;

        var volume = zoneGo.AddComponent<MapZoneVolume>();
        volume.ZoneNameKey = uniqueName;
        volume.Size = new Vector3(14f, 8f, 14f);
        EditorUtility.SetDirty(volume);
        return volume;
    }

    [MenuItem("GameObject/Scavenger/Minimap/Create Stage Minimap Setup", false, 10)]
    private static void CreateStageMinimapSetupMenu(MenuCommand command)
    {
        StageMinimapBounds existing = Object.FindFirstObjectByType<StageMinimapBounds>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            return;
        }

        var root = new GameObject("StageMinimap");
        GameObjectUtility.SetParentAndAlign(root, command.context as GameObject);
        Undo.RegisterCreatedObjectUndo(root, "Create Stage Minimap Setup");

        var bounds = root.AddComponent<StageMinimapBounds>();
        root.AddComponent<MapZoneTracker>();
        AutoFitToStageMeshes(bounds);

        Selection.activeGameObject = root;
    }

    [MenuItem("GameObject/Scavenger/Minimap/Create Map Zone Volume", false, 11)]
    private static void CreateMapZoneVolumeMenu(MenuCommand command)
    {
        var contextGo = command.context as GameObject;
        if (contextGo != null)
        {
            var parentBounds = contextGo.GetComponentInParent<StageMinimapBounds>();
            if (parentBounds != null)
            {
                MapZoneVolume childZone = CreateZoneUnderBounds(parentBounds);
                Selection.activeGameObject = childZone.gameObject;
                return;
            }
        }

        StageMinimapBounds bounds = Object.FindFirstObjectByType<StageMinimapBounds>();
        if (bounds != null && contextGo == null)
        {
            MapZoneVolume created = CreateZoneUnderBounds(bounds);
            Selection.activeGameObject = created.gameObject;
            return;
        }

        var zoneGo = new GameObject("Zone_New");
        GameObjectUtility.SetParentAndAlign(zoneGo, contextGo);
        Undo.RegisterCreatedObjectUndo(zoneGo, "Create Map Zone Volume");

        if (contextGo == null && SceneView.lastActiveSceneView != null)
        {
            zoneGo.transform.position = SceneView.lastActiveSceneView.pivot;
        }

        var volume = zoneGo.AddComponent<MapZoneVolume>();
        volume.ZoneNameKey = zoneGo.name;
        Selection.activeGameObject = zoneGo;
    }
}

