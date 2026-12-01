using System.Collections.Generic;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 보스 스킬들의 바닥 전조 링, 충격파 폭발 이펙트, 미사일 시각 투사체를 네트워크로 동기화해 재생합니다.
/// </summary>
[DisallowMultipleComponent]
public class BossSkillVfxBridge : NetworkBehaviour
{
    private struct TimedTelegraph
    {
        public SectorIndicator Indicator;
        public float ExpireTime;
    }

    [SerializeField] private GameObject explosionEffectPrefab;
    [SerializeField, ColorUsage(true, true)] private Color hostileBorderColor = new Color(1.85f, 0.22f, 0.14f, 0.96f);
    [SerializeField] private Color hostileFillColor = new Color(1.0f, 0.18f, 0.12f, 0.22f);

    [Header("Booster Thruster VFX")]
    [SerializeField] private Transform[] boosterNozzlePoints;
    [SerializeField] private SoundKey boosterIgniteSound = SoundKey.GrenadeLauncherFire;
    [SerializeField] private SoundKey boosterLoopSound = SoundKey.BoarCharge;
    [SerializeField] private SoundKey boosterBrakeSound = SoundKey.BoarStomp;

    private readonly List<TimedTelegraph> _activeTelegraphs = new List<TimedTelegraph>();
    private readonly List<ParticleSystem> _boosterParticles = new List<ParticleSystem>();
    private Material _boosterParticleMat;
    private SoundHandle _boosterLoopHandle;
    private bool _boosterActive;

    private static bool CanRenderClientVisuals()
    {
        return !Application.isBatchMode && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
    }

    public void ShowCircleTelegraph(Vector3 center, float radius, float duration)
    {
        if (!IsSpawned || !IsServer) return;
        ShowCircleTelegraphClientRpc(center, radius, duration);
    }

    public void CancelCircleTelegraphs()
    {
        if (!IsSpawned || !IsServer) return;
        CancelCircleTelegraphsClientRpc();
    }

    public void PlayImpactEffect(Vector3 position, float scale, SoundKey soundKey)
    {
        if (!IsSpawned || !IsServer) return;
        PlayImpactEffectClientRpc(position, scale, soundKey);
    }

    public void LaunchMissileVisual(
        Vector3 startPos,
        Vector3 targetPos,
        float flightDuration,
        float arcHeight,
        float lateralOffset,
        float explosionRadius,
        SoundKey launchSound,
        SoundKey impactSound)
    {
        if (!IsSpawned || !IsServer) return;
        LaunchMissileVisualClientRpc(
            startPos, targetPos, flightDuration, arcHeight, lateralOffset,
            explosionRadius, launchSound, impactSound);
    }

    public void SetBoosterThrustersActive(bool active, bool playBrakeSound = false)
    {
        if (!IsSpawned || !IsServer) return;
        SetBoosterThrustersActiveClientRpc(active, playBrakeSound);
    }

    [ClientRpc]
    private void ShowCircleTelegraphClientRpc(Vector3 center, float radius, float duration)
    {
        if (!CanRenderClientVisuals()) return;

        GameObject go = new GameObject("BossTelegraphCircle");
        go.transform.position = center;
        SectorIndicator indicator = go.AddComponent<SectorIndicator>();
        indicator.SetCircleColors(hostileBorderColor, hostileFillColor);
        indicator.DrawCircle(radius, center, 0f, duration);

        _activeTelegraphs.Add(new TimedTelegraph
        {
            Indicator = indicator,
            ExpireTime = Time.time + Mathf.Max(0.05f, duration) + 0.12f
        });
    }

    [ClientRpc]
    private void CancelCircleTelegraphsClientRpc()
    {
        ClearAllTelegraphs();
    }

    [ClientRpc]
    private void PlayImpactEffectClientRpc(Vector3 position, float scale, SoundKey soundKey)
    {
        ClearAllTelegraphs();
        if (!CanRenderClientVisuals()) return;

        if (soundKey != SoundKey.None)
        {
            SoundManager.PlayAt(soundKey, position);
        }

        if (explosionEffectPrefab != null)
        {
            GameObject fx = Instantiate(explosionEffectPrefab, position, Quaternion.identity);
            if (scale > 0.01f) fx.transform.localScale = Vector3.one * scale;
            Destroy(fx, 2.5f);
        }
    }

