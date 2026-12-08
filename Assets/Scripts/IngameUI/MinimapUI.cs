using System.Collections.Generic;
using Scavenger.Environment;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controls the top-left minimap panel: keeps the player marker fixed at the viewport center,
/// rotates the marker to match the player's facing yaw, pans the map texture inversely behind it,
/// and updates the zone name bar from MapZoneTracker.
/// </summary>
[DisallowMultipleComponent]
public class MinimapUI : MonoBehaviour
{
    private const float MinVisibleWorldSpan = 10f;
    private const float FallbackViewportWidth = 208f;
    private const float TextureRetryInterval = 0.25f;
    private const float OfflinePlayerLookupInterval = 0.5f;

    [Header("UI References")]
    [SerializeField] private RectTransform viewportRect;
    [SerializeField] private RawImage mapRawImage;
    [SerializeField] private RectTransform playerMarkerRect;
    [SerializeField] private GameObject locationBarRoot;
    [SerializeField] private TMP_Text locationNameText;

    [Header("Minimap Settings")]
    [Tooltip("World width (in meters) visible across the minimap viewport width.")]
    [SerializeField, Min(10f)] private float visibleWorldSpan = 75f;

    [Tooltip("Additional Z rotation offset (degrees) added to the player marker sprite. 0 = sprite points Up (+Y).")]
    [SerializeField] private float markerAngleOffset;

    [SerializeField] private Transform targetOverride;

    [Header("Extraction Markers")]
    [SerializeField] private Sprite extractionMarkerSprite;
    [SerializeField] private Vector2 extractionMarkerSize = new Vector2(24f, 24f);
    [SerializeField] private Color extractionMarkerColor = Color.white;
    [SerializeField] private bool clampExtractionMarkersToEdge = true;
    [SerializeField, Min(0f)] private float extractionEdgePadding = 12f;

    private StageMinimapBounds _boundBounds;
    private bool _hasLoadedSprite;
    private float _nextTextureRetryTime;
    private float _nextOfflineLookupTime;
    private PlayerController _offlinePlayer;
    private RectTransform _extractionMarkerRoot;
    private readonly List<RectTransform> _extractionMarkerPool = new List<RectTransform>();
    private Sprite _resolvedExtractionSprite;

    public float VisibleWorldSpan
    {
        get => visibleWorldSpan;
        set => SetVisibleWorldSpan(value);
    }

    public Transform TargetOverride
    {
        get => targetOverride;
        set => targetOverride = value;
    }

    /// <summary>
    /// Updates the visible world span (zoom level) and refreshes the minimap layout.
    /// </summary>
    public void SetVisibleWorldSpan(float meters)
    {
        visibleWorldSpan = Mathf.Max(MinVisibleWorldSpan, meters);
        UpdateMinimapTransform();
    }

    /// <summary>
    /// Rebinds active bounds, refreshes location text, and updates map panning and marker rotation immediately.
    /// </summary>
    public void ForceRefresh()
    {
        BindBounds(StageMinimapBounds.Active);
        RefreshLocationText();
        UpdateMinimapTransform();
    }

    private void OnEnable()
    {
        StageMinimapBounds.OnActiveBoundsChanged += HandleActiveBoundsChanged;
        MapZoneTracker.OnLocationChanged += HandleLocationChanged;
        LocalizationManager.OnLanguageChanged += RefreshLocationText;
        ExtractionZone.OnActiveZonesChanged += UpdateMinimapTransform;

        EnsureCenteredRect(playerMarkerRect);
        if (playerMarkerRect != null)
        {
            playerMarkerRect.anchoredPosition = Vector2.zero;
        }

        if (mapRawImage != null)
        {
            EnsureCenteredRect(mapRawImage.rectTransform);
        }

        ForceRefresh();
    }

    private void OnDisable()
    {
        StageMinimapBounds.OnActiveBoundsChanged -= HandleActiveBoundsChanged;
        MapZoneTracker.OnLocationChanged -= HandleLocationChanged;
        LocalizationManager.OnLanguageChanged -= RefreshLocationText;
        ExtractionZone.OnActiveZonesChanged -= UpdateMinimapTransform;
    }

    private void LateUpdate()
    {
        if (StageMinimapBounds.Active != _boundBounds)
        {
            BindBounds(StageMinimapBounds.Active);
            RefreshLocationText();
        }
        else if (_boundBounds != null && !_hasLoadedSprite && Time.unscaledTime >= _nextTextureRetryTime)
        {
            TryLoadMinimapTexture();
        }

        UpdateMinimapTransform();
    }

