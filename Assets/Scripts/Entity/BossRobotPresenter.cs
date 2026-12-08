using System.Collections;
using Cinemachine;
using Scavenger.Audio;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 보스 경비 로봇의 인트로 점등, 그로기 스파크·코어 맥동, 사망 파츠 폭발 및 발광 소등 연출을 담당합니다.
/// </summary>
[DisallowMultipleComponent]
public class BossRobotPresenter : MonoBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [Header("Emissive Renderers")]
    [SerializeField] private Renderer eyeLensRenderer;
    [SerializeField] private Renderer backCoreGlowRenderer;

    [Header("VFX Anchor Transforms")]
    [SerializeField] private Transform backCoreVfxPoint;
    [SerializeField] private Transform leftMissilePodPoint;
    [SerializeField] private Transform rightMissilePodPoint;
    [SerializeField] private Transform gatlingBarrelPoint;

    [Header("Intro Title")]
    [SerializeField] private GameObject[] introTitleObjects;

    [Header("VFX Prefabs")]
    [SerializeField] private GameObject explosionEffectPrefab;
    [SerializeField] private GameObject sparkEffectPrefab;

    [Header("Intro VFX & Shake")]
    [SerializeField] private Transform introGunVfxPoint;
    [SerializeField] private Transform introEyeVfxPoint;
    [SerializeField] private Transform introStompFootPoint;
    [SerializeField] private Light introEyeLight;
    [SerializeField, Min(0f)] private float introEyeLightPeakIntensity = 5.5f;
    [SerializeField] private GameObject introCoreSteamPrefab;
    [SerializeField] private GameObject introGunSparkPrefab;
    [SerializeField] private GameObject introEyeFlashPrefab;
    [SerializeField] private GameObject introStompDustPrefab;
    [SerializeField] private CinemachineImpulseSource impulseSource;
    [SerializeField] private Vector3 introCoreWakeShake = new Vector3(0.03f, 0.06f, 0.02f);
    [SerializeField] private Vector3 introEyeBootShake = Vector3.zero;
    [SerializeField] private Vector3 introStompShake = new Vector3(0.10f, -0.55f, 0.08f);

    [Header("Cutscene / Combat LOD Renderers")]
    [SerializeField] private Renderer[] cutsceneOnlyRenderers;
    [SerializeField] private Renderer[] combatOnlyRenderers;

    [Header("Headlight")]
    [SerializeField] private Light headlight;
    [SerializeField, Min(0f)] private float headlightIntensity = 180f;
    [SerializeField] private Color headlightNormalColor = new Color(0.92f, 0.96f, 1.0f, 1f);
    [SerializeField] private Color headlightPhase2Color = new Color(1.0f, 0.30f, 0.20f, 1f);

    [Header("Groggy Presentation")]
    [SerializeField, Min(0.1f)] private float groggySparkInterval = 0.65f;
    [SerializeField] private SoundKey groggyStartSound = SoundKey.BossRobotGroggy;
    [SerializeField] private Color staggerMidBaseColor = new Color(1.0f, 0.72f, 0.08f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color staggerMidEmissionColor = new Color(1.60f, 0.95f, 0.06f, 1f);
    [SerializeField] private Color staggerFullBaseColor = new Color(1.0f, 0.08f, 0.04f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color staggerFullEmissionColor = new Color(2.20f, 0.12f, 0.04f, 1f);

    [Header("Phase 2 Presentation")]
    [SerializeField, Range(0.05f, 0.95f)] private float phase2HealthRatio = 0.5f;
    [SerializeField, Min(1f)] private float phase2EyeGlowMult = 1.45f;
    [SerializeField, Min(1f)] private float phase2CoreGlowMult = 1.40f;
    [SerializeField] private GameObject phase2BurstPrefab;
    [SerializeField] private GameObject phase2LoopPrefab;
    [SerializeField] private SoundKey phase2EnterSound = SoundKey.BossRobotCoreWake;
    [SerializeField] private Vector3 phase2EnterShake = new Vector3(0.10f, -0.35f, 0.10f);

    [Header("Groggy & Death VFX")]
    [SerializeField] private GameObject groggyLoopPrefab;
    [SerializeField] private GameObject deathWreckagePrefab;
    [SerializeField] private Vector3 deathCollapseShake = new Vector3(0.14f, -0.65f, 0.14f);

    [Header("Intro & Death Audio")]
    [SerializeField] private SoundKey introCoreWakeSound = SoundKey.BossRobotCoreWake;
    [SerializeField] private SoundKey introMechLatchSound = SoundKey.BossRobotMechLatch;
    [SerializeField] private SoundKey introEyeBootSound = SoundKey.BossRobotEyeBoot;
    [SerializeField] private SoundKey introStompSound = SoundKey.BossRobotStomp;
    [SerializeField] private SoundKey deathCollapseSound = SoundKey.BossRobotStomp;

    private Health _health;
    private EnemyGroggyController _groggy;
    private MaterialPropertyBlock _mpb;

    private Color _baseEyeEmission = Color.white;
    private Color _baseEyeColor = Color.white;
    private Color _baseCoreEmission = Color.white;
    private Color _baseCoreColor = Color.white;

    private Coroutine _introCoroutine;
    private Coroutine _deathCoroutine;
    private Transform _phase2LoopRoot;
    private ParticleSystem[] _phase2LoopSystems;
    private Transform _groggyLoopRoot;
    private ParticleSystem[] _groggyLoopSystems;
    private float _nextGroggySparkTime;
    private float _eyeEmissionMult = 1f;
    private float _eyeBaseMult = 1f;
    private float _coreEmissionMult = 1f;
    private float _coreBaseMult = 1f;
    private float _staggerRatio;
    private bool _isPhase2;
    private bool _isDying;

    private static bool CanRenderVisuals()
    {
        return !Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
    }

    private void Awake()
    {
        _health = GetComponent<Health>();
        _groggy = GetComponent<EnemyGroggyController>();
        if (impulseSource == null) impulseSource = GetComponent<CinemachineImpulseSource>();
        _mpb = new MaterialPropertyBlock();

        CacheBaseMaterialColors(eyeLensRenderer, ref _baseEyeEmission, ref _baseEyeColor);
        CacheBaseMaterialColors(backCoreGlowRenderer, ref _baseCoreEmission, ref _baseCoreColor);
        SetIntroEyeLight(0f);
        SetCutsceneDetailMode(false);
        HideIntroTitles();
    }

    private void OnEnable()
    {
        _isDying = false;
        _isPhase2 = false;
        _staggerRatio = _groggy != null ? _groggy.StaggerNormalized : 0f;
        StopMountedLoop(_phase2LoopSystems);
        StopMountedLoop(_groggyLoopSystems);
        SetCutsceneDetailMode(false);
        RestoreNormalGlow();

        if (_health != null)
        {
            _health.OnHealthChanged += HandleHealthChanged;
            _health.OnDeath += HandleDeath;
        }
        if (_groggy != null)
        {
            _groggy.OnStaggerChanged += HandleStaggerChanged;
            _groggy.OnGroggyStarted += HandleGroggyStarted;
            _groggy.OnGroggyEnded += HandleGroggyEnded;
        }
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.OnHealthChanged -= HandleHealthChanged;
            _health.OnDeath -= HandleDeath;
        }
        if (_groggy != null)
        {
            _groggy.OnStaggerChanged -= HandleStaggerChanged;
            _groggy.OnGroggyStarted -= HandleGroggyStarted;
            _groggy.OnGroggyEnded -= HandleGroggyEnded;
        }

        StopActiveCoroutines();
        StopMountedLoop(_phase2LoopSystems);
        StopMountedLoop(_groggyLoopSystems);
        _isPhase2 = false;
        _staggerRatio = 0f;
        SetIntroEyeLight(0f);
        SetHeadlight(0f);
        HideIntroTitles();
    }

    private void Update()
    {
        if (_isDying || _groggy == null || !_groggy.IsGroggy) return;

        float flickerNoise = Mathf.PerlinNoise(Time.time * 16f, 0.37f);
        float eyeMult = Mathf.Lerp(0.12f, 0.45f, flickerNoise);
        float corePulse = Mathf.Lerp(0.95f, 1.85f, (Mathf.Sin(Time.time * 6f) + 1f) * 0.5f);

        SetEyeGlow(eyeMult, 1f);
        SetCoreGlow(corePulse, 1f);
        SetHeadlight(eyeMult * 0.75f);

        if (groggyLoopPrefab == null && Time.time >= _nextGroggySparkTime)
        {
            _nextGroggySparkTime = Time.time + groggySparkInterval;
            Vector3 sparkPos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position + Vector3.up * 3.5f;
            SpawnTransientVfx(sparkEffectPrefab, sparkPos, 1f, 1.5f);
        }
    }

    #region Animation Events (via AnimationEventForwarder)
    public void OnIntroBegin()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        _staggerRatio = 0f;
        SetCutsceneDetailMode(true);
        SetEyeGlow(0.04f, 0.65f);
        SetCoreGlow(0.25f, 0.75f);
        SetIntroEyeLight(0f);
        SetHeadlight(0f);
    }

    public void OnIntroCoreWake()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        Vector3 pos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position + Vector3.up * 3.5f;
        Vector3 ventDir = (-transform.forward + Vector3.up * 0.35f).normalized;
        SpawnTransientVfx(introCoreSteamPrefab, pos, Quaternion.LookRotation(ventDir), 1f, 2.2f);
        EmitImpulse(introCoreWakeShake);
        if (introCoreWakeSound != SoundKey.None) SoundManager.PlayAt(introCoreWakeSound, pos);
        _introCoroutine = StartCoroutine(RampCoreWakeRoutine(0.45f));
    }

    public void OnIntroGunCheck()
    {
        if (_isDying) return;
        Transform pt = introGunVfxPoint != null ? introGunVfxPoint : gatlingBarrelPoint;
        Vector3 pos = pt != null ? pt.position : transform.position;
        Quaternion rot = introGunVfxPoint != null
            ? introGunVfxPoint.rotation
            : Quaternion.LookRotation((transform.right + Vector3.up * 0.45f).normalized);
        SpawnTransientVfx(introGunSparkPrefab, pos, rot, 1f, 1.2f);
        if (introMechLatchSound != SoundKey.None) SoundManager.PlayAt(introMechLatchSound, pos);
    }

    public void OnIntroAmmoFeed()
    {
        if (_isDying) return;
        Transform pt = introGunVfxPoint != null ? introGunVfxPoint : gatlingBarrelPoint;
        Vector3 pos = pt != null ? pt.position : transform.position;
        Quaternion rot = introGunVfxPoint != null
            ? introGunVfxPoint.rotation
            : Quaternion.LookRotation((transform.right + Vector3.up * 0.65f).normalized);
        SpawnTransientVfx(introGunSparkPrefab, pos, rot, 1.05f, 1.2f);
        if (introMechLatchSound != SoundKey.None) SoundManager.PlayAt(introMechLatchSound, pos);
    }

    public void OnIntroEyeBoot()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        Vector3 eyePos = introEyeVfxPoint != null
            ? introEyeVfxPoint.position
            : (eyeLensRenderer != null ? eyeLensRenderer.transform.position : transform.position + Vector3.up * 2.4f);
        Vector3 flashPos = eyePos + transform.forward * 0.22f;
        SpawnTransientVfx(introEyeFlashPrefab, flashPos, Quaternion.identity, 1f, 1.2f);
        EmitImpulse(introEyeBootShake);
        if (introEyeBootSound != SoundKey.None) SoundManager.PlayAt(introEyeBootSound, eyePos);
        _introCoroutine = StartCoroutine(EyeBootRoutine());
    }

    public void OnIntroStomp()
    {
        if (_isDying) return;
        Vector3 footPos = introStompFootPoint != null ? introStompFootPoint.position : transform.position;
        Vector3 groundPos = new Vector3(footPos.x, transform.position.y + 0.04f, footPos.z);
        SpawnTransientVfx(introStompDustPrefab, groundPos, Quaternion.identity, 1f, 2.2f);
        EmitImpulse(introStompShake);
        if (introStompSound != SoundKey.None) SoundManager.PlayAt(introStompSound, groundPos);
    }

    public void OnIntroEnd()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        SetCutsceneDetailMode(false);
        RestoreNormalGlow();
    }
    #endregion

    private void HandleHealthChanged(float currentHp, float maxHp)
    {
        if (_isPhase2 || _isDying || maxHp <= 0f || currentHp <= 0f) return;
        if ((currentHp / maxHp) <= phase2HealthRatio)
        {
            EnterPhase2();
        }
    }

    private void EnterPhase2()
    {
        _isPhase2 = true;

        Transform mount = backCoreVfxPoint != null ? backCoreVfxPoint : transform;
        Vector3 burstPos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position + Vector3.up * 3.5f;
        Quaternion ventRot = Quaternion.LookRotation((-transform.forward + Vector3.up * 0.45f).normalized);

        SpawnTransientVfx(phase2BurstPrefab, burstPos, ventRot, 1.35f, 2.4f);
        if (phase2EnterSound != SoundKey.None)
        {
            SoundManager.PlayAt(phase2EnterSound, burstPos);
        }
        EmitImpulse(phase2EnterShake);

        StartMountedLoop(ref _phase2LoopRoot, ref _phase2LoopSystems, phase2LoopPrefab, mount, burstPos, ventRot);

        if (_groggy == null || !_groggy.IsGroggy)
        {
            SetEyeGlow(phase2EyeGlowMult, 1f);
            SetCoreGlow(phase2CoreGlowMult, 1f);
            SetHeadlight(1.15f);
        }
    }

    private void HandleGroggyStarted()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        SetCutsceneDetailMode(false);
        HideIntroTitles();
        _nextGroggySparkTime = 0f;

        Transform mount = backCoreVfxPoint != null ? backCoreVfxPoint : transform;
        Vector3 pos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position + Vector3.up * 3.5f;
        StartMountedLoop(ref _groggyLoopRoot, ref _groggyLoopSystems, groggyLoopPrefab, mount, pos, Quaternion.identity);

        if (groggyStartSound != SoundKey.None)
        {
            SoundManager.PlayAt(groggyStartSound, transform.position);
        }
    }

    private void HandleGroggyEnded()
    {
        if (_isDying) return;
        StopMountedLoop(_groggyLoopSystems);
        RestoreNormalGlow();
    }

    private void HandleDeath(DamageInfo _)
    {
        if (_isDying) return;
        _isDying = true;

        StopActiveCoroutines();
        StopMountedLoop(_phase2LoopSystems);
        StopMountedLoop(_groggyLoopSystems);
        SetCutsceneDetailMode(false);
        SetIntroEyeLight(0f);
        HideIntroTitles();
        _deathCoroutine = StartCoroutine(DeathSequenceRoutine());
    }

    private IEnumerator RampCoreWakeRoutine(float duration)
    {
        float start = _coreEmissionMult;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            SetCoreGlow(Mathf.Lerp(start, 1f, t), Mathf.Lerp(0.75f, 1f, t));
            yield return null;
        }
        SetCoreGlow(1f, 1f);
        _introCoroutine = null;
    }

    private IEnumerator EyeBootRoutine()
    {
        float startEmission = _eyeEmissionMult;
        float startBase = _eyeBaseMult;

        float elapsed = 0f;
        const float flareDuration = 0.18f;
        while (elapsed < flareDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / flareDuration);
            float lightT = Mathf.Clamp01(elapsed / 0.16f);
            SetEyeGlow(Mathf.Lerp(startEmission, 1.65f, t), Mathf.Lerp(startBase, 1f, t));
            SetIntroEyeLight(Mathf.Lerp(0f, introEyeLightPeakIntensity, lightT));
            SetHeadlight(Mathf.Lerp(0f, 1.35f, t));
            yield return null;
        }

        elapsed = 0f;
        const float settleDuration = 0.28f;
        const float lightFadeDuration = 0.42f;
        while (elapsed < lightFadeDuration)
        {
            elapsed += Time.deltaTime;
            float glowT = Mathf.Clamp01(elapsed / settleDuration);
            float lightT = Mathf.Clamp01(elapsed / lightFadeDuration);
            SetEyeGlow(Mathf.Lerp(1.65f, 1f, glowT), 1f);
            SetIntroEyeLight(Mathf.Lerp(introEyeLightPeakIntensity, 0f, lightT));
            SetHeadlight(Mathf.Lerp(1.35f, 1f, glowT));
            yield return null;
        }

        SetEyeGlow(1f, 1f);
        SetIntroEyeLight(0f);
        SetHeadlight(1f);
        _introCoroutine = null;
    }

    private IEnumerator DeathSequenceRoutine()
    {
        bool coreBurstDone = false;
        bool rightPodBurstDone = false;
        bool gatlingBurstDone = false;
        bool collapseThudDone = false;

        float elapsed = 0f;
        const float totalDuration = 2.60f;

        while (elapsed < totalDuration)
        {
            elapsed += Time.deltaTime;

            if (!coreBurstDone && elapsed >= 0.40f)
            {
                coreBurstDone = true;
                Vector3 backPos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position + Vector3.up * 4f;
                Vector3 leftPos = leftMissilePodPoint != null ? leftMissilePodPoint.position : backPos;
                SpawnTransientVfx(explosionEffectPrefab, backPos, 0.95f, 2.5f);
                SpawnTransientVfx(explosionEffectPrefab, leftPos, 0.85f, 2.5f);
                SoundManager.PlayAt(SoundKey.GrenadeExplosion, backPos);
            }

            if (!rightPodBurstDone && elapsed >= 0.50f)
            {
                rightPodBurstDone = true;
                Vector3 rightPos = rightMissilePodPoint != null ? rightMissilePodPoint.position : transform.position + Vector3.up * 4f;
                SpawnTransientVfx(explosionEffectPrefab, rightPos, 0.70f, 2.5f);
            }

            if (!gatlingBurstDone && elapsed >= 1.30f)
            {
                gatlingBurstDone = true;
                Vector3 gunPos = gatlingBarrelPoint != null ? gatlingBarrelPoint.position : transform.position + transform.right * 2f + Vector3.up * 2f;
                SpawnTransientVfx(explosionEffectPrefab, gunPos, 1.05f, 2.5f);
                SoundManager.PlayAt(SoundKey.GrenadeExplosion, gunPos);
            }

            if (!collapseThudDone && elapsed >= 2.45f)
            {
                collapseThudDone = true;
                Vector3 collapsePos = transform.position + Vector3.up * 0.5f;
                SpawnTransientVfx(explosionEffectPrefab, collapsePos, 1.15f, 2.5f);
                SpawnTransientVfx(deathWreckagePrefab, collapsePos, Quaternion.identity, 1f, 6.8f);
                EmitImpulse(deathCollapseShake);
                if (deathCollapseSound != SoundKey.None) SoundManager.PlayAt(deathCollapseSound, transform.position);
            }

            if (elapsed < 1.60f)
            {
                float eyeFlicker = Mathf.PerlinNoise(elapsed * 28f, 1.1f) > 0.35f ? 1.25f : 0.08f;
                float coreFlicker = Mathf.PerlinNoise(elapsed * 24f, 4.7f) > 0.40f ? 1.35f : 0.12f;
                SetEyeGlow(eyeFlicker, 1f);
                SetCoreGlow(coreFlicker, 1f);
                SetHeadlight(eyeFlicker * 0.8f);
            }
            else if (elapsed <= 2.40f)
            {
                float fadeT = Mathf.Clamp01((elapsed - 1.60f) / 0.80f);
                float emMult = Mathf.Lerp(0.8f, 0f, fadeT);
                float baseMult = Mathf.Lerp(1f, 0.35f, fadeT);
                SetEyeGlow(emMult, baseMult);
                SetCoreGlow(emMult, baseMult);
                SetHeadlight(emMult);
            }

            yield return null;
        }

        SetEyeGlow(0f, 0.35f);
        SetCoreGlow(0f, 0.35f);
        SetHeadlight(0f);
        _deathCoroutine = null;
    }

    private void RestoreNormalGlow()
    {
        SetEyeGlow(_isPhase2 ? phase2EyeGlowMult : 1f, 1f);
        SetCoreGlow(_isPhase2 ? phase2CoreGlowMult : 1f, 1f);
        SetIntroEyeLight(0f);
        SetHeadlight(_isPhase2 ? 1.15f : 1f);
        HideIntroTitles();
    }

    private void HideIntroTitles()
    {
        if (introTitleObjects == null) return;
        for (int i = 0; i < introTitleObjects.Length; i++)
        {
            if (introTitleObjects[i] != null && introTitleObjects[i].activeSelf)
            {
                introTitleObjects[i].SetActive(false);
            }
        }
    }

    private void StopIntroCoroutine()
    {
        if (_introCoroutine != null)
        {
            StopCoroutine(_introCoroutine);
            _introCoroutine = null;
        }
    }

    private void StopActiveCoroutines()
    {
        StopIntroCoroutine();
        if (_deathCoroutine != null)
        {
            StopCoroutine(_deathCoroutine);
            _deathCoroutine = null;
        }
    }

    private void SetEyeGlow(float emissionMult, float baseMult)
    {
        _eyeEmissionMult = emissionMult;
        _eyeBaseMult = baseMult;
        ApplyRendererGlow(eyeLensRenderer, _baseEyeEmission, _baseEyeColor, emissionMult, baseMult);
    }

    private void HandleStaggerChanged(float currentStagger, float maxStagger)
    {
        float nextRatio = maxStagger > 0f ? Mathf.Clamp01(currentStagger / maxStagger) : 0f;
        if (Mathf.Approximately(nextRatio, _staggerRatio)) return;

        _staggerRatio = nextRatio;
        if (!_isDying && _introCoroutine == null && (_groggy == null || !_groggy.IsGroggy))
        {
            SetCoreGlow(_coreEmissionMult, _coreBaseMult);
        }
    }

    private void SetCoreGlow(float emissionMult, float baseMult)
    {
        _coreEmissionMult = emissionMult;
        _coreBaseMult = baseMult;

        Color coreEmission;
        Color coreBase;
        EvaluateCoreStaggerColors(_staggerRatio, out coreEmission, out coreBase);
        ApplyRendererGlow(backCoreGlowRenderer, coreEmission, coreBase, emissionMult, baseMult);
    }

    private void EvaluateCoreStaggerColors(float ratio, out Color emission, out Color baseColor)
    {
        float t = Mathf.Clamp01(ratio);
        if (t <= 0.5f)
        {
            float u = t * 2f;
            emission = Color.Lerp(_baseCoreEmission, staggerMidEmissionColor, u);
            baseColor = Color.Lerp(_baseCoreColor, staggerMidBaseColor, u);
        }
        else
        {
            float u = (t - 0.5f) * 2f;
            emission = Color.Lerp(staggerMidEmissionColor, staggerFullEmissionColor, u);
            baseColor = Color.Lerp(staggerMidBaseColor, staggerFullBaseColor, u);
        }
    }

    private void ApplyRendererGlow(Renderer targetRenderer, Color baseEmission, Color baseColor, float emissionMult, float baseMult)
    {
        if (targetRenderer == null || !CanRenderVisuals()) return;

        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(_mpb);
        _mpb.SetColor(EmissionColorId, baseEmission * emissionMult);
        _mpb.SetColor(BaseColorId, ScaleRgbKeepAlpha(baseColor, baseMult));
        targetRenderer.SetPropertyBlock(_mpb);
    }

    private static Color ScaleRgbKeepAlpha(Color color, float mult)
    {
        return new Color(color.r * mult, color.g * mult, color.b * mult, color.a);
    }

    private static void CacheBaseMaterialColors(Renderer targetRenderer, ref Color baseEmission, ref Color baseColor)
    {
        if (targetRenderer == null || targetRenderer.sharedMaterial == null) return;
        Material mat = targetRenderer.sharedMaterial;
        if (mat.HasProperty(EmissionColorId)) baseEmission = mat.GetColor(EmissionColorId);
        if (mat.HasProperty(BaseColorId)) baseColor = mat.GetColor(BaseColorId);
    }

    private void SetIntroEyeLight(float intensity)
    {
        if (introEyeLight == null || !CanRenderVisuals()) return;
        introEyeLight.intensity = intensity;
        introEyeLight.enabled = intensity > 0.001f;
    }

    private void SetHeadlight(float intensityMult)
    {
        if (headlight == null || !CanRenderVisuals()) return;
        float value = Mathf.Max(0f, headlightIntensity * intensityMult);
        headlight.color = _isPhase2 ? headlightPhase2Color : headlightNormalColor;
        headlight.intensity = value;
        headlight.enabled = value > 0.01f;
    }

    private void SetCutsceneDetailMode(bool cutsceneActive)
    {
        SetRenderersEnabled(cutsceneOnlyRenderers, cutsceneActive);
        SetRenderersEnabled(combatOnlyRenderers, !cutsceneActive);
    }

    private static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].enabled = enabled;
            }
        }
    }

    private void EmitImpulse(Vector3 velocity)
    {
        if (impulseSource == null || !CanRenderVisuals() || velocity.sqrMagnitude < 0.00001f) return;
        impulseSource.GenerateImpulseWithVelocity(velocity);
    }

    private static void StartMountedLoop(ref Transform loopRoot, ref ParticleSystem[] systems, GameObject prefab, Transform parent, Vector3 worldPos, Quaternion worldRot)
    {
        if (prefab == null || !CanRenderVisuals()) return;
        if (loopRoot == null)
        {
            GameObject fx = Instantiate(prefab, worldPos, worldRot, parent);
            loopRoot = fx.transform;
            systems = fx.GetComponentsInChildren<ParticleSystem>(true);
        }
        else
        {
            loopRoot.SetPositionAndRotation(worldPos, worldRot);
        }
        SetParticlesPlaying(systems, true);
    }

    private static void StopMountedLoop(ParticleSystem[] systems)
    {
        SetParticlesPlaying(systems, false);
    }

    private static void SetParticlesPlaying(ParticleSystem[] systems, bool play)
    {
        if (systems == null) return;
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            if (play) systems[i].Play(true);
            else systems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private static void SpawnTransientVfx(GameObject prefab, Vector3 position, float scale, float lifetime)
    {
        SpawnTransientVfx(prefab, position, Quaternion.identity, scale, lifetime);
    }

    private static void SpawnTransientVfx(GameObject prefab, Vector3 position, Quaternion rotation, float scale, float lifetime)
    {
        if (prefab == null || !CanRenderVisuals()) return;

        GameObject fx = Instantiate(prefab, position, rotation);
        if (scale > 0.01f && !Mathf.Approximately(scale, 1f))
        {
            fx.transform.localScale = Vector3.one * scale;
        }
        Destroy(fx, lifetime);
    }
}
