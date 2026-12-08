using System;
using System.Collections.Generic;
using Scavenger.UI;
using UnityEngine;

/// <summary>
/// Defines the world-space footprint mapped to a stage's 2D minimap texture and resolves stage minimap metadata.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class StageMinimapBounds : MonoBehaviour
{
    private static readonly List<StageMinimapBounds> ActiveInstances = new List<StageMinimapBounds>();

    public static StageMinimapBounds Active { get; private set; }
    public static event Action<StageMinimapBounds> OnActiveBoundsChanged;

    [Header("Stage Reference")]
    [Tooltip("Fallback StageData ID used when testing a stage scene directly without going through OutGameUIManager.")]
    [SerializeField] private int defaultStageId = 1;

    [Tooltip("Fallback Resources path (e.g. Minimap/stage001_minimap) when StageData is unavailable or minimapImage is empty.")]
    [SerializeField] private string minimapResourceOverride = "Minimap/stage001_minimap";

    [Tooltip("Optional fallback zone name or localization key shown outside all MapZoneVolumes. Empty uses StageData name.")]
    [SerializeField] private string defaultZoneNameKey = string.Empty;

    [Header("World Bounds (Local Space)")]
    [SerializeField] private Vector3 center = Vector3.zero;
    [SerializeField] private Vector3 size = new Vector3(100f, 20f, 100f);

    [Header("UV Orientation")]
    [SerializeField] private bool flipU;
    [SerializeField] private bool flipV;

    [Header("Editor Gizmos")]
    [SerializeField] private Color boundsColor = new Color(1f, 0.78f, 0.15f, 0.9f);

    public int DefaultStageId
    {
        get => defaultStageId;
        set => defaultStageId = value;
    }

    public string MinimapResourceOverride
    {
        get => minimapResourceOverride;
        set => minimapResourceOverride = value ?? string.Empty;
    }

    public string DefaultZoneNameKey
    {
        get => defaultZoneNameKey;
        set
        {
            defaultZoneNameKey = value ?? string.Empty;
            MapZoneTracker.NotifyVolumesChanged();
        }
    }

    public Vector3 Center
    {
        get => center;
        set => center = value;
    }

    public Vector3 Size
    {
        get => size;
        set => size = ClampSize(value);
    }

    public bool FlipU
    {
        get => flipU;
        set => flipU = value;
    }

    public bool FlipV
    {
        get => flipV;
        set => flipV = value;
    }

    public Color BoundsColor
    {
        get => boundsColor;
        set => boundsColor = value;
    }

    private void OnEnable()
    {
        if (!ActiveInstances.Contains(this))
        {
            ActiveInstances.Add(this);
        }

        if (Active != this)
        {
            Active = this;
            OnActiveBoundsChanged?.Invoke(Active);
        }
        MapZoneTracker.NotifyVolumesChanged();
    }

    private void OnDisable()
    {
        ActiveInstances.Remove(this);

        if (Active == this)
        {
            Active = ActiveInstances.Count > 0 ? ActiveInstances[ActiveInstances.Count - 1] : null;
            OnActiveBoundsChanged?.Invoke(Active);
        }
        MapZoneTracker.NotifyVolumesChanged();
    }

    private void OnValidate()
    {
        size = ClampSize(size);
        MapZoneTracker.NotifyVolumesChanged();
    }

    /// <summary>
    /// Converts a world-space position into normalized [0, 1] minimap UV coordinates.
    /// </summary>
    public Vector2 WorldToNormalizedUV(Vector3 worldPos, bool clamp01 = true)
    {
        Vector3 local = transform.InverseTransformPoint(worldPos) - center;
        float u = (local.x / Mathf.Max(0.001f, size.x)) + 0.5f;
        float v = (local.z / Mathf.Max(0.001f, size.z)) + 0.5f;

        if (flipU) u = 1f - u;
        if (flipV) v = 1f - v;

        if (clamp01)
        {
            u = Mathf.Clamp01(u);
            v = Mathf.Clamp01(v);
        }

        return new Vector2(u, v);
    }

    /// <summary>
    /// Converts normalized [0, 1] minimap UV coordinates back into a world-space position.
    /// </summary>
    public Vector3 NormalizedUVToWorld(Vector2 uv, float localY = 0f)
    {
        float rawU = flipU ? 1f - uv.x : uv.x;
        float rawV = flipV ? 1f - uv.y : uv.y;

        Vector3 local = center + new Vector3(
            (rawU - 0.5f) * size.x,
            localY,
            (rawV - 0.5f) * size.z);

        return transform.TransformPoint(local);
    }

    /// <summary>
    /// Converts a world-space position into local anchored coordinates inside a minimap RectTransform.
    /// </summary>
    public Vector2 WorldToRectPosition(Vector3 worldPos, RectTransform mapRect, bool clamp01 = true)
    {
        if (mapRect == null) return Vector2.zero;

        Vector2 uv = WorldToNormalizedUV(worldPos, clamp01);
        Rect rect = mapRect.rect;
        return new Vector2(
            Mathf.Lerp(rect.xMin, rect.xMax, uv.x),
            Mathf.Lerp(rect.yMin, rect.yMax, uv.y));
    }

    /// <summary>
    /// Converts a world-space Y yaw angle (degrees) into a UI Z rotation (degrees) aligned to this minimap.
    /// </summary>
    public float WorldYawToMinimapAngle(float worldYawDegrees)
    {
        Vector3 worldForward = Quaternion.Euler(0f, worldYawDegrees, 0f) * Vector3.forward;
        Vector3 localDir = transform.InverseTransformDirection(worldForward);

        float uDir = flipU ? -localDir.x : localDir.x;
        float vDir = flipV ? -localDir.z : localDir.z;
        if (uDir * uDir + vDir * vDir < 1e-6f) return 0f;

        return Mathf.Atan2(-uDir, vDir) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// Determines the active stage ID from explicit override, OutGameUIManager selection, or defaultStageId.
    /// </summary>
    public int ResolveStageId(int explicitStageId = 0)
    {
        if (explicitStageId > 0) return explicitStageId;

        if (OutGameUIManager.Instance != null && OutGameUIManager.Instance.SelectedStageId > 0)
        {
            return OutGameUIManager.Instance.SelectedStageId;
        }

        return defaultStageId;
    }

    /// <summary>
    /// Looks up StageData for the resolved stage ID when DataManager is loaded.
    /// </summary>
    public StageData ResolveStageData(int explicitStageId = 0)
    {
        if (DataManager.Instance == null) return null;

        int stageId = ResolveStageId(explicitStageId);
        return stageId > 0 ? DataManager.Instance.GetData<StageData>("Stage", stageId) : null;
    }

    /// <summary>
    /// Returns the Resources path for the stage minimap sprite, preferring StageData.minimapImage.
    /// </summary>
    public string ResolveMinimapResourcePath(int explicitStageId = 0)
    {
        StageData stageData = ResolveStageData(explicitStageId);
        if (stageData != null && !string.IsNullOrWhiteSpace(stageData.minimapImage))
        {
            // Only prefer StageData.minimapImage when the resolved StageData actually maps to this scene.
            if (string.Equals(stageData.sceneName, gameObject.scene.name, StringComparison.OrdinalIgnoreCase))
            {
                return stageData.minimapImage.Trim();
            }
        }

        if (!string.IsNullOrWhiteSpace(minimapResourceOverride))
        {
            return minimapResourceOverride.Trim();
        }

        return stageData != null && !string.IsNullOrWhiteSpace(stageData.minimapImage)
            ? stageData.minimapImage.Trim()
            : string.Empty;
    }

    /// <summary>
    /// Loads the minimap Sprite via SpriteManager for the resolved stage.
    /// </summary>
    public Sprite LoadMinimapSprite(int explicitStageId = 0)
    {
        string path = ResolveMinimapResourcePath(explicitStageId);
        if (string.IsNullOrEmpty(path)) return null;
        return SpriteManager.Instance != null
            ? SpriteManager.Instance.LoadSprite(path)
            : Resources.Load<Sprite>(path);
    }

    /// <summary>
    /// Resolves the fallback location display name used when the player is outside every MapZoneVolume.
    /// </summary>
    public string ResolveDefaultLocationName(int explicitStageId = 0)
    {
        if (!string.IsNullOrWhiteSpace(defaultZoneNameKey))
        {
            string trimmed = defaultZoneNameKey.Trim();
            return LocalizationManager.HasKey(trimmed)
                ? LocalizationManager.Get(trimmed)
                : trimmed;
        }

        StageData stageData = ResolveStageData(explicitStageId);
        return stageData != null ? stageData.GetLocalizedName() : string.Empty;
    }

    private static Vector3 ClampSize(Vector3 value)
    {
        return new Vector3(
            Mathf.Max(0.1f, value.x),
            Mathf.Max(0.1f, value.y),
            Mathf.Max(0.1f, value.z));
    }

    private void OnDrawGizmos()
    {
        DrawBoundsGizmo(selected: false);
    }

    private void OnDrawGizmosSelected()
    {
        DrawBoundsGizmo(selected: true);
    }

    private void DrawBoundsGizmo(bool selected)
    {
        Matrix4x4 prevMatrix = Gizmos.matrix;
        Color prevColor = Gizmos.color;

        Gizmos.matrix = transform.localToWorldMatrix;

        Color wireColor = selected
            ? new Color(1f, 0.92f, 0.25f, 1f)
            : boundsColor;
        Gizmos.color = wireColor;
        Gizmos.DrawWireCube(center, size);

        Vector3 groundCenter = new Vector3(center.x, center.y - size.y * 0.5f, center.z);
        Vector3 groundSize = new Vector3(size.x, 0.05f, size.z);
        Gizmos.color = new Color(wireColor.r, wireColor.g, wireColor.b, selected ? 0.14f : 0.06f);
        Gizmos.DrawCube(groundCenter, groundSize);

        Gizmos.color = prevColor;
        Gizmos.matrix = prevMatrix;
    }
}

