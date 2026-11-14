using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Non-physics map region volume used to resolve the player's current location name on the minimap.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class MapZoneVolume : MonoBehaviour
{
    private static readonly List<MapZoneVolume> ActiveVolumes = new List<MapZoneVolume>();

    /// <summary>
    /// All currently enabled zone volumes in loaded scenes.
    /// </summary>
    public static IReadOnlyList<MapZoneVolume> Volumes => ActiveVolumes;

    [Header("Zone Identity")]
    [Tooltip("Localization key (e.g. ZONE_SHOPPING_DISTRICT) or direct display text if no localization key exists.")]
    [SerializeField] private string zoneNameKey = string.Empty;

    [Tooltip("Optional fallback text shown when zoneNameKey is not registered in the localization table.")]
    [SerializeField] private string fallbackDisplayName = string.Empty;

    [Tooltip("Higher priority wins when multiple zones overlap (e.g. street = 0, interior = 10).")]
    [SerializeField] private int priority;

    [Header("Volume Shape (Local Space)")]
    [SerializeField] private Vector3 center = Vector3.zero;
    [SerializeField] private Vector3 size = new Vector3(12f, 6f, 12f);

    [Tooltip("When false, ignores vertical Y bounds so outdoor zones span all ground heights.")]
    [SerializeField] private bool checkHeight;

    [Header("Editor Gizmos")]
    [SerializeField] private Color gizmoColor = new Color(0.2f, 0.85f, 1f, 0.18f);
    [SerializeField] private bool alwaysShowGizmo = true;

    public string ZoneNameKey
    {
        get => zoneNameKey;
        set
        {
            zoneNameKey = value ?? string.Empty;
            MapZoneTracker.NotifyVolumesChanged();
        }
    }

    public string FallbackDisplayName
    {
        get => fallbackDisplayName;
        set
        {
            fallbackDisplayName = value ?? string.Empty;
            MapZoneTracker.NotifyVolumesChanged();
        }
    }

    public int Priority
    {
        get => priority;
        set
        {
            priority = value;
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

    public bool CheckHeight
    {
        get => checkHeight;
        set => checkHeight = value;
    }

    public Color GizmoColor
    {
        get => gizmoColor;
        set => gizmoColor = value;
    }

    public bool AlwaysShowGizmo
    {
        get => alwaysShowGizmo;
        set => alwaysShowGizmo = value;
    }

    private void OnEnable()
    {
        if (!ActiveVolumes.Contains(this))
        {
            ActiveVolumes.Add(this);
        }
        MapZoneTracker.NotifyVolumesChanged();
    }

    private void OnDisable()
    {
        ActiveVolumes.Remove(this);
        MapZoneTracker.NotifyVolumesChanged();
    }

    private void OnValidate()
    {
        size = ClampSize(size);
        MapZoneTracker.NotifyVolumesChanged();
    }

    /// <summary>
    /// Returns a logical identifier shared by boxes belonging to the same named area (e.g. L-shaped zones).
    /// </summary>
    public string GetZoneId()
    {
        if (!string.IsNullOrWhiteSpace(zoneNameKey))
        {
            return zoneNameKey.Trim();
        }

        if (!string.IsNullOrWhiteSpace(fallbackDisplayName))
        {
            return fallbackDisplayName.Trim();
        }

        return gameObject.name;
    }

    /// <summary>
    /// Resolves the localized display name, falling back to fallbackDisplayName or raw zoneNameKey if unlocalized.
    /// </summary>
    public string GetDisplayName()
    {
        if (!string.IsNullOrWhiteSpace(zoneNameKey))
        {
            string trimmedKey = zoneNameKey.Trim();
            if (LocalizationManager.HasKey(trimmedKey))
            {
                return LocalizationManager.Get(trimmedKey);
            }

            return !string.IsNullOrWhiteSpace(fallbackDisplayName)
                ? fallbackDisplayName.Trim()
                : trimmedKey;
        }

        if (!string.IsNullOrWhiteSpace(fallbackDisplayName))
        {
            return fallbackDisplayName.Trim();
        }

        return gameObject.name;
    }

    /// <summary>
    /// Returns true if the given world-space position lies inside this oriented bounding volume.
    /// </summary>
    public bool ContainsWorldPoint(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint) - center;
        Vector3 half = size * 0.5f;

        if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.z) > half.z)
        {
            return false;
        }

        return !checkHeight || Mathf.Abs(local.y) <= half.y;
    }

    /// <summary>
    /// Computes normalized squared horizontal distance from volume center for deterministic tie-breaking.
    /// </summary>
    public float GetNormalizedHorizontalDistanceSq(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint) - center;
        float dx = local.x / Mathf.Max(0.05f, size.x * 0.5f);
        float dz = local.z / Mathf.Max(0.05f, size.z * 0.5f);
        return dx * dx + dz * dz;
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
        if (!alwaysShowGizmo) return;
        DrawZoneGizmo(selected: false);
    }

    private void OnDrawGizmosSelected()
    {
        DrawZoneGizmo(selected: true);
    }

    private void DrawZoneGizmo(bool selected)
    {
        Matrix4x4 prevMatrix = Gizmos.matrix;
        Color prevColor = Gizmos.color;

        Gizmos.matrix = transform.localToWorldMatrix;

        Color fill = gizmoColor;
        if (selected)
        {
            fill.a = Mathf.Max(fill.a, 0.25f);
        }
        Gizmos.color = fill;
        Gizmos.DrawCube(center, size);

        Color outline = selected
            ? new Color(1f, 0.95f, 0.35f, 1f)
            : new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.85f);
        Gizmos.color = outline;
        Gizmos.DrawWireCube(center, size);

        Gizmos.color = prevColor;
        Gizmos.matrix = prevMatrix;
    }
}