    private void HandleActiveBoundsChanged(StageMinimapBounds bounds)
    {
        BindBounds(bounds);
        RefreshLocationText();
        UpdateMinimapTransform();
    }

    private void BindBounds(StageMinimapBounds bounds)
    {
        _boundBounds = bounds;
        _hasLoadedSprite = false;
        _nextTextureRetryTime = 0f;
        TryLoadMinimapTexture();
    }

    private void TryLoadMinimapTexture()
    {
        if (mapRawImage == null) return;

        if (_boundBounds == null)
        {
            ClearMapTexture();
            return;
        }

        Sprite sprite = _boundBounds.LoadMinimapSprite();
        if (sprite != null && sprite.texture != null)
        {
            Texture2D tex = sprite.texture;
            Rect tr = sprite.textureRect;
            mapRawImage.texture = tex;
            mapRawImage.uvRect = new Rect(
                tr.x / tex.width,
                tr.y / tex.height,
                tr.width / tex.width,
                tr.height / tex.height);
            mapRawImage.color = Color.white;
            _hasLoadedSprite = true;
            return;
        }

        ClearMapTexture();
        _nextTextureRetryTime = Time.unscaledTime + TextureRetryInterval;
    }

    private void ClearMapTexture()
    {
        if (mapRawImage == null) return;
        mapRawImage.texture = null;
        // Keep transparent when texture is absent so ViewportBg renders instead of white fallback.
        mapRawImage.color = new Color(1f, 1f, 1f, 0f);
    }

    private void UpdateMinimapTransform()
    {
        if (playerMarkerRect != null)
        {
            playerMarkerRect.anchoredPosition = Vector2.zero;
        }

        if (_boundBounds == null || mapRawImage == null) return;

        float vpWidth = viewportRect != null ? viewportRect.rect.width : 0f;
        if (vpWidth <= 1f) vpWidth = FallbackViewportWidth;
        float vpHeight = viewportRect != null ? viewportRect.rect.height : vpWidth;
        if (vpHeight <= 1f) vpHeight = vpWidth;

        float pxPerMeter = vpWidth / Mathf.Max(MinVisibleWorldSpan, visibleWorldSpan);
        Vector3 boundsSize = _boundBounds.Size;
        float mapWidth = boundsSize.x * pxPerMeter;
        float mapHeight = boundsSize.z * pxPerMeter;

        RectTransform mapRect = mapRawImage.rectTransform;
        mapRect.sizeDelta = new Vector2(mapWidth, mapHeight);

        Transform target = ResolveTargetTransform();
        if (target == null)
        {
            HideUnusedExtractionMarkers(0);
            return;
        }

        // Unclamped UV keeps the player fixed at the viewport center even past stage edges.
        Vector2 uv = _boundBounds.WorldToNormalizedUV(target.position, false);
        mapRect.anchoredPosition = new Vector2(
            -(uv.x - 0.5f) * mapWidth,
            -(uv.y - 0.5f) * mapHeight);

        UpdateExtractionMarkers(uv, mapWidth, mapHeight, vpWidth, vpHeight);

        if (playerMarkerRect != null)
        {
            float zAngle = _boundBounds.WorldYawToMinimapAngle(target.eulerAngles.y) + markerAngleOffset;
            playerMarkerRect.localEulerAngles = new Vector3(0f, 0f, zAngle);
        }
    }

    private void UpdateExtractionMarkers(Vector2 playerUv, float mapWidth, float mapHeight, float vpWidth, float vpHeight)
    {
        var zones = ExtractionZone.Zones;
        if (zones == null || zones.Count == 0 || _boundBounds == null)
        {
            HideUnusedExtractionMarkers(0);
            return;
        }

        EnsureExtractionMarkerRoot();
        if (_extractionMarkerRoot == null) return;

        Sprite iconSprite = ResolveExtractionSprite();
        float halfW = Mathf.Max(8f, vpWidth * 0.5f - extractionEdgePadding);
        float halfH = Mathf.Max(8f, vpHeight * 0.5f - extractionEdgePadding);

        int activeCount = 0;
        for (int i = 0; i < zones.Count; i++)
        {
            ExtractionZone zone = zones[i];
            if (zone == null || !zone.isActiveAndEnabled) continue;

            RectTransform markerRect = GetOrCreateExtractionMarker(activeCount, iconSprite);
            if (markerRect == null) continue;

            Vector2 zoneUv = _boundBounds.WorldToNormalizedUV(zone.transform.position, false);
            Vector2 delta = new Vector2(
                (zoneUv.x - playerUv.x) * mapWidth,
                (zoneUv.y - playerUv.y) * mapHeight);

            if (clampExtractionMarkersToEdge && (Mathf.Abs(delta.x) > halfW || Mathf.Abs(delta.y) > halfH))
            {
                float scaleX = halfW / Mathf.Max(0.001f, Mathf.Abs(delta.x));
                float scaleY = halfH / Mathf.Max(0.001f, Mathf.Abs(delta.y));
                delta *= Mathf.Min(scaleX, scaleY);
            }

            markerRect.anchoredPosition = delta;
            if (!markerRect.gameObject.activeSelf)
            {
                markerRect.gameObject.SetActive(true);
            }
            activeCount++;
        }

        HideUnusedExtractionMarkers(activeCount);
    }

