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

    private StageMinimapBounds _boundBounds;
    private bool _hasLoadedSprite;
    private float _nextTextureRetryTime;
    private float _nextOfflineLookupTime;
    private PlayerController _offlinePlayer;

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

        float pxPerMeter = vpWidth / Mathf.Max(MinVisibleWorldSpan, visibleWorldSpan);
        Vector3 boundsSize = _boundBounds.Size;
        float mapWidth = boundsSize.x * pxPerMeter;
        float mapHeight = boundsSize.z * pxPerMeter;

        RectTransform mapRect = mapRawImage.rectTransform;
        mapRect.sizeDelta = new Vector2(mapWidth, mapHeight);

        Transform target = ResolveTargetTransform();
        if (target == null) return;

        // Unclamped UV keeps the player fixed at the viewport center even past stage edges.
        Vector2 uv = _boundBounds.WorldToNormalizedUV(target.position, false);
        mapRect.anchoredPosition = new Vector2(
            -(uv.x - 0.5f) * mapWidth,
            -(uv.y - 0.5f) * mapHeight);

        if (playerMarkerRect != null)
        {
            float zAngle = _boundBounds.WorldYawToMinimapAngle(target.eulerAngles.y) + markerAngleOffset;
            playerMarkerRect.localEulerAngles = new Vector3(0f, 0f, zAngle);
        }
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

