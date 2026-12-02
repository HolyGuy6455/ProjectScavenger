using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 소나 궁극기 '초집중 청음' 활성화 중 마킹된 적의 록온 배지(순번·남은 사격 수)와
/// 플레이어 상단 마킹 진행 상태 배지를 월드→스크린 좌표로 추적 표시합니다.
/// </summary>
[DisallowMultipleComponent]
public sealed class Char008MarkIndicatorUI : MonoBehaviour
{
    public struct TargetEntry
    {
        public Transform Transform;
        public Collider Collider;
        public Health Health;
    }

    private sealed class BadgeView
    {
        public Transform Target;
        public Collider Collider;
        public Health Health;
        public RectTransform Root;
        public Image OuterDiamond;
        public TextMeshProUGUI Label;
        public float PunchTimer;
    }

    private const float PunchDuration = 0.16f;
    private const float ReticleSize = 38f;
    private static readonly Color MarkOrangeRed = new Color(1f, 0.353f, 0.165f, 0.96f);
    private static readonly Color MarkBacking = new Color(0.08f, 0.10f, 0.14f, 0.88f);
    private static readonly Color FlashYellow = new Color(1f, 0.92f, 0.45f, 1f);
    private static readonly Color PillBacking = new Color(0.08f, 0.11f, 0.16f, 0.86f);

    private readonly List<BadgeView> _badges = new List<BadgeView>(8);

    private RectTransform _uiRoot;
    private Canvas _parentCanvas;
    private RectTransform _canvasRect;
    private GameObject _ownedCanvasGo;
    private Camera _cameraOverride;

    private RectTransform _statusRoot;
    private TextMeshProUGUI _statusText;
    private Transform _statusTarget;
    private bool _statusVisible;

    public void SetCameraOverride(Camera cam) => _cameraOverride = cam;

    public void SyncMarks(IReadOnlyList<TargetEntry> targets, int[] remainingShotsPerIndex)
    {
        EnsureRoot();

        int count = targets != null ? targets.Count : 0;
        while (_badges.Count < count)
        {
            _badges.Add(CreateBadge(_badges.Count));
        }

        for (int i = 0; i < _badges.Count; i++)
        {
            BadgeView badge = _badges[i];
            if (i >= count)
            {
                badge.Target = null;
                if (badge.Root.gameObject.activeSelf) badge.Root.gameObject.SetActive(false);
                continue;
            }

            TargetEntry entry = targets[i];
            bool isNewTarget = badge.Target != entry.Transform;
            badge.Target = entry.Transform;
            badge.Collider = entry.Collider;
            badge.Health = entry.Health;

            int shots = remainingShotsPerIndex != null && i < remainingShotsPerIndex.Length
                ? Mathf.Max(0, remainingShotsPerIndex[i])
                : 1;

            badge.Label.text = shots > 1 ? $"{i + 1}\u00d7{shots}" : $"{i + 1}";
            badge.OuterDiamond.color = shots > 0 ? MarkOrangeRed : new Color(0.55f, 0.58f, 0.64f, 0.7f);
            if (!badge.Root.gameObject.activeSelf) badge.Root.gameObject.SetActive(true);
            if (isNewTarget) badge.PunchTimer = PunchDuration;
        }
    }

    public void FlashTarget(Transform target)
    {
        if (target == null) return;
        for (int i = 0; i < _badges.Count; i++)
        {
            if (_badges[i].Target == target)
            {
                _badges[i].PunchTimer = PunchDuration;
                _badges[i].OuterDiamond.color = FlashYellow;
                break;
            }
        }
    }

    public void SetStatus(Transform playerTransform, string text, bool visible)
    {
        _statusTarget = playerTransform;
        _statusVisible = visible && playerTransform != null && !string.IsNullOrEmpty(text);

        if (!_statusVisible)
        {
            if (_statusRoot != null && _statusRoot.gameObject.activeSelf)
                _statusRoot.gameObject.SetActive(false);
            return;
        }

        EnsureRoot();
        _statusText.text = text;
        if (!_statusRoot.gameObject.activeSelf)
            _statusRoot.gameObject.SetActive(true);
    }