    private void EnsureExtractionMarkerRoot()
    {
        if (_extractionMarkerRoot != null) return;

        Transform parentTr = viewportRect != null
            ? viewportRect
            : (playerMarkerRect != null ? playerMarkerRect.parent : transform);
        if (parentTr == null) return;

        var rootGo = new GameObject("ExtractionMarkers", typeof(RectTransform));
        _extractionMarkerRoot = rootGo.GetComponent<RectTransform>();
        _extractionMarkerRoot.SetParent(parentTr, false);
        EnsureCenteredRect(_extractionMarkerRoot);
        _extractionMarkerRoot.anchoredPosition = Vector2.zero;
        _extractionMarkerRoot.sizeDelta = Vector2.zero;

        if (playerMarkerRect != null && playerMarkerRect.parent == parentTr)
        {
            _extractionMarkerRoot.SetSiblingIndex(playerMarkerRect.GetSiblingIndex());
        }
    }

    private RectTransform GetOrCreateExtractionMarker(int index, Sprite sprite)
    {
        while (_extractionMarkerPool.Count <= index)
        {
            var go = new GameObject($"ExtractionMarker_{_extractionMarkerPool.Count}", typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_extractionMarkerRoot, false);
            EnsureCenteredRect(rt);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            _extractionMarkerPool.Add(rt);
        }

        RectTransform markerRect = _extractionMarkerPool[index];
        markerRect.sizeDelta = extractionMarkerSize;
        var image = markerRect.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = sprite;
            image.color = extractionMarkerColor;
            image.enabled = sprite != null;
        }
        return markerRect;
    }

    private void HideUnusedExtractionMarkers(int activeCount)
    {
        for (int i = activeCount; i < _extractionMarkerPool.Count; i++)
        {
            if (_extractionMarkerPool[i] != null && _extractionMarkerPool[i].gameObject.activeSelf)
            {
                _extractionMarkerPool[i].gameObject.SetActive(false);
            }
        }
    }

    private Sprite ResolveExtractionSprite()
    {
        if (extractionMarkerSprite != null) return extractionMarkerSprite;
        if (_resolvedExtractionSprite == null)
        {
            _resolvedExtractionSprite = Resources.Load<Sprite>("Minimap/minimap_extraction_marker");
        }
        return _resolvedExtractionSprite;
    }

    private Transform ResolveTargetTransform()
    {
        if (targetOverride != null) return targetOverride;

        if (PlayerController.LocalInstance != null)
        {
            return PlayerController.LocalInstance.transform;
        }

        if (MapZoneTracker.Instance != null)
        {
            Transform tracked = MapZoneTracker.Instance.ResolveTargetTransform();
            if (tracked != null) return tracked;
        }

        bool isOffline = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
        if (!isOffline) return null;

        if (_offlinePlayer == null && Time.unscaledTime >= _nextOfflineLookupTime)
        {
            _nextOfflineLookupTime = Time.unscaledTime + OfflinePlayerLookupInterval;
            _offlinePlayer = Object.FindFirstObjectByType<PlayerController>();
        }

        return _offlinePlayer != null ? _offlinePlayer.transform : null;
    }

    private void RefreshLocationText()
    {
        string displayName = MapZoneTracker.CurrentDisplayName;
        if (string.IsNullOrEmpty(displayName) && _boundBounds != null)
        {
            displayName = _boundBounds.ResolveDefaultLocationName();
        }

        HandleLocationChanged(displayName);
    }

    private void HandleLocationChanged(string displayName)
    {
        if (locationNameText != null)
        {
            locationNameText.text = displayName ?? string.Empty;
        }

        if (locationBarRoot != null && !locationBarRoot.activeSelf && !string.IsNullOrEmpty(displayName))
        {
            locationBarRoot.SetActive(true);
        }
    }

    private static void EnsureCenteredRect(RectTransform rect)
    {
        if (rect == null) return;
        Vector2 half = new Vector2(0.5f, 0.5f);
        rect.anchorMin = half;
        rect.anchorMax = half;
        rect.pivot = half;
    }
}

