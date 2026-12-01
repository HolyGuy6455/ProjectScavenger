using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Terrain-conforming procedural ground indicator (Sector & Circle) rendered via depth projection
/// and protected by GroundIndicatorMaskFeature stencil masking.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SectorIndicator : MonoBehaviour
{
    [Header("Projection Volume")]
    [SerializeField] private float projectionHeight = 4.0f;
    [SerializeField] private float innerRadius = 0.48f;
    [SerializeField] private float borderWidth = 0.028f;
    [SerializeField] private float rangeStep = 2.0f;
    [SerializeField] private float dashPeriod = 0.28f;
    [SerializeField, Range(0f, 0.35f)] private float acrylicDimAlpha = 0.10f;

    [Header("Colors")]
    [ColorUsage(true, true)]
    [SerializeField] private Color idleBorderColor = new Color(0.92f, 0.98f, 1.05f, 0.95f);
    [SerializeField] private Color idleFillColor = new Color(0.52f, 0.86f, 1.0f, 0.15f);
    [ColorUsage(true, true)]
    [SerializeField] private Color lockedBorderColor = new Color(1.60f, 0.64f, 0.14f, 0.96f);
    [ColorUsage(true, true)]
    [SerializeField] private Color lockedGlowColor = new Color(1.30f, 0.46f, 0.08f, 0.40f);
    [SerializeField] private Color lockedFillColor = new Color(1.0f, 0.58f, 0.18f, 0.19f);
    [SerializeField] private Color shadowBackingColor = new Color(0.02f, 0.05f, 0.09f, 0.76f);
    [ColorUsage(true, true)]
    [SerializeField] private Color targetLineColor = new Color(1.45f, 0.10f, 0.12f, 0.95f);

    [Header("Animation")]
    [SerializeField] private float lockTransitionSpeed = 12f;
    [SerializeField] private float targetAngleSmoothing = 22f;
    [SerializeField] private float launchFlashDecaySpeed = 5.5f;
    [SerializeField] private float dashFlowSpeed = 0.30f;

    private const string ShaderResourcePath = "Shaders/SectorIndicatorProjected";
    private const string ShaderName = "Custom/SectorIndicatorProjected";
    private const float MinVisibleRadius = 0.05f;
    private const float MinVisibleAngle = 0.1f;

    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int SectorAngleId = Shader.PropertyToID("_SectorAngle");
    private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
    private static readonly int LockBlendId = Shader.PropertyToID("_LockBlend");
    private static readonly int IdleBorderColorId = Shader.PropertyToID("_IdleBorderColor");
    private static readonly int IdleFillColorId = Shader.PropertyToID("_IdleFillColor");
    private static readonly int LockedBorderColorId = Shader.PropertyToID("_LockedBorderColor");
    private static readonly int LockedGlowColorId = Shader.PropertyToID("_LockedGlowColor");
    private static readonly int LockedFillColorId = Shader.PropertyToID("_LockedFillColor");
    private static readonly int ShadowBackingColorId = Shader.PropertyToID("_ShadowBackingColor");
    private static readonly int TargetLineColorId = Shader.PropertyToID("_TargetLineColor");
    private static readonly int TargetAngleRadId = Shader.PropertyToID("_TargetAngleRad");
    private static readonly int TargetDistanceId = Shader.PropertyToID("_TargetDistance");
    private static readonly int TargetLineAlphaId = Shader.PropertyToID("_TargetLineAlpha");
    private static readonly int BorderWidthId = Shader.PropertyToID("_BorderWidth");
    private static readonly int RangeStepId = Shader.PropertyToID("_RangeStep");
    private static readonly int DashPeriodId = Shader.PropertyToID("_DashPeriod");
    private static readonly int FireProgressId = Shader.PropertyToID("_FireProgress");
    private static readonly int LaunchFlashId = Shader.PropertyToID("_LaunchFlash");
    private static readonly int AcrylicDimId = Shader.PropertyToID("_AcrylicDim");
    private static readonly int DashPhaseId = Shader.PropertyToID("_DashPhase");

    private Mesh _cubeMesh;
    private Material _material;
    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _mpb;

    private bool _visible;
    private bool _isCircle;
    private float _radius;
    private float _angle;
    private Vector3 _direction = Vector3.forward;
    private Vector3 _circleWorldCenter;
    private Transform _lockedTarget;

    private float _lockBlend;
    private float _targetLineAlpha;
    private float _smoothedTargetAngleDeg;
    private float _targetDistance;
    private float _fireProgress = -1f;
    private float _fireDuration;
    private float _prevFireProgress = -1f;
    private float _launchFlash;
    private float _dashPhase;

    private bool _initialized;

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
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _meshRenderer = GetComponent<MeshRenderer>();
        _mpb = new MaterialPropertyBlock();

        _cubeMesh = BuildUnitCubeMesh();
        GetComponent<MeshFilter>().sharedMesh = _cubeMesh;

        ConfigureRenderer();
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
        ApplyVisualState(Time.deltaTime);
    }

    /// <summary>
    /// Draws a terrain-projected sector indicator oriented along <paramref name="direction"/>.
    /// </summary>
    public void DrawSector(float radius, float angle, Vector3 direction, Transform lockedTarget = null)
    {
        Vector3 flatDir = new Vector3(direction.x, 0f, direction.z);
        if (flatDir.sqrMagnitude > 1e-6f)
        {
            _direction = flatDir.normalized;
        }

        _isCircle = angle >= 359f;
        _radius = radius;
        _angle = Mathf.Clamp(angle, 0f, 360f);
        _lockedTarget = _isCircle ? null : lockedTarget;
        _fireProgress = -1f;
        _fireDuration = 0f;
        _prevFireProgress = -1f;
        _launchFlash = 0f;
        _visible = true;

        ApplyVisualState(0f);
    }

    /// <summary>
    /// Draws a terrain-projected circle indicator centered at the current transform position.
    /// </summary>
    public void DrawCircle(float radius)
    {
        DrawCircle(radius, transform.position);
    }

    /// <summary>
    /// Draws a terrain-projected circle indicator centered at <paramref name="worldCenter"/>.
    /// </summary>
    public void DrawCircle(float radius, Vector3 worldCenter)
    {
        DrawCircle(radius, worldCenter, -1f, 0f);
    }

    /// <summary>
    /// Draws a terrain-projected circle indicator centered at <paramref name="worldCenter"/>,
    /// optionally displaying a converging countdown ring when <paramref name="fireProgress"/> is in [0, 1].
    /// </summary>
    public void DrawCircle(float radius, Vector3 worldCenter, float fireProgress, float fireDuration = 0f)
    {
        float clampedProgress = fireProgress < 0f ? -1f : Mathf.Clamp01(fireProgress);

        if (Application.isPlaying && _visible && _isCircle && _prevFireProgress >= 0.75f)
        {
            bool wrappedToNextShot = clampedProgress >= 0f && clampedProgress < _prevFireProgress - 0.4f;
            bool finishedLastShot = clampedProgress < 0f;
            if (wrappedToNextShot || finishedLastShot)
            {
                _launchFlash = 1f;
            }
        }

        _isCircle = true;
        _radius = radius;
        _angle = 360f;
        _direction = Vector3.forward;
        _circleWorldCenter = worldCenter;
        _lockedTarget = null;
        _fireProgress = clampedProgress;
        _fireDuration = Mathf.Max(0f, fireDuration);
        _prevFireProgress = clampedProgress;
        _visible = true;

        ApplyVisualState(0f);
    }

    /// <summary>원형/부채꼴 전조 표시의 기본 테두리·채우기 색상을 설정합니다.</summary>
    public void SetCircleColors(Color borderColor, Color fillColor)
    {
        idleBorderColor = borderColor;
        idleFillColor = fillColor;
        if (_visible) PushMaterialProperties();
    }

    /// <summary>
    /// Hides the indicator and resets transient lock/target blends.
    /// </summary>
    public void Hide()
    {
        _visible = false;
        _lockedTarget = null;
        _lockBlend = 0f;
        _targetLineAlpha = 0f;
        _fireProgress = -1f;
        _fireDuration = 0f;
        _prevFireProgress = -1f;
        _launchFlash = 0f;

        if (_meshRenderer != null)
        {
            _meshRenderer.enabled = false;
        }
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
                name = "SectorIndicatorProjected_Instance"
            };
            _meshRenderer.sharedMaterial = _material;
        }
        else
        {
            Debug.LogWarning($"[SectorIndicator] Projected shader '{ShaderName}' not found.");
        }
    }

    private void ApplyVisualState(float deltaTime)
    {
        EnsureInitialized();
        if (_meshRenderer == null)
        {
            return;
        }

        if (!_visible || _radius < MinVisibleRadius || _angle <= MinVisibleAngle)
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

        UpdateProjectionTransform();
        UpdateTargetTracking(deltaTime);
        PushMaterialProperties();

        _meshRenderer.enabled = true;
    }

    private void UpdateProjectionTransform()
    {
        if (_isCircle)
        {
            transform.position = _circleWorldCenter;
            transform.rotation = Quaternion.identity;
        }
        else
        {
            transform.localPosition = Vector3.zero;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
        }

        float diameter = _radius * 2f;
        transform.localScale = new Vector3(diameter, Mathf.Max(0.5f, projectionHeight), diameter);
    }

    private void UpdateTargetTracking(float deltaTime)
    {
        bool hasValidTarget = !_isCircle && _lockedTarget != null && _lockedTarget.gameObject.activeInHierarchy;
        float targetBlendGoal = hasValidTarget ? 1f : 0f;

        if (deltaTime > 0f)
        {
            float blendStep = deltaTime * lockTransitionSpeed;
            _lockBlend = Mathf.MoveTowards(_lockBlend, targetBlendGoal, blendStep);
            _targetLineAlpha = Mathf.MoveTowards(_targetLineAlpha, targetBlendGoal, blendStep * 1.25f);

            if (_launchFlash > 0f)
            {
                _launchFlash = Mathf.MoveTowards(_launchFlash, 0f, deltaTime * launchFlashDecaySpeed);
            }

            if (_isCircle && _fireProgress >= 0f && _fireDuration > 0.0001f)
            {
                _fireProgress = Mathf.Clamp01(_fireProgress + deltaTime / _fireDuration);
                _prevFireProgress = Mathf.Max(_prevFireProgress, _fireProgress);
            }

            if (Mathf.Abs(dashFlowSpeed) > 1e-4f && dashPeriod > 0.01f)
            {
                _dashPhase = Mathf.Repeat(_dashPhase + (deltaTime * dashFlowSpeed) / dashPeriod, 1f);
            }
        }

        if (!hasValidTarget)
        {
            return;
        }

        Vector3 toTarget = _lockedTarget.position - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        if (dist <= 1e-4f)
        {
            return;
        }

        _targetDistance = dist;
        Vector3 localDir = Quaternion.Inverse(Quaternion.LookRotation(_direction, Vector3.up)) * toTarget;
        float desiredAngleDeg = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;

        if (_targetLineAlpha <= 0.05f || deltaTime <= 0f)
        {
            _smoothedTargetAngleDeg = desiredAngleDeg;
        }
        else
        {
            float t = 1f - Mathf.Exp(-targetAngleSmoothing * deltaTime);
            _smoothedTargetAngleDeg = Mathf.LerpAngle(_smoothedTargetAngleDeg, desiredAngleDeg, t);
        }
    }

    private void PushMaterialProperties()
    {
        if (_mpb == null)
        {
            return;
        }

        _meshRenderer.GetPropertyBlock(_mpb);
        _mpb.SetFloat(RadiusId, _radius);
        _mpb.SetFloat(SectorAngleId, _isCircle ? 360f : _angle);
        _mpb.SetFloat(InnerRadiusId, innerRadius);
        _mpb.SetFloat(LockBlendId, _lockBlend);
        _mpb.SetColor(IdleBorderColorId, idleBorderColor);
        _mpb.SetColor(IdleFillColorId, idleFillColor);
        _mpb.SetColor(LockedBorderColorId, lockedBorderColor);
        _mpb.SetColor(LockedGlowColorId, lockedGlowColor);
        _mpb.SetColor(LockedFillColorId, lockedFillColor);
        _mpb.SetColor(ShadowBackingColorId, shadowBackingColor);
        _mpb.SetColor(TargetLineColorId, targetLineColor);
        _mpb.SetFloat(TargetAngleRadId, _smoothedTargetAngleDeg * Mathf.Deg2Rad);
        _mpb.SetFloat(TargetDistanceId, _targetDistance);
        _mpb.SetFloat(TargetLineAlphaId, _targetLineAlpha);
        _mpb.SetFloat(BorderWidthId, borderWidth);
        _mpb.SetFloat(RangeStepId, rangeStep);
        _mpb.SetFloat(DashPeriodId, dashPeriod);
        _mpb.SetFloat(AcrylicDimId, acrylicDimAlpha);
        _mpb.SetFloat(DashPhaseId, _dashPhase);
        _mpb.SetFloat(FireProgressId, _isCircle ? _fireProgress : -1f);
        _mpb.SetFloat(LaunchFlashId, _isCircle ? _launchFlash : 0f);
        _meshRenderer.SetPropertyBlock(_mpb);
    }

    private static Mesh BuildUnitCubeMesh()
    {
        Mesh mesh = new Mesh
        {
            name = "SectorIndicatorUnitCube"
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
            0, 3, 2, 0, 2, 1, // -Z
            5, 6, 7, 5, 7, 4, // +Z
            4, 7, 3, 4, 3, 0, // -X
            1, 2, 6, 1, 6, 5, // +X
            3, 7, 6, 3, 6, 2, // +Y
            4, 0, 1, 4, 1, 5  // -Y
        };

        mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
        return mesh;
    }
}
