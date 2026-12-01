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

    private SectorIndicator _telegraph;
    private GameObject _explosionPrefab;
    private SoundKey _impactSound;
    private Material _bodyMaterial;
    private Material _glowMaterial;
    private Material _trailMaterial;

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
        SoundKey impactSound)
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
            impactSound);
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
        SoundKey impactSound)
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

    private void BuildMeshHierarchy()
    {
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");

        if (unlitShader != null)
        {
            _bodyMaterial = new Material(unlitShader) { color = new Color(0.28f, 0.30f, 0.34f, 1f) };
            _glowMaterial = new Material(unlitShader) { color = new Color(2.4f, 0.72f, 0.18f, 1f) };
            _trailMaterial = new Material(unlitShader) { color = new Color(1.0f, 0.55f, 0.18f, 0.85f) };
        }

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "MissileBody";
        body.transform.SetParent(transform, false);
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        body.transform.localScale = new Vector3(0.22f, 0.38f, 0.22f);
        DestroyCollider(body);
        if (_bodyMaterial != null) body.GetComponent<Renderer>().sharedMaterial = _bodyMaterial;

        GameObject thruster = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        thruster.name = "ThrusterGlow";
        thruster.transform.SetParent(transform, false);
        thruster.transform.localPosition = new Vector3(0f, 0f, -0.34f);
        thruster.transform.localScale = new Vector3(0.20f, 0.20f, 0.24f);
        DestroyCollider(thruster);
        if (_glowMaterial != null) thruster.GetComponent<Renderer>().sharedMaterial = _glowMaterial;

        TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.42f;
        trail.startWidth = 0.22f;
        trail.endWidth = 0.02f;
        trail.minVertexDistance = 0.15f;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        if (_trailMaterial != null) trail.sharedMaterial = _trailMaterial;
    }

    private static void DestroyCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
    }

    private void OnDestroy()
    {
        if (_telegraph != null)
        {
            Destroy(_telegraph.gameObject);
            _telegraph = null;
        }
        if (_bodyMaterial != null) Destroy(_bodyMaterial);
        if (_glowMaterial != null) Destroy(_glowMaterial);
        if (_trailMaterial != null) Destroy(_trailMaterial);
    }
}
