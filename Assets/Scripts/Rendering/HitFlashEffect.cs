using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders a brief rim-emphasized overlay flash when an enemy or destructible object takes damage.
/// Stays disabled when idle to incur zero per-frame overhead.
/// </summary>
[DisallowMultipleComponent]
public sealed class HitFlashEffect : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/HitFlashOverlay";
    private const string ShaderName = "Hidden/ProjectScavenger/HitFlashOverlay";

    private static readonly int IntensityId = Shader.PropertyToID("_HitFlashIntensity");
    private static readonly int RimColorId = Shader.PropertyToID("_HitFlashRimColor");
    private static readonly int WarmColorId = Shader.PropertyToID("_HitFlashWarmColor");
    private static readonly int BodyColorId = Shader.PropertyToID("_HitFlashBodyColor");
    private static readonly int RimPowerId = Shader.PropertyToID("_HitFlashRimPower");
    private static readonly int DirWsId = Shader.PropertyToID("_HitFlashDirWS");

    private static readonly List<HitFlashEffect> s_ActiveEffects = new List<HitFlashEffect>(16);
    private static readonly List<Renderer> s_TempRenderers = new List<Renderer>(16);
    private static Shader s_CachedShader;

    public static int ActiveCount => s_ActiveEffects.Count;

    [Header("Timing")]
    [SerializeField] private float _duration = 0.12f;
    [SerializeField] private float _decayPower = 1.8f;

    [Header("Colors")]
    [SerializeField, ColorUsage(false, true)] private Color _peakRimColor = new Color(1.75f, 1.42f, 0.95f, 1f);
    [SerializeField, ColorUsage(false, true)] private Color _tailWarmColor = new Color(1.50f, 0.68f, 0.22f, 1f);
    [SerializeField] private Color _bodyLiftColor = new Color(1.0f, 0.92f, 0.80f, 0.22f);
    [SerializeField] private float _rimPower = 2.2f;

    [Header("Target Renderers (Optional)")]
    [Tooltip("지정하면 자식 전체 대신 이 렌더러들만 플래시합니다. 약점 전용 플래시에 사용합니다.")]
    [SerializeField] private Renderer[] _explicitRenderers;

    private struct RendererEntry
    {
        public Renderer Renderer;
        public int SubmeshCount;
    }

    private readonly List<RendererEntry> _renderers = new List<RendererEntry>(8);
    private Health _health;
    private Material _flashMaterial;
    private Vector3 _hitDirWs;
    private float _elapsed;
    private float _currentIntensity;
    private bool _isPreview;
    private bool _suppressOnWeakPointHit;

    /// <summary>
    /// Attaches and initializes a HitFlashEffect for eligible targets (enemies and destructible objects).
    /// </summary>
    public static HitFlashEffect EnsureForHealth(Health health)
    {
        if (health == null || !IsEligibleTarget(health))
            return null;

        HitFlashEffect effect = health.GetComponent<HitFlashEffect>();
        if (effect == null)
            effect = health.gameObject.AddComponent<HitFlashEffect>();

        return effect;
    }

    /// <summary>
    /// Draws all currently flashing entities into the URP raster command buffer.
    /// </summary>
    public static void RenderActiveEffects(RasterCommandBuffer cmd)
    {
        for (int i = s_ActiveEffects.Count - 1; i >= 0; i--)
        {
            HitFlashEffect effect = s_ActiveEffects[i];
            if (effect == null)
            {
                s_ActiveEffects.RemoveAt(i);
                continue;
            }

            if (!effect.gameObject.activeInHierarchy || (!effect.enabled && !effect._isPreview))
                continue;

            effect.DrawToCommandBuffer(cmd);
        }
    }

    private static bool IsEligibleTarget(Health health)
    {
        if (health.GetComponent<PlayerController>() != null)
            return false;

        if (health.GetComponent<DestructibleObject>() != null)
            return true;

        if (health.GetComponent<EnemyController>() != null)
            return true;

        return Bullet.TryGetTarget(health.transform, out BulletTarget actor) && actor == BulletTarget.Enemy;
    }

    private static Shader GetShader()
    {
        if (s_CachedShader == null)
            s_CachedShader = Resources.Load<Shader>(ShaderResourcePath);

        if (s_CachedShader == null)
            s_CachedShader = Shader.Find(ShaderName);

        return s_CachedShader;
    }

    private void Awake()
    {
        _health = GetComponent<Health>();
        if (_health != null)
        {
            _health.OnDamageTaken += HandleDamageTaken;
            _suppressOnWeakPointHit = GetComponentInChildren<WeakPointHitbox>(true) != null;
        }

        CacheRenderers();
        enabled = false;
    }

    private void OnDisable()
    {
        StopFlash();
    }

    private void OnDestroy()
    {
        StopFlash();

        if (_health != null)
            _health.OnDamageTaken -= HandleDamageTaken;

        if (_flashMaterial != null)
        {
            if (Application.isPlaying)
                Destroy(_flashMaterial);
            else
                DestroyImmediate(_flashMaterial);

            _flashMaterial = null;
        }
    }

    private void Update()
    {
        if (_isPreview || !Application.isPlaying)
            return;

        if (_duration <= 0.0001f)
        {
            StopFlash();
            return;
        }

        _elapsed += Time.deltaTime;
        if (_elapsed >= _duration)
        {
            StopFlash();
            return;
        }

        float normalized = Mathf.Clamp01(_elapsed / _duration);
        _currentIntensity = Mathf.Pow(1f - normalized, _decayPower);
        ApplyMaterialProperties();
    }

    public void RefreshRenderers()
    {
        CacheRenderers();
    }

    public void TriggerFlash(Vector3 hitNormal)
    {
        if (!gameObject.activeInHierarchy)
            return;

        _isPreview = false;
        _elapsed = 0f;
        _currentIntensity = 1f;
        _hitDirWs = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.zero;
        BeginActive(enableComponent: true);
    }

    public void SetPreviewFlash(float intensity, Vector3 hitNormal = default)
    {
        float clamped = Mathf.Clamp01(intensity);
        if (clamped <= 0.001f || !gameObject.activeInHierarchy)
        {
            StopFlash();
            return;
        }

        _isPreview = true;
        _currentIntensity = clamped;
        _hitDirWs = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.zero;
        BeginActive(enableComponent: Application.isPlaying);
    }

    public void StopFlash()
    {
        _isPreview = false;
        _currentIntensity = 0f;
        s_ActiveEffects.Remove(this);
        enabled = false;
    }

    private void HandleDamageTaken(DamageInfo info)
    {
        if (info.isWeakPoint && _suppressOnWeakPointHit)
            return;

        TriggerFlash(info.hitNormal);
    }

    private void BeginActive(bool enableComponent)
    {
        if (_renderers.Count == 0)
            CacheRenderers();

        if (_renderers.Count == 0 || GetOrCreateMaterial() == null)
        {
            StopFlash();
            return;
        }

        ApplyMaterialProperties();

        if (!s_ActiveEffects.Contains(this))
            s_ActiveEffects.Add(this);

        enabled = enableComponent;
    }

    private void CacheRenderers()
    {
        _renderers.Clear();

        if (_explicitRenderers != null && _explicitRenderers.Length > 0)
        {
            for (int i = 0; i < _explicitRenderers.Length; i++)
                TryAddRenderer(_explicitRenderers[i]);
            return;
        }

        s_TempRenderers.Clear();
        GetComponentsInChildren(true, s_TempRenderers);

        for (int i = 0; i < s_TempRenderers.Count; i++)
            TryAddRenderer(s_TempRenderers[i]);

        s_TempRenderers.Clear();
    }

    private void TryAddRenderer(Renderer r)
    {
        if (r == null)
            return;

        if (r.GetComponent<TMP_Text>() != null ||
            r.GetComponent<TMP_SubMesh>() != null ||
            r.GetComponent<SectorIndicator>() != null ||
            r.GetComponentInParent<SectorIndicator>(true) != null)
        {
            return;
        }

        Mesh mesh = null;
        if (r is SkinnedMeshRenderer smr)
        {
            mesh = smr.sharedMesh;
        }
        else if (r is MeshRenderer)
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null)
                mesh = mf.sharedMesh;
        }
        else
        {
            return;
        }

        if (mesh == null || mesh.subMeshCount <= 0)
            return;

        int submeshCount = r.sharedMaterials.Length > 0
            ? Mathf.Min(mesh.subMeshCount, r.sharedMaterials.Length)
            : mesh.subMeshCount;

        _renderers.Add(new RendererEntry
        {
            Renderer = r,
            SubmeshCount = submeshCount
        });
    }

    private Material GetOrCreateMaterial()
    {
        if (_flashMaterial != null)
            return _flashMaterial;

        Shader shader = GetShader();
        if (shader == null)
            return null;

        _flashMaterial = new Material(shader)
        {
            name = "HitFlashOverlay_Instance",
            hideFlags = HideFlags.HideAndDontSave
        };
        return _flashMaterial;
    }

    private void ApplyMaterialProperties()
    {
        Material mat = GetOrCreateMaterial();
        if (mat == null)
            return;

        mat.SetFloat(IntensityId, _currentIntensity);
        mat.SetColor(RimColorId, _peakRimColor);
        mat.SetColor(WarmColorId, _tailWarmColor);
        mat.SetColor(BodyColorId, _bodyLiftColor);
        mat.SetFloat(RimPowerId, _rimPower);
        mat.SetVector(DirWsId, new Vector4(_hitDirWs.x, _hitDirWs.y, _hitDirWs.z, 0f));
    }

    private void DrawToCommandBuffer(RasterCommandBuffer cmd)
    {
        if (_flashMaterial == null || _currentIntensity <= 0.001f)
            return;

        for (int i = 0; i < _renderers.Count; i++)
        {
            RendererEntry entry = _renderers[i];
            Renderer r = entry.Renderer;
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                continue;

            for (int submesh = 0; submesh < entry.SubmeshCount; submesh++)
                cmd.DrawRenderer(r, _flashMaterial, submesh, 0);
        }
    }
}
