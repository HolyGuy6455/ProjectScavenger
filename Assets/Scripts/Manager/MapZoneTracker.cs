using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Tracks the local player's current MapZoneVolume by polling position and priority,
/// raising UI-friendly events only when the resolved zone or display name changes.
/// </summary>
[DisallowMultipleComponent]
public class MapZoneTracker : MonoBehaviour
{
    public static MapZoneTracker Instance { get; private set; }
    public static MapZoneVolume CurrentZone { get; private set; }
    public static string CurrentZoneId { get; private set; } = string.Empty;
    public static string CurrentDisplayName { get; private set; } = string.Empty;
    public static StageMinimapBounds CurrentBounds => StageMinimapBounds.Active;

    /// <summary>
    /// Fired when the resolved display name changes (including language switches or outside-zone fallback).
    /// </summary>
    public static event Action<string> OnLocationChanged;

    /// <summary>
    /// Fired when the logical zone ID changes, passing (zoneId, displayName).
    /// </summary>
    public static event Action<string, string> OnZoneIdChanged;

    /// <summary>
    /// Fired when the winning MapZoneVolume component instance changes, passing (previousVolume, currentVolume).
    /// </summary>
    public static event Action<MapZoneVolume, MapZoneVolume> OnZoneVolumeChanged;

    private static bool _dirty;

    [Header("Tracking Settings")]
    [SerializeField, Range(0.02f, 1f)] private float pollInterval = 0.1f;
    [SerializeField] private bool useStageNameWhenOutsideZones = true;
    [SerializeField] private Transform targetOverride;

    private float _nextPollTime;
    private float _nextOfflineLookupTime;
    private PlayerController _offlinePlayer;
    private bool _hasEvaluated;

    public float PollInterval
    {
        get => pollInterval;
        set => pollInterval = Mathf.Clamp(value, 0.02f, 1f);
    }

    public bool UseStageNameWhenOutsideZones
    {
        get => useStageNameWhenOutsideZones;
        set
        {
            if (useStageNameWhenOutsideZones == value) return;
            useStageNameWhenOutsideZones = value;
            _dirty = true;
        }
    }

