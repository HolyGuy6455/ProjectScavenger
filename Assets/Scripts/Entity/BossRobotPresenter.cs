using System.Collections;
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

    [Header("Groggy Presentation")]
    [SerializeField, Min(0.1f)] private float groggySparkInterval = 0.65f;
    [SerializeField] private SoundKey groggyStartSound = SoundKey.BoarStomp;

    private Health _health;
    private EnemyGroggyController _groggy;
    private MaterialPropertyBlock _mpb;

    private Color _baseEyeEmission = Color.white;
    private Color _baseEyeColor = Color.white;
    private Color _baseCoreEmission = Color.white;
    private Color _baseCoreColor = Color.white;

    private Coroutine _introCoroutine;
    private Coroutine _deathCoroutine;
    private float _nextGroggySparkTime;
    private float _eyeEmissionMult = 1f;
    private float _eyeBaseMult = 1f;
    private float _coreEmissionMult = 1f;
    private float _coreBaseMult = 1f;
    private bool _isDying;

    private static bool CanRenderVisuals()
    {
        return !Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
    }

    private void Awake()
    {
        _health = GetComponent<Health>();
        _groggy = GetComponent<EnemyGroggyController>();
        _mpb = new MaterialPropertyBlock();

        CacheBaseMaterialColors(eyeLensRenderer, ref _baseEyeEmission, ref _baseEyeColor);
        CacheBaseMaterialColors(backCoreGlowRenderer, ref _baseCoreEmission, ref _baseCoreColor);
        HideIntroTitles();
    }

    private void OnEnable()
    {
        _isDying = false;
        RestoreNormalGlow();

        if (_health != null)
        {
            _health.OnDeath += HandleDeath;
        }
        if (_groggy != null)
        {
            _groggy.OnGroggyStarted += HandleGroggyStarted;
            _groggy.OnGroggyEnded += HandleGroggyEnded;
        }
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.OnDeath -= HandleDeath;
        }
        if (_groggy != null)
        {
            _groggy.OnGroggyStarted -= HandleGroggyStarted;
            _groggy.OnGroggyEnded -= HandleGroggyEnded;
        }

        StopActiveCoroutines();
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

        if (Time.time >= _nextGroggySparkTime)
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
        SetEyeGlow(0.04f, 0.65f);
        SetCoreGlow(0.25f, 0.75f);
    }

    public void OnIntroCoreWake()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        Vector3 pos = backCoreVfxPoint != null ? backCoreVfxPoint.position : transform.position;
        SoundManager.PlayAt(SoundKey.InsertMagazine, pos);
        _introCoroutine = StartCoroutine(RampCoreWakeRoutine(0.45f));
    }

    public void OnIntroGunCheck()
    {
        if (_isDying) return;
        Vector3 pos = gatlingBarrelPoint != null ? gatlingBarrelPoint.position : transform.position;
        SoundManager.PlayAt(SoundKey.RemoveMagazine, pos);
    }

    public void OnIntroAmmoFeed()
    {
        if (_isDying) return;
        Vector3 pos = gatlingBarrelPoint != null ? gatlingBarrelPoint.position : transform.position;
        SoundManager.PlayAt(SoundKey.InsertMagazine, pos);
    }

    public void OnIntroEyeBoot()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        Vector3 pos = eyeLensRenderer != null ? eyeLensRenderer.transform.position : transform.position + Vector3.up * 2.7f;
        SoundManager.PlayAt(SoundKey.DroneEntry, pos);
        _introCoroutine = StartCoroutine(EyeBootRoutine());
    }

    public void OnIntroStomp()
    {
        if (_isDying) return;
        SoundManager.PlayAt(SoundKey.BoarStomp, transform.position);
    }

    public void OnIntroEnd()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        RestoreNormalGlow();
    }
    #endregion

    private void HandleGroggyStarted()
    {
        if (_isDying) return;
        StopIntroCoroutine();
        HideIntroTitles();
        _nextGroggySparkTime = 0f;
        if (groggyStartSound != SoundKey.None)
        {
            SoundManager.PlayAt(groggyStartSound, transform.position);
        }
    }

    private void HandleGroggyEnded()
    {
        if (_isDying) return;
        RestoreNormalGlow();
    }

    private void HandleDeath(DamageInfo _)
    {
        if (_isDying) return;
        _isDying = true;

        StopActiveCoroutines();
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
            SetEyeGlow(Mathf.Lerp(startEmission, 1.65f, t), Mathf.Lerp(startBase, 1f, t));
            yield return null;
        }

        elapsed = 0f;
        const float settleDuration = 0.28f;
        while (elapsed < settleDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / settleDuration);
            SetEyeGlow(Mathf.Lerp(1.65f, 1f, t), 1f);
            yield return null;
        }

        SetEyeGlow(1f, 1f);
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
                SoundManager.PlayAt(SoundKey.BoarStomp, transform.position);
            }

            if (elapsed < 1.60f)
            {
                float eyeFlicker = Mathf.PerlinNoise(elapsed * 28f, 1.1f) > 0.35f ? 1.25f : 0.08f;
                float coreFlicker = Mathf.PerlinNoise(elapsed * 24f, 4.7f) > 0.40f ? 1.35f : 0.12f;
                SetEyeGlow(eyeFlicker, 1f);
                SetCoreGlow(coreFlicker, 1f);
            }
            else if (elapsed <= 2.40f)
            {
                float fadeT = Mathf.Clamp01((elapsed - 1.60f) / 0.80f);
                float emMult = Mathf.Lerp(0.8f, 0f, fadeT);
                float baseMult = Mathf.Lerp(1f, 0.35f, fadeT);
                SetEyeGlow(emMult, baseMult);
                SetCoreGlow(emMult, baseMult);
            }

            yield return null;
        }

        SetEyeGlow(0f, 0.35f);
        SetCoreGlow(0f, 0.35f);
        _deathCoroutine = null;
    }

    private void RestoreNormalGlow()
    {
        SetEyeGlow(1f, 1f);
        SetCoreGlow(1f, 1f);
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

    private void SetCoreGlow(float emissionMult, float baseMult)
    {
        _coreEmissionMult = emissionMult;
        _coreBaseMult = baseMult;
        ApplyRendererGlow(backCoreGlowRenderer, _baseCoreEmission, _baseCoreColor, emissionMult, baseMult);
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

    private static void SpawnTransientVfx(GameObject prefab, Vector3 position, float scale, float lifetime)
    {
        if (prefab == null || !CanRenderVisuals()) return;

        GameObject fx = Instantiate(prefab, position, Quaternion.identity);
        if (scale > 0.01f && !Mathf.Approximately(scale, 1f))
        {
            fx.transform.localScale = Vector3.one * scale;
        }
        Destroy(fx, lifetime);
    }
}
