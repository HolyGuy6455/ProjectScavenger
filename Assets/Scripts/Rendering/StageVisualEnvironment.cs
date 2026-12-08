using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Applies per-stage visual environment settings (skybox, ambient, fog, drifting cloud shadows,
/// ink outlines, and sunlit/shadow palette uniforms), including when stages load additively.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class StageVisualEnvironment : MonoBehaviour
{
    private static readonly int InkOutlineEnabledId = Shader.PropertyToID("_ScavengerInkOutlineEnabled");
    private static readonly int GlobalOverrideEnabledId = Shader.PropertyToID("_ScavengerGlobalOverrideEnabled");
    private static readonly int SunTintId = Shader.PropertyToID("_ScavengerSunTint");
    private static readonly int ShadowTintId = Shader.PropertyToID("_ScavengerShadowTint");
    private static readonly int CloudParamsId = Shader.PropertyToID("_ScavengerCloudParams");
    private static readonly int CloudAnimId = Shader.PropertyToID("_ScavengerCloudAnim");
    private static readonly int CloudStrengthId = Shader.PropertyToID("_ScavengerCloudStrength");
    private static readonly int IndoorModeId = Shader.PropertyToID("_ScavengerIndoorMode");

    private static StageVisualEnvironment s_ActiveInstance;

    public static bool IsIndoorLightingEnabled => s_ActiveInstance != null && s_ActiveInstance.enableIndoorLighting;
    public static bool IsPlayerFlashlightEnabled => s_ActiveInstance != null && s_ActiveInstance.enablePlayerFlashlight;
    public static event System.Action OnEnvironmentChanged;

    private static bool IsHeadless => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

    [Header("Ink Outline")]
    [SerializeField] private bool enableInkOutline = true;

    [Header("Indoor Mode")]
    [SerializeField] private bool enableIndoorLighting = false;
    [SerializeField] private bool enablePlayerFlashlight = false;

    [Header("Procedural Cloud Shadows")]
    [SerializeField] private bool enableCloudShadows = true;
    [SerializeField] private bool animateClouds = true;
    [SerializeField] private bool animateInEditMode = false;
    [SerializeField, Range(5f, 80f)] private float cloudScale = 10.5f;
    [SerializeField, Range(0.20f, 0.80f)] private float cloudCoverage = 0.536f;
    [SerializeField, Range(0.02f, 0.45f)] private float cloudSoftness = 0.281f;
    [SerializeField, Range(0.0f, 1.0f)] private float cloudStrength = 1.0f;
    [SerializeField] private Vector2 cloudWindSpeed = new Vector2(0.91f, 0.40f);
    [SerializeField] private Vector2 cloudPhaseOffset = new Vector2(3.95f, 2.25f);

    [Header("Sunlight & Shadow Tints")]
    [SerializeField] private Color sunlitTint = new Color(1.07f, 1.03f, 0.92f, 1f);
    [SerializeField] private Color shadowTint = new Color(0.2735849f, 0.24610986f, 0.2026077f, 1f);

    [Header("Scene RenderSettings")]
    [SerializeField] private bool applyRenderSettings = true;
    [SerializeField] private Material skyboxMaterial;
    [SerializeField] private Color ambientSkyColor = new Color(0.68f, 0.76f, 0.88f, 1f);
    [SerializeField] private Color ambientEquatorColor = new Color(0.82f, 0.84f, 0.88f, 1f);
    [SerializeField] private Color ambientGroundColor = new Color(0.52f, 0.54f, 0.58f, 1f);
    [SerializeField] private bool enableFog = true;
    [SerializeField] private Color fogColor = new Color(0.89f, 0.93f, 0.96f, 1f);
    [SerializeField] private float fogStartDistance = 55f;
    [SerializeField] private float fogEndDistance = 165f;

    private void OnEnable()
    {
        if (IsHeadless)
        {
            enabled = false;
            return;
        }

        s_ActiveInstance = this;
        ApplyEnvironment();
        ApplyShaderGlobals();
        OnEnvironmentChanged?.Invoke();
    }

    private void OnValidate()
    {
        if (IsHeadless || !isActiveAndEnabled)
            return;

        ApplyEnvironment();
        ApplyShaderGlobals();
        OnEnvironmentChanged?.Invoke();
    }

    private void Update()
    {
        if (IsHeadless)
            return;

        ApplyShaderGlobals();
    }

    private void OnDisable()
    {
        if (IsHeadless)
            return;

        if (s_ActiveInstance == this)
        {
            s_ActiveInstance = null;
            Shader.SetGlobalFloat(InkOutlineEnabledId, 0f);
            Shader.SetGlobalFloat(GlobalOverrideEnabledId, 0f);
            Shader.SetGlobalFloat(IndoorModeId, 0f);
            Shader.SetGlobalVector(CloudParamsId, Vector4.zero);
            OnEnvironmentChanged?.Invoke();
        }
    }

    public void ApplyEnvironment()
    {
        if (IsHeadless || !applyRenderSettings)
            return;

        if (skyboxMaterial != null)
            RenderSettings.skybox = skyboxMaterial;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSkyColor;
        RenderSettings.ambientEquatorColor = ambientEquatorColor;
        RenderSettings.ambientGroundColor = ambientGroundColor;
        RenderSettings.fog = enableFog;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogStartDistance = fogStartDistance;
        RenderSettings.fogEndDistance = fogEndDistance;
    }

    public void ApplyShaderGlobals()
    {
        if (IsHeadless)
            return;

        Shader.SetGlobalFloat(InkOutlineEnabledId, enableInkOutline ? 1f : 0f);
        Shader.SetGlobalFloat(GlobalOverrideEnabledId, 1f);
        Shader.SetGlobalFloat(IndoorModeId, enableIndoorLighting ? 1f : 0f);
        Shader.SetGlobalColor(SunTintId, sunlitTint);
        Shader.SetGlobalColor(ShadowTintId, shadowTint);
        Shader.SetGlobalVector(CloudParamsId, new Vector4(
            enableCloudShadows ? 1f : 0f,
            cloudScale,
            cloudCoverage,
            cloudSoftness));

        float animTime = 0f;
        if (animateClouds && (Application.isPlaying || animateInEditMode))
        {
            animTime = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
        }

        Vector2 phase = cloudPhaseOffset + cloudWindSpeed * (animTime * 0.04f);
        Shader.SetGlobalVector(CloudAnimId, new Vector4(cloudWindSpeed.x, cloudWindSpeed.y, phase.x, phase.y));
        Shader.SetGlobalFloat(CloudStrengthId, cloudStrength);
    }
}
