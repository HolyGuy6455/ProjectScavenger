using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 소나의 '노이즈 캔슬링' 활성화 중 로컬 오너 화면에 적 시야 부채꼴과
/// 발걸음 소음 반경 링·발바닥 접촉 파동을 렌더링합니다.
/// </summary>
[DisallowMultipleComponent]
public sealed class Char008TacticalVisionOverlay : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/TacticalOverlayGround";
    private const string ShaderName = "Custom/TacticalOverlayGround";
    private const float BrainRefreshInterval = 0.25f;
    private const float GroundYOffset = 0.05f;
    private const float VisionEyeHeight = 1.0f;
    private const float FadeInDuration = 0.18f;
    private const float FadeOutDuration = 0.35f;
    private const float RangeEdgeFadeMeters = 3f;
    private const float RippleDuration = 0.42f;
    private const float MinRippleStartRadius = 0.15f;
    private const int RipplePoolCapacity = 4;

    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
    private static readonly int EdgeWidthId = Shader.PropertyToID("_EdgeWidth");
    private static readonly int HalfAngleRadId = Shader.PropertyToID("_HalfAngleRad");
    private static readonly int ModeId = Shader.PropertyToID("_Mode");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    private static readonly Color UnawareFill = new Color(0.45f, 0.95f, 0.45f, 0.16f);
    private static readonly Color UnawareEdge = new Color(0.58f, 1.0f, 0.52f, 0.72f);
    private static readonly Color SuspiciousFill = new Color(1.0f, 0.62f, 0.14f, 0.22f);
    private static readonly Color SuspiciousEdge = new Color(1.0f, 0.72f, 0.22f, 0.85f);
    private static readonly Color SpottedFill = new Color(1.0f, 0.18f, 0.18f, 0.28f);
    private static readonly Color SpottedEdge = new Color(1.0f, 0.28f, 0.28f, 0.94f);

    private static readonly Color FootstepFill = new Color(0.28f, 0.85f, 0.95f, 0.07f);
    private static readonly Color FootstepEdge = new Color(0.38f, 0.92f, 1.0f, 0.55f);
    private static readonly Color RippleEdge = new Color(0.50f, 0.96f, 1.0f, 0.85f);

    private sealed class ConeSlot
    {
        public GameObject GameObject;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Mesh Mesh;
    }

    private sealed class RippleSlot
    {
        public GameObject GameObject;
        public MeshRenderer Renderer;
        public Vector3 Origin;
        public float TargetRadius;
        public float Elapsed;
        public bool Active;
    }

    private readonly List<ConeSlot> _conePool = new List<ConeSlot>(8);
    private readonly List<Vector3> _verts = new List<Vector3>(64);
    private readonly List<Vector2> _uvs = new List<Vector2>(64);
    private readonly List<int> _tris = new List<int>(192);
    private readonly RippleSlot[] _ripplePool = new RippleSlot[RipplePoolCapacity];

    private Transform _playerTransform;
    private CharacterFootstepSound _footstepSound;
    private float _detectRange;
    private float _duration;
    private float _elapsed;
    private bool _active;
    private float _nextBrainRefresh;
    private AIBrain[] _cachedBrains = System.Array.Empty<AIBrain>();
    private int _nextRippleIndex;

    private GameObject _overlayRoot;
    private Material _material;
    private MaterialPropertyBlock _mpb;
    private Mesh _unitQuadMesh;
    private GameObject _footstepRingObj;
    private MeshRenderer _footstepRingRenderer;
    private int _ignoreRaycastLayer;

    public bool IsOverlayActive => _active;

    public void Activate(Transform playerTransform, CharacterFootstepSound footstepSound, float detectRange, float duration)
    {
        if (playerTransform == null || duration <= 0f)
        {
            Deactivate();
            return;
        }

        EnsureResources();
        BindFootstepEvent(footstepSound);

        _playerTransform = playerTransform;
        _detectRange = Mathf.Max(0.1f, detectRange);
        _duration = duration;
        _elapsed = 0f;
        _active = true;
        _nextBrainRefresh = 0f;
        RefreshBrains();
    }

    public void Deactivate()
    {
        _active = false;
        UnbindFootstepEvent();
        _playerTransform = null;
        HideAllVisuals();
    }

    private void OnDisable()
    {
        Deactivate();
    }

    private void OnDestroy()
    {
        UnbindFootstepEvent();
        for (int i = 0; i < _conePool.Count; i++)
        {
            if (_conePool[i].Mesh != null)
            {
                if (Application.isPlaying) Destroy(_conePool[i].Mesh);
                else DestroyImmediate(_conePool[i].Mesh);
            }
        }
        _conePool.Clear();

        if (_unitQuadMesh != null)
        {
            if (Application.isPlaying) Destroy(_unitQuadMesh);
            else DestroyImmediate(_unitQuadMesh);
            _unitQuadMesh = null;
        }

        if (_material != null)
        {
            if (Application.isPlaying) Destroy(_material);
            else DestroyImmediate(_material);
            _material = null;
        }

        if (_overlayRoot != null)
        {
            if (Application.isPlaying) Destroy(_overlayRoot);
            else DestroyImmediate(_overlayRoot);
            _overlayRoot = null;
        }
    }

    private void LateUpdate()
    {
        if (!_active) return;

        if (_playerTransform == null)
        {
            Deactivate();
            return;
        }

        _elapsed += Time.deltaTime;
        if (_elapsed >= _duration)
        {
            Deactivate();
            return;
        }

        float remaining = _duration - _elapsed;
        float fadeIn = Mathf.Clamp01(_elapsed / FadeInDuration);
        float fadeOut = Mathf.Clamp01(remaining / FadeOutDuration);
        float masterAlpha = Mathf.Min(fadeIn, fadeOut);

        if (Time.unscaledTime >= _nextBrainRefresh)
        {
            RefreshBrains();
        }

        UpdateEnemyVisionCones(masterAlpha);
        UpdateFootstepRing(masterAlpha);
        UpdateRipples(Time.deltaTime, masterAlpha);
    }

    private void BindFootstepEvent(CharacterFootstepSound footstepSound)
    {
        if (_footstepSound == footstepSound) return;
        UnbindFootstepEvent();
        _footstepSound = footstepSound;
        if (_footstepSound != null)
        {
            _footstepSound.FootstepEmitted += HandleFootstepEmitted;
        }
    }

    private void UnbindFootstepEvent()
    {
        if (_footstepSound != null)
        {
            _footstepSound.FootstepEmitted -= HandleFootstepEmitted;
            _footstepSound = null;
        }
    }

    private void HandleFootstepEmitted(Vector3 worldPos, float radius)
    {
        if (!_active || radius <= 0f) return;
        EnsureResources();

        RippleSlot slot = _ripplePool[_nextRippleIndex];
        _nextRippleIndex = (_nextRippleIndex + 1) % RipplePoolCapacity;

        slot.Origin = new Vector3(worldPos.x, worldPos.y + GroundYOffset, worldPos.z);
        slot.TargetRadius = radius;
        slot.Elapsed = 0f;
        slot.Active = true;
        slot.GameObject.SetActive(true);
    }

    private void RefreshBrains()
    {
        _nextBrainRefresh = Time.unscaledTime + BrainRefreshInterval;
        _cachedBrains = FindObjectsByType<AIBrain>(FindObjectsSortMode.None);
    }

    private void UpdateEnemyVisionCones(float masterAlpha)
    {
        Vector3 playerPos = _playerTransform.position;
        float rangeSqr = _detectRange * _detectRange;
        int usedCones = 0;

        for (int i = 0; i < _cachedBrains.Length; i++)
        {
            AIBrain brain = _cachedBrains[i];
            if (brain == null || !brain.isActiveAndEnabled) continue;

            var health = brain.GetComponent<Health>();
            if (health != null && health.IsDead) continue;

            if (!brain.TryGetVisionProfile(out float maxDistance, out float fov, out LayerMask obstacleLayer, out string targetTag))
                continue;

            if (maxDistance <= 0f || fov <= 0f) continue;

            Vector3 enemyPos = brain.transform.position;
            float dx = enemyPos.x - playerPos.x;
            float dz = enemyPos.z - playerPos.z;
            float distSqr = dx * dx + dz * dz;
            if (distSqr > rangeSqr) continue;

            float rangeFade = Mathf.Clamp01((_detectRange - Mathf.Sqrt(distSqr)) / RangeEdgeFadeMeters);
            ConeSlot slot = GetOrCreateConeSlot(usedCones++);
            UpdateConeMeshAndMaterial(slot, brain, maxDistance, fov, obstacleLayer, targetTag, masterAlpha * rangeFade);
        }

        for (int i = usedCones; i < _conePool.Count; i++)
        {
            if (_conePool[i].GameObject.activeSelf)
                _conePool[i].GameObject.SetActive(false);
        }
    }

    private void UpdateConeMeshAndMaterial(
        ConeSlot slot,
        AIBrain brain,
        float maxDistance,
        float fieldOfView,
        LayerMask obstacleLayer,
        string targetTag,
        float masterAlpha)
    {
        int segments = Mathf.Clamp(Mathf.CeilToInt(fieldOfView / 4f), 12, 48);
        float halfFovDeg = Mathf.Clamp(fieldOfView, 0f, 360f) * 0.5f;
        float halfFovRad = halfFovDeg * Mathf.Deg2Rad;

        Transform enemyTr = brain.transform;
        Vector3 enemyPos = enemyTr.position;
        Vector3 forward = Vector3.ProjectOnPlane(enemyTr.forward, Vector3.up);
        if (forward.sqrMagnitude <= 0.000001f) forward = Vector3.forward;
        else forward.Normalize();

        Vector3 eyeOrigin = enemyPos + Vector3.up * VisionEyeHeight;

        _verts.Clear();
        _uvs.Clear();
        _tris.Clear();

        _verts.Add(Vector3.zero);
        _uvs.Add(Vector2.zero);

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float angleDeg = Mathf.Lerp(-halfFovDeg, halfFovDeg, t);
            Quaternion localRot = Quaternion.AngleAxis(angleDeg, Vector3.up);
            Vector3 worldDir = localRot * forward;

            float dist = BTActFindTarget_LineOfSight.SampleVisionRayDistance(
                enemyTr, eyeOrigin, worldDir, maxDistance, obstacleLayer, targetTag);

            Vector3 localPoint = (localRot * Vector3.forward) * dist;
            _verts.Add(localPoint);
            _uvs.Add(new Vector2(1f, dist));
        }

        for (int i = 1; i <= segments; i++)
        {
            _tris.Add(0);
            _tris.Add(i);
            _tris.Add(i + 1);
        }

        slot.Mesh.Clear();
        slot.Mesh.SetVertices(_verts);
        slot.Mesh.SetUVs(0, _uvs);
        slot.Mesh.SetTriangles(_tris, 0);
        slot.Mesh.RecalculateBounds();

        slot.GameObject.transform.position = new Vector3(enemyPos.x, enemyPos.y + GroundYOffset, enemyPos.z);
        slot.GameObject.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        if (!slot.GameObject.activeSelf) slot.GameObject.SetActive(true);

        SelectConeColors(brain.AwarenessState, out Color fill, out Color edge);
        _mpb.Clear();
        _mpb.SetColor(FillColorId, fill);
        _mpb.SetColor(EdgeColorId, edge);
        _mpb.SetFloat(EdgeWidthId, 0.12f);
        _mpb.SetFloat(HalfAngleRadId, halfFovRad);
        _mpb.SetFloat(ModeId, 0f);
        _mpb.SetFloat(AlphaId, masterAlpha);
        slot.Renderer.SetPropertyBlock(_mpb);
    }

    private static void SelectConeColors(AIAwarenessState state, out Color fill, out Color edge)
    {
        switch (state)
        {
            case AIAwarenessState.Spotted:
                fill = SpottedFill;
                edge = SpottedEdge;
                break;
            case AIAwarenessState.Suspicious:
                fill = SuspiciousFill;
                edge = SuspiciousEdge;
                break;
            default:
                fill = UnawareFill;
                edge = UnawareEdge;
                break;
        }
    }

    private void UpdateFootstepRing(float masterAlpha)
    {
        if (_footstepRingObj == null || _footstepRingRenderer == null) return;

        float radius = _footstepSound != null ? _footstepSound.EffectiveAiNoiseRadius : 0f;
        if (radius <= 0.05f)
        {
            if (_footstepRingObj.activeSelf) _footstepRingObj.SetActive(false);
            return;
        }

        Vector3 p = _playerTransform.position;
        _footstepRingObj.transform.position = new Vector3(p.x, p.y + GroundYOffset, p.z);
        _footstepRingObj.transform.localScale = new Vector3(radius, 1f, radius);
        if (!_footstepRingObj.activeSelf) _footstepRingObj.SetActive(true);

        _mpb.Clear();
        _mpb.SetColor(FillColorId, FootstepFill);
        _mpb.SetColor(EdgeColorId, FootstepEdge);
        _mpb.SetFloat(EdgeWidthId, Mathf.Clamp(0.10f / radius, 0.02f, 0.25f));
        _mpb.SetFloat(ModeId, 1f);
        _mpb.SetFloat(AlphaId, masterAlpha);
        _footstepRingRenderer.SetPropertyBlock(_mpb);
    }

    private void UpdateRipples(float deltaTime, float masterAlpha)
    {
        for (int i = 0; i < _ripplePool.Length; i++)
        {
            RippleSlot slot = _ripplePool[i];
            if (slot == null || !slot.Active) continue;

            slot.Elapsed += deltaTime;
            if (slot.Elapsed >= RippleDuration)
            {
                slot.Active = false;
                slot.GameObject.SetActive(false);
                continue;
            }

            float progress = slot.Elapsed / RippleDuration;
            float eased = 1f - (1f - progress) * (1f - progress);
            float currentRadius = Mathf.Lerp(MinRippleStartRadius, slot.TargetRadius, eased);
            float rippleAlpha = (1f - progress) * masterAlpha;

            slot.GameObject.transform.position = slot.Origin;
            slot.GameObject.transform.localScale = new Vector3(currentRadius, 1f, currentRadius);

            _mpb.Clear();
            _mpb.SetColor(FillColorId, Color.clear);
            _mpb.SetColor(EdgeColorId, RippleEdge);
            _mpb.SetFloat(EdgeWidthId, 0.14f);
            _mpb.SetFloat(ModeId, 2f);
            _mpb.SetFloat(AlphaId, rippleAlpha);
            slot.Renderer.SetPropertyBlock(_mpb);
        }
    }

    private void HideAllVisuals()
    {
        for (int i = 0; i < _conePool.Count; i++)
        {
            if (_conePool[i].GameObject != null)
                _conePool[i].GameObject.SetActive(false);
        }
        if (_footstepRingObj != null) _footstepRingObj.SetActive(false);
        for (int i = 0; i < _ripplePool.Length; i++)
        {
            if (_ripplePool[i] != null)
            {
                _ripplePool[i].Active = false;
                if (_ripplePool[i].GameObject != null)
                    _ripplePool[i].GameObject.SetActive(false);
            }
        }
    }

    private void EnsureResources()
    {
        if (_overlayRoot != null && _material != null) return;

        _ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
        if (_ignoreRaycastLayer < 0) _ignoreRaycastLayer = 2;

        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        if (_material == null)
        {
            Shader shader = Resources.Load<Shader>(ShaderResourcePath) ?? Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Char008TacticalVisionOverlay] Missing shader {ShaderName}.", this);
                return;
            }
            _material = new Material(shader)
            {
                name = "Char008_TacticalOverlay_Mat",
                hideFlags = HideFlags.DontSave
            };
        }

        if (_unitQuadMesh == null)
        {
            _unitQuadMesh = BuildUnitQuadMesh();
        }

        if (_overlayRoot == null)
        {
            _overlayRoot = new GameObject("Char008_TacticalOverlayRoot");
            _overlayRoot.layer = _ignoreRaycastLayer;
            _overlayRoot.hideFlags = HideFlags.DontSave;
        }

        if (_footstepRingObj == null)
        {
            _footstepRingObj = CreateQuadObject("FootstepRadiusRing", out _footstepRingRenderer);
            _footstepRingObj.SetActive(false);
        }

        for (int i = 0; i < _ripplePool.Length; i++)
        {
            if (_ripplePool[i] != null) continue;
            var obj = CreateQuadObject($"FootstepRipple_{i}", out var r);
            obj.SetActive(false);
            _ripplePool[i] = new RippleSlot
            {
                GameObject = obj,
                Renderer = r
            };
        }
    }

    private ConeSlot GetOrCreateConeSlot(int index)
    {
        while (_conePool.Count <= index)
        {
            var go = new GameObject($"EnemyVisionCone_{_conePool.Count}");
            go.transform.SetParent(_overlayRoot.transform, false);
            go.layer = _ignoreRaycastLayer;
            go.hideFlags = HideFlags.DontSave;

            var filter = go.AddComponent<MeshFilter>();
            var mesh = new Mesh { name = go.name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;

            var r = ConfigureRenderer(go);
            go.SetActive(false);
            _conePool.Add(new ConeSlot
            {
                GameObject = go,
                Filter = filter,
                Renderer = r,
                Mesh = mesh
            });
        }
        return _conePool[index];
    }

    private GameObject CreateQuadObject(string objName, out MeshRenderer meshRenderer)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(_overlayRoot.transform, false);
        go.layer = _ignoreRaycastLayer;
        go.hideFlags = HideFlags.DontSave;

        var filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = _unitQuadMesh;
        meshRenderer = ConfigureRenderer(go);
        return go;
    }

    private MeshRenderer ConfigureRenderer(GameObject go)
    {
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = _material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        r.allowOcclusionWhenDynamic = false;
        return r;
    }

    private static Mesh BuildUnitQuadMesh()
    {
        var mesh = new Mesh
        {
            name = "TacticalUnitQuad",
            hideFlags = HideFlags.DontSave
        };
        mesh.vertices = new[]
        {
            new Vector3(-1f, 0f, -1f),
            new Vector3(-1f, 0f,  1f),
            new Vector3( 1f, 0f,  1f),
            new Vector3( 1f, 0f, -1f)
        };
        mesh.uv = new[]
        {
            new Vector2(-1f, -1f),
            new Vector2(-1f,  1f),
            new Vector2( 1f,  1f),
            new Vector2( 1f, -1f)
        };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        return mesh;
    }
}