    public void ClearAll()
    {
        _statusVisible = false;
        _statusTarget = null;

        for (int i = 0; i < _badges.Count; i++)
        {
            if (_badges[i].Root != null)
            {
                DestroySafe(_badges[i].Root.gameObject);
            }
        }
        _badges.Clear();

        if (_statusRoot != null)
        {
            DestroySafe(_statusRoot.gameObject);
            _statusRoot = null;
            _statusText = null;
        }

        if (_uiRoot != null)
        {
            DestroySafe(_uiRoot.gameObject);
            _uiRoot = null;
        }

        if (_ownedCanvasGo != null)
        {
            DestroySafe(_ownedCanvasGo);
            _ownedCanvasGo = null;
        }

        _parentCanvas = null;
        _canvasRect = null;
    }

    private void OnDisable() => ClearAll();
    private void OnDestroy() => ClearAll();

    private void LateUpdate()
    {
        UpdateVisualPositions(Time.deltaTime);
    }

    public void UpdateVisualPositions(float deltaTime)
    {
        if (_uiRoot == null) return;
        Camera cam = _cameraOverride != null ? _cameraOverride : Camera.main;
        if (cam == null) return;

        for (int i = 0; i < _badges.Count; i++)
        {
            BadgeView badge = _badges[i];
            if (badge.Target == null || !badge.Target.gameObject.activeInHierarchy
                || (badge.Health != null && (badge.Health.IsDead || badge.Health.CurrentHealth <= 0f)))
            {
                if (badge.Root.gameObject.activeSelf) badge.Root.gameObject.SetActive(false);
                continue;
            }

            Vector3 worldPos = badge.Collider != null
                ? badge.Collider.bounds.center
                : badge.Target.position + Vector3.up * 1.1f;

            if (!TryPlaceAtWorldPos(badge.Root, cam, worldPos)) continue;

            if (badge.PunchTimer > 0f)
            {
                badge.PunchTimer = Mathf.Max(0f, badge.PunchTimer - deltaTime);
                float t = badge.PunchTimer / PunchDuration;
                float scale = Mathf.Lerp(1f, 1.45f, t);
                badge.Root.localScale = new Vector3(scale, scale, 1f);
            }
            else if (badge.Root.localScale.x != 1f)
            {
                badge.Root.localScale = Vector3.one;
            }
        }

        if (_statusRoot != null)
        {
            if (_statusVisible && _statusTarget != null)
                TryPlaceAtWorldPos(_statusRoot, cam, _statusTarget.position + Vector3.up * 2.15f);
            else if (_statusRoot.gameObject.activeSelf)
                _statusRoot.gameObject.SetActive(false);
        }
    }