    [ClientRpc]
    private void LaunchMissileVisualClientRpc(
        Vector3 startPos,
        Vector3 targetPos,
        float flightDuration,
        float arcHeight,
        float lateralOffset,
        float explosionRadius,
        SoundKey launchSound,
        SoundKey impactSound)
    {
        if (!CanRenderClientVisuals()) return;

        if (launchSound != SoundKey.None)
        {
            SoundManager.PlayAt(launchSound, startPos);
        }

        BossMissileVisual.Spawn(
            startPos,
            targetPos,
            flightDuration,
            arcHeight,
            lateralOffset,
            explosionRadius,
            hostileBorderColor,
            hostileFillColor,
            explosionEffectPrefab,
            impactSound);
    }

    [ClientRpc]
    private void SetBoosterThrustersActiveClientRpc(bool active, bool playBrakeSound)
    {
        SetBoosterThrustersLocal(active, playBrakeSound);
    }

    private void SetBoosterThrustersLocal(bool active, bool playBrakeSound)
    {
        _boosterActive = active;

        if (active)
        {
            if (CanRenderClientVisuals())
            {
                EnsureBoosterParticles();
                for (int i = 0; i < _boosterParticles.Count; i++)
                {
                    if (_boosterParticles[i] != null) _boosterParticles[i].Play();
                }
            }

            if (boosterIgniteSound != SoundKey.None)
            {
                SoundManager.PlayAt(boosterIgniteSound, transform.position);
            }
            if (_boosterLoopHandle == null && boosterLoopSound != SoundKey.None)
            {
                _boosterLoopHandle = SoundManager.PlayLoopAttached(boosterLoopSound, transform);
            }
        }
        else
        {
            for (int i = 0; i < _boosterParticles.Count; i++)
            {
                if (_boosterParticles[i] != null)
                {
                    _boosterParticles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            _boosterLoopHandle?.Stop();
            _boosterLoopHandle = null;

            if (playBrakeSound && boosterBrakeSound != SoundKey.None)
            {
                SoundManager.PlayAt(boosterBrakeSound, transform.position);
            }
        }
    }

    private void EnsureBoosterParticles()
    {
        if (_boosterParticles.Count > 0 || boosterNozzlePoints == null || boosterNozzlePoints.Length == 0) return;

        if (_boosterParticleMat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _boosterParticleMat = new Material(shader) { name = "BoosterJetParticle_Mat" };
            }
        }

        for (int i = 0; i < boosterNozzlePoints.Length; i++)
        {
            Transform anchor = boosterNozzlePoints[i];
            if (anchor == null) continue;

            GameObject fxGo = new GameObject("BoosterJetFX");
            fxGo.transform.SetParent(anchor, false);

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 11.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.52f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.72f, 0.22f, 0.95f),
                new Color(0.95f, 0.32f, 0.08f, 0.85f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.14f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.85f),
                new Keyframe(0.35f, 1.15f),
                new Keyframe(1f, 0.1f)));

            ParticleSystemRenderer pr = fxGo.GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                if (_boosterParticleMat != null) pr.sharedMaterial = _boosterParticleMat;
            }

            _boosterParticles.Add(ps);
        }
    }

    private void Update()
    {
        for (int i = _activeTelegraphs.Count - 1; i >= 0; i--)
        {
            TimedTelegraph entry = _activeTelegraphs[i];
            if (entry.Indicator == null || Time.time >= entry.ExpireTime)
            {
                if (entry.Indicator != null) Destroy(entry.Indicator.gameObject);
                _activeTelegraphs.RemoveAt(i);
            }
        }
    }

    private void ClearAllTelegraphs()
    {
        for (int i = _activeTelegraphs.Count - 1; i >= 0; i--)
        {
            if (_activeTelegraphs[i].Indicator != null)
            {
                Destroy(_activeTelegraphs[i].Indicator.gameObject);
            }
        }
        _activeTelegraphs.Clear();
    }

    public override void OnNetworkDespawn()
    {
        ClearAllTelegraphs();
        if (_boosterActive || _boosterLoopHandle != null) SetBoosterThrustersLocal(false, false);
        base.OnNetworkDespawn();
    }

    private void OnDisable()
    {
        ClearAllTelegraphs();
        if (_boosterActive || _boosterLoopHandle != null) SetBoosterThrustersLocal(false, false);
    }

    public override void OnDestroy()
    {
        _boosterLoopHandle?.Stop();
        _boosterLoopHandle = null;
        if (_boosterParticleMat != null)
        {
            Destroy(_boosterParticleMat);
            _boosterParticleMat = null;
        }
        base.OnDestroy();
    }
}
