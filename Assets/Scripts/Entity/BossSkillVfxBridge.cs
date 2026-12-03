using System.Collections.Generic;
using Cinemachine;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 보스 스킬들의 바닥 전조 링, 충격파 폭발 이펙트, 미사일 시각 투사체를 네트워크로 동기화해 재생합니다.
/// </summary>
[DisallowMultipleComponent]
public class BossSkillVfxBridge : NetworkBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private struct TimedTelegraph
    {
        public SectorIndicator Indicator;
        public float ExpireTime;
    }

    [SerializeField] private GameObject explosionEffectPrefab;
    [SerializeField, ColorUsage(true, true)] private Color hostileBorderColor = new Color(1.85f, 0.22f, 0.14f, 0.96f);
    [SerializeField] private Color hostileFillColor = new Color(1.0f, 0.18f, 0.12f, 0.22f);

    [Header("Impact & Shake")]
    [SerializeField] private GameObject slamImpactPrefab;
    [SerializeField] private CinemachineImpulseSource impulseSource;
    [SerializeField] private Vector3 slamImpactShake = new Vector3(0.12f, -0.60f, 0.12f);
    [SerializeField] private Vector3 brakeShake = new Vector3(0.08f, -0.28f, 0.08f);
    [SerializeField] private Vector3 wallHitShake = new Vector3(0.18f, -0.45f, 0.18f);
    [SerializeField] private Vector3 missileImpactShake = new Vector3(0.06f, -0.18f, 0.06f);

    [Header("Booster Thruster VFX")]
    [SerializeField] private Transform[] boosterNozzlePoints;
    [SerializeField] private GameObject boosterJetPrefab;
    [SerializeField] private GameObject boosterPrepPrefab;
    [SerializeField] private GameObject brakeSparksPrefab;
    [SerializeField] private Transform brakeVfxPoint;
    [SerializeField] private SoundKey boosterIgniteSound = SoundKey.BossRobotBoosterIgnite;
    [SerializeField] private SoundKey boosterLoopSound = SoundKey.BossRobotBoosterLoop;
    [SerializeField] private SoundKey boosterBrakeSound = SoundKey.BossRobotBoosterBrake;

    [Header("Gatling VFX")]
    [SerializeField] private Transform gatlingFirePoint;
    [SerializeField] private Transform gatlingEjectPoint;
    [SerializeField] private Renderer gatlingBarrelRenderer;
    [SerializeField] private GameObject gatlingMuzzlePrefab;
    [SerializeField] private GameObject gatlingShellPrefab;
    [SerializeField, ColorUsage(true, true)] private Color barrelHeatColor = new Color(0.50f, 0.12f, 0.02f, 1f);
    [SerializeField, Min(0.05f)] private float barrelHeatUpRate = 0.45f;
    [SerializeField, Min(0.05f)] private float barrelCoolDownRate = 0.35f;

    [Header("Missile VFX")]
    [SerializeField] private GameObject missileLaunchPrefab;
    [SerializeField] private Material missileSmokeMaterial;

    private readonly List<TimedTelegraph> _activeTelegraphs = new List<TimedTelegraph>();
    private readonly List<ParticleSystem[]> _boosterParticleGroups = new List<ParticleSystem[]>();
    private ParticleSystem[] _gatlingMuzzleSystems;
    private ParticleSystem[] _gatlingShellSystems;
    private MaterialPropertyBlock _barrelMpb;
    private SoundHandle _boosterLoopHandle;
    private float _barrelHeat;
    private float _appliedBarrelHeat = -1f;
    private bool _boosterActive;
    private bool _gatlingFiring;

    private static bool CanRenderClientVisuals()
    {
        return !Application.isBatchMode && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
    }

    private void Awake()
    {
        if (impulseSource == null) impulseSource = GetComponent<CinemachineImpulseSource>();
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

    public void PlayBoosterPrepEffect()
    {
        if (!IsSpawned || !IsServer) return;
        PlayBoosterPrepEffectClientRpc();
    }

    public void SetBoosterThrustersActive(bool active, bool playBrakeSound = false, bool hitObstacle = false)
    {
        if (!IsSpawned || !IsServer) return;
        SetBoosterThrustersActiveClientRpc(active, playBrakeSound, hitObstacle);
    }

    public void SetGatlingFiringActive(bool active)
    {
        if (!IsSpawned || !IsServer) return;
        SetGatlingFiringActiveClientRpc(active);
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

        GameObject prefabToSpawn = slamImpactPrefab != null ? slamImpactPrefab : explosionEffectPrefab;
        SpawnOneShotVfx(prefabToSpawn, position, Quaternion.identity, scale, 2.5f);
        EmitImpulseAt(position, slamImpactShake);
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

        if (missileLaunchPrefab != null)
        {
            SpawnOneShotVfx(missileLaunchPrefab, startPos, Quaternion.LookRotation(Vector3.up), 1f, 1.5f);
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
            impactSound,
            missileSmokeMaterial,
            impulseSource,
            missileImpactShake);
    }

    [ClientRpc]
    private void PlayBoosterPrepEffectClientRpc()
    {
        if (!CanRenderClientVisuals() || boosterPrepPrefab == null || boosterNozzlePoints == null) return;

        for (int i = 0; i < boosterNozzlePoints.Length; i++)
        {
            Transform nozzle = boosterNozzlePoints[i];
            if (nozzle != null)
            {
                SpawnOneShotVfx(boosterPrepPrefab, nozzle.position, nozzle.rotation, 1f, 1.5f);
            }
        }
    }

    [ClientRpc]
    private void SetBoosterThrustersActiveClientRpc(bool active, bool playBrakeSound, bool hitObstacle)
    {
        SetBoosterThrustersLocal(active, playBrakeSound, hitObstacle);
    }

    [ClientRpc]
    private void SetGatlingFiringActiveClientRpc(bool active)
    {
        SetGatlingFiringLocal(active);
    }

    private void SetBoosterThrustersLocal(bool active, bool playBrakeSound, bool hitObstacle)
    {
        _boosterActive = active;

        if (active)
        {
            if (CanRenderClientVisuals())
            {
                EnsureBoosterParticleGroups();
                for (int i = 0; i < _boosterParticleGroups.Count; i++)
                {
                    SetParticleGroupPlaying(_boosterParticleGroups[i], true);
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
            return;
        }

        for (int i = 0; i < _boosterParticleGroups.Count; i++)
        {
            SetParticleGroupPlaying(_boosterParticleGroups[i], false);
        }

        _boosterLoopHandle?.Stop();
        _boosterLoopHandle = null;

        if (!playBrakeSound) return;

        if (boosterBrakeSound != SoundKey.None)
        {
            SoundManager.PlayAt(boosterBrakeSound, transform.position);
        }

        if (!CanRenderClientVisuals()) return;

        if (brakeSparksPrefab != null)
        {
            Vector3 sparkPos;
            Quaternion sparkRot;
            if (hitObstacle)
            {
                sparkPos = transform.position + transform.forward * 1.6f + Vector3.up * 1.1f;
                sparkRot = Quaternion.LookRotation((-transform.forward + Vector3.up * 0.35f).normalized);
            }
            else
            {
                Vector3 anchor = brakeVfxPoint != null ? brakeVfxPoint.position : transform.position;
                sparkPos = new Vector3(anchor.x, transform.position.y + 0.08f, anchor.z);
                sparkRot = Quaternion.LookRotation((transform.forward + Vector3.up * 0.25f).normalized);
            }
            SpawnOneShotVfx(brakeSparksPrefab, sparkPos, sparkRot, hitObstacle ? 1.25f : 1f, 1.5f);
        }

        EmitImpulseAt(transform.position, hitObstacle ? wallHitShake : brakeShake);
    }

    private void SetGatlingFiringLocal(bool active)
    {
        _gatlingFiring = active;
        if (!CanRenderClientVisuals() && active) return;

        if (active)
        {
            if (_gatlingMuzzleSystems == null && gatlingMuzzlePrefab != null && gatlingFirePoint != null)
            {
                _gatlingMuzzleSystems = InstantiateLoopingGroup(gatlingMuzzlePrefab, gatlingFirePoint);
            }
            if (_gatlingShellSystems == null && gatlingShellPrefab != null && gatlingEjectPoint != null)
            {
                _gatlingShellSystems = InstantiateLoopingGroup(gatlingShellPrefab, gatlingEjectPoint);
            }
        }

        SetParticleGroupPlaying(_gatlingMuzzleSystems, active);
        SetParticleGroupPlaying(_gatlingShellSystems, active);
    }

    private void EnsureBoosterParticleGroups()
    {
        if (_boosterParticleGroups.Count > 0 || boosterJetPrefab == null || boosterNozzlePoints == null) return;

        for (int i = 0; i < boosterNozzlePoints.Length; i++)
        {
            Transform anchor = boosterNozzlePoints[i];
            if (anchor == null) continue;
            _boosterParticleGroups.Add(InstantiateLoopingGroup(boosterJetPrefab, anchor));
        }
    }

    private static ParticleSystem[] InstantiateLoopingGroup(GameObject prefab, Transform parent)
    {
        GameObject fxGo = Instantiate(prefab, parent, false);
        return fxGo.GetComponentsInChildren<ParticleSystem>(true);
    }

    private static void SetParticleGroupPlaying(ParticleSystem[] group, bool play)
    {
        if (group == null) return;
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] == null) continue;
            if (play) group[i].Play(true);
            else group[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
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

        UpdateBarrelHeat();
    }

    private void UpdateBarrelHeat()
    {
        if (gatlingBarrelRenderer == null || !CanRenderClientVisuals()) return;

        float target = _gatlingFiring ? 1f : 0f;
        float rate = _gatlingFiring ? barrelHeatUpRate : barrelCoolDownRate;
        _barrelHeat = Mathf.MoveTowards(_barrelHeat, target, rate * Time.deltaTime);

        if (Mathf.Approximately(_barrelHeat, _appliedBarrelHeat)) return;
        ApplyBarrelHeat(_barrelHeat);
    }

    private void ApplyBarrelHeat(float heat)
    {
        _appliedBarrelHeat = heat;
        if (gatlingBarrelRenderer == null || !CanRenderClientVisuals()) return;

        if (_barrelMpb == null) _barrelMpb = new MaterialPropertyBlock();
        gatlingBarrelRenderer.GetPropertyBlock(_barrelMpb);
        _barrelMpb.SetColor(EmissionColorId, barrelHeatColor * heat);
        gatlingBarrelRenderer.SetPropertyBlock(_barrelMpb);
    }

    private void EmitImpulseAt(Vector3 position, Vector3 velocity)
    {
        if (impulseSource == null || !CanRenderClientVisuals() || velocity.sqrMagnitude < 0.00001f) return;
        impulseSource.GenerateImpulseAtPositionWithVelocity(position, velocity);
    }

    private static void SpawnOneShotVfx(GameObject prefab, Vector3 position, Quaternion rotation, float scale, float lifetime)
    {
        if (prefab == null || !CanRenderClientVisuals()) return;

        GameObject fx = Instantiate(prefab, position, rotation);
        if (scale > 0.01f && !Mathf.Approximately(scale, 1f))
        {
            fx.transform.localScale = Vector3.one * scale;
        }
        Destroy(fx, lifetime);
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

    private void CleanupTransientStates()
    {
        ClearAllTelegraphs();
        if (_boosterActive || _boosterLoopHandle != null) SetBoosterThrustersLocal(false, false, false);
        if (_gatlingFiring) SetGatlingFiringLocal(false);
        _barrelHeat = 0f;
        ApplyBarrelHeat(0f);
    }

    public override void OnNetworkDespawn()
    {
        CleanupTransientStates();
        base.OnNetworkDespawn();
    }

    private void OnDisable()
    {
        CleanupTransientStates();
    }

    public override void OnDestroy()
    {
        _boosterLoopHandle?.Stop();
        _boosterLoopHandle = null;
        base.OnDestroy();
    }
}
