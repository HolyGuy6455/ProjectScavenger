using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Terrain-conforming procedural rectangular lane indicator rendered via depth projection
/// and protected by GroundIndicatorMaskFeature stencil masking.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class RectIndicator : MonoBehaviour
{
    [Header("Projection Volume")]
    [SerializeField] private float projectionHeight = 4.0f;
    [SerializeField] private float borderWidth = 0.055f;
    [SerializeField] private float chevronScrollSpeed = 1.6f;

    [Header("Colors")]
    [ColorUsage(true, true)]
    [SerializeField] private Color borderColor = new Color(1.85f, 0.22f, 0.14f, 0.96f);
    [SerializeField] private Color fillColor = new Color(1.0f, 0.18f, 0.12f, 0.24f);
    [SerializeField] private Color shadowBackingColor = new Color(0.02f, 0.05f, 0.09f, 0.76f);

    private const string ShaderResourcePath = "Shaders/RectIndicatorProjected";
    private const string ShaderName = "Custom/RectIndicatorProjected";

    private static readonly int WidthId = Shader.PropertyToID("_Width");
    private static readonly int LengthId = Shader.PropertyToID("_Length");
    private static readonly int BorderColorId = Shader.PropertyToID("_BorderColor");
    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int ShadowBackingColorId = Shader.PropertyToID("_ShadowBackingColor");
    private static readonly int BorderWidthId = Shader.PropertyToID("_BorderWidth");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int LaunchFlashId = Shader.PropertyToID("_LaunchFlash");
    private static readonly int ChevronPhaseId = Shader.PropertyToID("_ChevronPhase");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    private Mesh _cubeMesh;
    private Material _material;
    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _mpb;

    private bool _initialized;
    private bool _visible;
    private Vector3 _origin;
    private Vector3 _direction = Vector3.forward;
    private float _width = 2.4f;
    private float _length = 12f;
    private float _progress;
    private float _launchFlash;
    private float _alpha = 1f;
    private float _chevronPhase;

    private void Awake()
    {
        EnsureInitialized();
        if (_meshRenderer != null)
        {
            _meshRenderer.enabled = false;
        }
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        _meshRenderer = GetComponent<MeshRenderer>();
        _mpb = new MaterialPropertyBlock();

        _cubeMesh = BuildUnitCubeMesh();
        GetComponent<MeshFilter>().sharedMesh = _cubeMesh;

        ConfigureRenderer();
    }

    private void ConfigureRenderer()
    {
        _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _meshRenderer.receiveShadows = false;
        _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        _meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
        {
            return;
        }

        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null)
        {
            shader = Shader.Find(ShaderName);
        }

        if (shader != null)
        {
            _material = new Material(shader)
            {
                name = "RectIndicatorProjected_Instance"
            };
            _meshRenderer.sharedMaterial = _material;
        }
        else
        {
            Debug.LogWarning($"[RectIndicator] Projected shader '{ShaderName}' not found.");
        }
    }

    private void OnDestroy()
    {
        if (_cubeMesh != null)
        {
            if (Application.isPlaying) Destroy(_cubeMesh);
            else DestroyImmediate(_cubeMesh);
            _cubeMesh = null;
        }

        if (_material != null)
        {
            if (Application.isPlaying) Destroy(_material);
            else DestroyImmediate(_material);
            _material = null;
        }
    }

    private void LateUpdate()
    {
        if (!_visible) return;

        if (Time.deltaTime > 0f && Mathf.Abs(chevronScrollSpeed) > 1e-4f)
        {
            _chevronPhase = Mathf.Repeat(_chevronPhase + Time.deltaTime * chevronScrollSpeed, 1f);
        }

        ApplyVisualState();
    }

    public void SetColors(Color border, Color fill)
    {
        borderColor = border;
        fillColor = fill;
        if (_visible) PushMaterialProperties();
    }

    public void DrawLane(Vector3 origin, Vector3 direction, float width, float length, float progress, float launchFlash = 0f, float alpha = 1f)
    {
        Vector3 flatDir = new Vector3(direction.x, 0f, direction.z);
        if (flatDir.sqrMagnitude > 1e-6f)
        {
            _direction = flatDir.normalized;
        }

        _origin = origin;
        _width = Mathf.Max(0.2f, width);
        _length = Mathf.Max(0.5f, length);
        _progress = Mathf.Clamp01(progress);
        _launchFlash = Mathf.Clamp01(launchFlash);
        _alpha = Mathf.Clamp01(alpha);
        _visible = true;

        ApplyVisualState();
    }

    public void Hide()
    {
        _visible = false;
        _progress = 0f;
        _launchFlash = 0f;
        _alpha = 1f;

        if (_meshRenderer != null)
        {
            _meshRenderer.enabled = false;
        }
    }

    private void ApplyVisualState()
    {
        EnsureInitialized();
        if (_meshRenderer == null) return;

        if (!_visible || _width < 0.1f || _length < 0.1f || _alpha <= 0.001f)
        {
            _meshRenderer.enabled = false;
            return;
        }

        if (_material == null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            ConfigureRenderer();
            if (_material == null)
            {
                _meshRenderer.enabled = false;
                return;
            }
        }

        transform.position = _origin + _direction * (_length * 0.5f);
        transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
        transform.localScale = new Vector3(_width, Mathf.Max(0.5f, projectionHeight), _length);

        PushMaterialProperties();
        _meshRenderer.enabled = true;
    }

    private void PushMaterialProperties()
    {
        if (_mpb == null || _meshRenderer == null) return;

        _meshRenderer.GetPropertyBlock(_mpb);
        _mpb.SetFloat(WidthId, _width);
        _mpb.SetFloat(LengthId, _length);
        _mpb.SetColor(BorderColorId, borderColor);
        _mpb.SetColor(FillColorId, fillColor);
        _mpb.SetColor(ShadowBackingColorId, shadowBackingColor);
        _mpb.SetFloat(BorderWidthId, borderWidth);
        _mpb.SetFloat(ProgressId, _progress);
        _mpb.SetFloat(LaunchFlashId, _launchFlash);
        _mpb.SetFloat(ChevronPhaseId, _chevronPhase);
        _mpb.SetFloat(AlphaId, _alpha);
        _meshRenderer.SetPropertyBlock(_mpb);
    }

    private static Mesh BuildUnitCubeMesh()
    {
        Mesh mesh = new Mesh
        {
            name = "RectIndicatorUnitCube"
        };

        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f, -0.5f),
            new Vector3(-0.5f,  0.5f, -0.5f),
            new Vector3(-0.5f, -0.5f,  0.5f),
            new Vector3( 0.5f, -0.5f,  0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f),
            new Vector3(-0.5f,  0.5f,  0.5f)
        };

        mesh.triangles = new[]
        {
            0, 3, 2, 0, 2, 1,
            5, 6, 7, 5, 7, 4,
            4, 7, 3, 4, 3, 0,
            1, 2, 6, 1, 6, 5,
            3, 7, 6, 3, 6, 2,
            4, 0, 1, 4, 1, 5
        };

        mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
        return mesh;
    }
}