    public Transform TargetOverride
    {
        get => targetOverride;
        set
        {
            targetOverride = value;
            _dirty = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Instance = null;
        CurrentZone = null;
        CurrentZoneId = string.Empty;
        CurrentDisplayName = string.Empty;
        OnLocationChanged = null;
        OnZoneIdChanged = null;
        OnZoneVolumeChanged = null;
        _dirty = false;
    }

    /// <summary>
    /// Requests re-evaluation on the next tracker update (called when zones or bounds change).
    /// </summary>
    public static void NotifyVolumesChanged()
    {
        _dirty = true;
    }

    /// <summary>
    /// Finds the highest-priority active MapZoneVolume containing worldPosition, breaking ties by center proximity.
    /// </summary>
    public static MapZoneVolume FindZoneAtPosition(Vector3 worldPosition)
    {
        var volumes = MapZoneVolume.Volumes;
        MapZoneVolume bestVolume = null;
        int bestPriority = int.MinValue;
        float bestDistanceSq = float.MaxValue;

        for (int i = 0; i < volumes.Count; i++)
        {
            MapZoneVolume volume = volumes[i];
            if (volume == null || !volume.isActiveAndEnabled) continue;
            if (!volume.ContainsWorldPoint(worldPosition)) continue;

            int volumePriority = volume.Priority;
            if (bestVolume == null || volumePriority > bestPriority)
            {
                bestVolume = volume;
                bestPriority = volumePriority;
                bestDistanceSq = volume.GetNormalizedHorizontalDistanceSq(worldPosition);
            }
            else if (volumePriority == bestPriority)
            {
                float distSq = volume.GetNormalizedHorizontalDistanceSq(worldPosition);
                if (distSq < bestDistanceSq)
                {
                    bestVolume = volume;
                    bestDistanceSq = distSq;
                }
            }
        }

        return bestVolume;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
        _dirty = true;
        _nextPollTime = 0f;
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        Instance = null;
        ClearCurrentState();
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        if (!_dirty && Time.unscaledTime < _nextPollTime) return;

        Transform target = ResolveTargetTransform();
        if (target == null)
        {
            _nextPollTime = Time.unscaledTime + pollInterval;
            return;
        }

        _dirty = false;
        _nextPollTime = Time.unscaledTime + pollInterval;
        EvaluateAtPosition(target.position);
    }

    /// <summary>
    /// Forces an immediate zone re-evaluation using the current tracked target if available.
    /// </summary>
    public void ForceRefresh()
    {
        Transform target = ResolveTargetTransform();
        if (target != null)
        {
            EvaluateAtPosition(target.position);
        }
    }

    /// <summary>
    /// Evaluates active MapZoneVolumes at worldPosition and dispatches events for any detected changes.
    /// </summary>
    public void EvaluateAtPosition(Vector3 worldPosition)
    {
        MapZoneVolume bestVolume = FindZoneAtPosition(worldPosition);

        string nextZoneId;
        string nextDisplayName;

        if (bestVolume != null)
        {
            nextZoneId = bestVolume.GetZoneId();
            nextDisplayName = bestVolume.GetDisplayName();
        }
        else
        {
            nextZoneId = string.Empty;
            nextDisplayName = useStageNameWhenOutsideZones && StageMinimapBounds.Active != null
                ? StageMinimapBounds.Active.ResolveDefaultLocationName()
                : string.Empty;
        }

        bool firstEval = !_hasEvaluated;
        _hasEvaluated = true;

        MapZoneVolume prevVolume = CurrentZone;
        string prevZoneId = CurrentZoneId;
        string prevDisplayName = CurrentDisplayName;

        bool volumeChanged = prevVolume != bestVolume;
        bool zoneIdChanged = firstEval || !string.Equals(prevZoneId, nextZoneId, StringComparison.Ordinal);
        bool displayChanged = firstEval || !string.Equals(prevDisplayName, nextDisplayName, StringComparison.Ordinal);

        CurrentZone = bestVolume;
        CurrentZoneId = nextZoneId;
        CurrentDisplayName = nextDisplayName;

        if (volumeChanged)
        {
            OnZoneVolumeChanged?.Invoke(prevVolume, bestVolume);
        }

        if (zoneIdChanged)
        {
            OnZoneIdChanged?.Invoke(nextZoneId, nextDisplayName);
        }

        if (displayChanged)
        {
            OnLocationChanged?.Invoke(nextDisplayName);
        }
    }

    /// <summary>
    /// Returns the transform currently used for zone tracking (override, local owner player, or offline fallback).
    /// </summary>
    public Transform ResolveTargetTransform()
    {
        if (targetOverride != null) return targetOverride;

        if (PlayerController.LocalInstance != null)
        {
            return PlayerController.LocalInstance.transform;
        }

        bool isOffline = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
        if (!isOffline) return null;

        if (_offlinePlayer == null && Time.unscaledTime >= _nextOfflineLookupTime)
        {
            _nextOfflineLookupTime = Time.unscaledTime + 0.5f;
            _offlinePlayer = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
        }

        return _offlinePlayer != null ? _offlinePlayer.transform : null;
    }

    private void HandleLanguageChanged()
    {
        _dirty = true;
        if (_hasEvaluated && Application.isPlaying)
        {
            ForceRefresh();
        }
    }

    private static void ClearCurrentState()
    {
        MapZoneVolume prevVolume = CurrentZone;
        bool hadZoneId = !string.IsNullOrEmpty(CurrentZoneId);
        bool hadDisplay = !string.IsNullOrEmpty(CurrentDisplayName);

        CurrentZone = null;
        CurrentZoneId = string.Empty;
        CurrentDisplayName = string.Empty;

        if (prevVolume != null)
        {
            OnZoneVolumeChanged?.Invoke(prevVolume, null);
        }

        if (hadZoneId)
        {
            OnZoneIdChanged?.Invoke(string.Empty, string.Empty);
        }

        if (hadDisplay)
        {
            OnLocationChanged?.Invoke(string.Empty);
        }
    }
}