    private bool TryPlaceAtWorldPos(RectTransform rect, Camera cam, Vector3 worldPos)
    {
        Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
        if (screenPos.z <= 0.01f)
        {
            if (rect.gameObject.activeSelf) rect.gameObject.SetActive(false);
            return false;
        }

        if (!rect.gameObject.activeSelf) rect.gameObject.SetActive(true);

        if (_parentCanvas != null && _parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay && _canvasRect != null)
        {
            Camera uiCam = _parentCanvas.worldCamera != null ? _parentCanvas.worldCamera : cam;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, uiCam, out var localPt))
                rect.anchoredPosition = localPt;
        }
        else
        {
            rect.position = new Vector3(screenPos.x, screenPos.y, 0f);
        }
        return true;
    }

    private void EnsureRoot()
    {
        if (_uiRoot != null) return;

        Transform container = WorldUIContainer.Instance;
        if (container == null)
        {
            Canvas found = FindAnyObjectByType<Canvas>();
            if (found != null)
            {
                container = found.transform;
            }
            else
            {
                _ownedCanvasGo = new GameObject("Char008MarkCanvas");
                _ownedCanvasGo.hideFlags = HideFlags.DontSave;
                var canvas = _ownedCanvasGo.AddComponent<Canvas>();
                canvas.renderMode = _cameraOverride != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = _cameraOverride;
                canvas.sortingOrder = 50;
                _ownedCanvasGo.AddComponent<CanvasScaler>();
                container = _ownedCanvasGo.transform;
            }
        }

        _parentCanvas = container.GetComponentInParent<Canvas>();
        _canvasRect = _parentCanvas != null ? _parentCanvas.GetComponent<RectTransform>() : null;

        var rootGo = new GameObject("Char008_MarkIndicatorRoot", typeof(RectTransform));
        rootGo.hideFlags = HideFlags.DontSave;
        rootGo.transform.SetParent(container, false);
        _uiRoot = rootGo.GetComponent<RectTransform>();
        _uiRoot.anchorMin = Vector2.zero;
        _uiRoot.anchorMax = Vector2.one;
        _uiRoot.offsetMin = Vector2.zero;
        _uiRoot.offsetMax = Vector2.zero;

        CreateStatusPill();
    }

    private void CreateStatusPill()
    {
        var pillGo = new GameObject("StatusPill", typeof(RectTransform), typeof(Image));
        pillGo.transform.SetParent(_uiRoot, false);
        _statusRoot = pillGo.GetComponent<RectTransform>();
        _statusRoot.sizeDelta = new Vector2(148f, 30f);

        var bg = pillGo.GetComponent<Image>();
        bg.color = PillBacking;
        bg.raycastTarget = false;

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(_statusRoot, false);
        var txtRect = txtGo.GetComponent<RectTransform>();
        txtRect.anchorMin = Vector2.zero;
        txtRect.anchorMax = Vector2.one;
        txtRect.offsetMin = Vector2.zero;
        txtRect.offsetMax = Vector2.zero;

        _statusText = txtGo.GetComponent<TextMeshProUGUI>();
        _statusText.alignment = TextAlignmentOptions.Center;
        _statusText.fontSize = 15f;
        _statusText.fontStyle = FontStyles.Bold;
        _statusText.color = MarkOrangeRed;
        _statusText.raycastTarget = false;
        _statusRoot.gameObject.SetActive(false);
    }

    private BadgeView CreateBadge(int index)
    {
        var rootGo = new GameObject($"MarkBadge_{index}", typeof(RectTransform));
        rootGo.transform.SetParent(_uiRoot, false);
        var root = rootGo.GetComponent<RectTransform>();
        root.sizeDelta = new Vector2(48f, 48f);

        var outerGo = new GameObject("OuterDiamond", typeof(RectTransform), typeof(Image));
        outerGo.transform.SetParent(root, false);
        var outerRect = outerGo.GetComponent<RectTransform>();
        outerRect.sizeDelta = new Vector2(ReticleSize, ReticleSize);
        outerRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var outerImg = outerGo.GetComponent<Image>();
        outerImg.color = MarkOrangeRed;
        outerImg.raycastTarget = false;

        var innerGo = new GameObject("InnerDiamond", typeof(RectTransform), typeof(Image));
        innerGo.transform.SetParent(root, false);
        var innerRect = innerGo.GetComponent<RectTransform>();
        innerRect.sizeDelta = new Vector2(ReticleSize - 8f, ReticleSize - 8f);
        innerRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var innerImg = innerGo.GetComponent<Image>();
        innerImg.color = MarkBacking;
        innerImg.raycastTarget = false;

        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(root, false);
        var labelRect = labelGo.GetComponent<RectTransform>();
        labelRect.sizeDelta = new Vector2(68f, 30f);
        var label = labelGo.GetComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 16f;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.raycastTarget = false;

        rootGo.SetActive(false);
        return new BadgeView
        {
            Root = root,
            OuterDiamond = outerImg,
            Label = label
        };
    }

    private static void DestroySafe(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Destroy(go);
        else DestroyImmediate(go);
    }
}
