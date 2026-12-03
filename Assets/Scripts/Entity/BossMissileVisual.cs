using Cinemachine;
using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 클라이언트에서 보스 미사일의 베지어 곡선 비행, 바닥 착탄 예고 링, 폭발 연출을 로컬로 재생합니다.
/// </summary>
public class BossMissileVisual : MonoBehaviour
{
    private Vector3 _p0;
    private Vector3 _p1;
    private Vector3 _p2;
    private Vector3 _p3;
    private Vector3 _lateralAxis;
    private float _weaveAmplitude;
    private float _flightDuration;
    private float _elapsed;
    private Vector3 _previousPosition;

    private static Material s_bodyMaterial;
    private static Material s_glowMaterial;
    private static Material s_trailMaterial;
    private static Mesh s_capsuleMesh;
    private static Mesh s_sphereMesh;
    private static Gradient s_smokeGradient;
    private static AnimationCurve s_smokeSizeCurve;

    private SectorIndicator _telegraph;
    private GameObject _explosionPrefab;
    private SoundKey _impactSound;
    private Material _smokeMaterial;
    private CinemachineImpulseSource _impulseSource;
    private Vector3 _impactShake;
    private ParticleSystem _smokePs;

    public static BossMissileVisual Spawn(
        Vector3 startPos,
        Vector3 targetPos,
        float flightDuration,
        float arcHeight,
        float lateralOffset,
        float explosionRadius,
        Color borderColor,
        Color fillColor,
        GameObject explosionPrefab,
        SoundKey impactSound,
        Material smokeMaterial = null,
        CinemachineImpulseSource impulseSource = null,
        Vector3 impactShake = default)
    {
        GameObject root = new GameObject("BossMissileVisual");
        root.transform.position = startPos;

        BossMissileVisual visual = root.AddComponent<BossMissileVisual>();
        visual.Initialize(
            startPos,
            targetPos,
            flightDuration,
            arcHeight,
            lateralOffset,
            explosionRadius,
            borderColor,
            fillColor,
            explosionPrefab,
            impactSound,
            smokeMaterial,
            impulseSource,
            impactShake);
        return visual;
    }

    private void Initialize(
        Vector3 startPos,
        Vector3 targetPos,
        float flightDuration,
        float arcHeight,
        float lateralOffset,
        float explosionRadius,
        Color borderColor,
        Color fillColor,
        GameObject explosionPrefab,
        SoundKey impactSound,
        Material smokeMaterial,
        CinemachineImpulseSource impulseSource,
        Vector3 impactShake)
    {
        Vector3 toTarget = targetPos - startPos;
        Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z);
        if (flatDir.sqrMagnitude < 0.0001f) flatDir = Vector3.forward;
        flatDir.Normalize();

        _lateralAxis = Vector3.Cross(Vector3.up, flatDir).normalized;
        _p0 = startPos;
        _p1 = startPos + Vector3.up * arcHeight + _lateralAxis * lateralOffset;
        _p2 = Vector3.Lerp(startPos, targetPos, 0.72f) + Vector3.up * (arcHeight * 0.6f) - _lateralAxis * (lateralOffset * 0.45f);
        _p3 = targetPos;
        _weaveAmplitude = lateralOffset * 0.18f;
        _flightDuration = Mathf.Max(0.15f, flightDuration);
        _elapsed = 0f;
        _previousPosition = startPos;
        _explosionPrefab = explosionPrefab;
        _impactSound = impactSound;
        _smokeMaterial = smokeMaterial;
        _impulseSource = impulseSource;
        _impactShake = impactShake;

        BuildMeshHierarchy();

        GameObject indicatorGo = new GameObject("BossMissileTelegraph");
        indicatorGo.transform.position = targetPos;
        _telegraph = indicatorGo.AddComponent<SectorIndicator>();
        _telegraph.SetCircleColors(borderColor, fillColor);
        _telegraph.DrawCircle(explosionRadius, targetPos, 0f, _flightDuration);

        Vector3 initialTangent = _p1 - _p0;
        if (initialTangent.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(initialTangent.normalized);
        }
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _flightDuration);

        Vector3 pos = EvaluateBezier(t) + _lateralAxis * (Mathf.Sin(t * Mathf.PI * 2f) * Mathf.Sin(t * Mathf.PI) * _weaveAmplitude);
        transform.position = pos;

        Vector3 velocityDir = pos - _previousPosition;
        if (velocityDir.sqrMagnitude > 0.00001f)
        {
            transform.rotation = Quaternion.LookRotation(velocityDir.normalized);
        }
        _previousPosition = pos;

        if (t >= 1f)
        {
            Detonate();
        }
    }

    private Vector3 EvaluateBezier(float t)
    {
        float u = 1f - t;
        return (u * u * u) * _p0
            + (3f * u * u * t) * _p1
            + (3f * u * t * t) * _p2
            + (t * t * t) * _p3;
    }

    private void Detonate()
    {
        if (_telegraph != null)
        {
            Destroy(_telegraph.gameObject);
            _telegraph = null;
        }

        if (_smokePs != null)
        {
            _smokePs.transform.SetParent(null, true);
            _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(_smokePs.gameObject, 0.9f);
            _smokePs = null;
        }

        if (_impulseSource != null && _impactShake.sqrMagnitude > 0.00001f)
        {
            _impulseSource.GenerateImpulseAtPositionWithVelocity(_p3, _impactShake);
        }

        if (_impactSound != SoundKey.None)
        {
            SoundManager.PlayAt(_impactSound, _p3);
        }

        if (_explosionPrefab != null)
        {
            GameObject fx = Instantiate(_explosionPrefab, _p3, Quaternion.identity);
            Destroy(fx, 2.5f);
        }

        Destroy(gameObject);
    }

    private static void EnsureSharedResources()
    {
        if (s_bodyMaterial == null || s_glowMaterial == null || s_trailMaterial == null)
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader != null)
            {
                if (s_bodyMaterial == null) s_bodyMaterial = new Material(unlitShader) { color = new Color(0.28f, 0.30f, 0.34f, 1f) };
                if (s_glowMaterial == null) s_glowMaterial = new Material(unlitShader) { color = new Color(2.4f, 0.72f, 0.18f, 1f) };
                if (s_trailMaterial == null) s_trailMaterial = new Material(unlitShader) { color = new Color(1.0f, 0.55f, 0.18f, 0.85f) };
            }
        }

        if (s_capsuleMesh == null) s_capsuleMesh = ExtractPrimitiveMesh(PrimitiveType.Capsule);
        if (s_sphereMesh == null) s_sphereMesh = ExtractPrimitiveMesh(PrimitiveType.Sphere);

        if (s_smokeSizeCurve == null)
        {
            s_smokeSizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(1f, 1.15f));
        }

        if (s_smokeGradient == null)
        {
            s_smokeGradient = new Gradient();
            s_smokeGradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
        }
    }

    private static Mesh ExtractPrimitiveMesh(PrimitiveType type)
    {
        GameObject temp = GameObject.CreatePrimitive(type);
        MeshFilter mf = temp.GetComponent<MeshFilter>();
        Mesh mesh = mf != null ? mf.sharedMesh : null;
        if (Application.isPlaying) Destroy(temp);
        else DestroyImmediate(temp);
        return mesh;
    }

    private void BuildMeshHierarchy()
    {
        EnsureSharedResources();

        CreateVisualPart("MissileBody", s_capsuleMesh, s_bodyMaterial,
            Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.22f, 0.38f, 0.22f));
        CreateVisualPart("ThrusterGlow", s_sphereMesh, s_glowMaterial,
            new Vector3(0f, 0f, -0.34f), Quaternion.identity, new Vector3(0.20f, 0.20f, 0.24f));

        TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.42f;
        trail.startWidth = 0.22f;
        trail.endWidth = 0.02f;
        trail.minVertexDistance = 0.15f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        if (s_trailMaterial != null) trail.sharedMaterial = s_trailMaterial;

        if (_smokeMaterial != null)
        {
            CreateSmokeTrail();
        }
    }

    private void CreateVisualPart(string partName, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
    {
        GameObject part = new GameObject(partName);
        part.transform.SetParent(transform, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = localRot;
        part.transform.localScale = localScale;

        MeshFilter mf = part.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = part.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        if (mat != null) mr.sharedMaterial = mat;
    }

    private void CreateSmokeTrail()
    {
        GameObject smokeGo = new GameObject("MissileSmokeTrail");
        smokeGo.transform.SetParent(transform, false);
        smokeGo.transform.localPosition = new Vector3(0f, 0f, -0.38f);

        _smokePs = smokeGo.AddComponent<ParticleSystem>();
        var main = _smokePs.main;
        main.playOnAwake = true;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.44f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.90f, 0.90f, 0.90f, 0.55f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _smokePs.emission;
        emission.rateOverTime = 24f;

        var shape = _smokePs.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.06f;

        var sizeOverLife = _smokePs.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, s_smokeSizeCurve);

        var colOverLife = _smokePs.colorOverLifetime;
        colOverLife.enabled = true;
        colOverLife.color = s_smokeGradient;

        var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.sharedMaterial = _smokeMaterial;
    }

    private void OnDestroy()
    {
        if (_telegraph != null)
        {
            Destroy(_telegraph.gameObject);
            _telegraph = null;
        }
    }
}
