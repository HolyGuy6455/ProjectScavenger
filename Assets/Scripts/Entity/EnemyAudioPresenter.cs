using System;
using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 적의 이동 발걸음, 주기적 울음소리 및 돌진/발구르기 스킬 효과음을 클라이언트에서 재생합니다.
/// </summary>
internal sealed class EnemyAudioPresenter
{
    private const float FootstepInterval = 0.42f;
    private const float InitialFootstepDelay = 0.12f;
    private const float MinVocalInterval = 4.5f;
    private const float MaxVocalInterval = 8.5f;

    private readonly Transform _emitter;
    private readonly EnemyController _controller;

    private SoundHandle _chargeLoopHandle;
    private float _footstepTimer;
    private float _vocalTimer;
    private SoundKey _vocalKey;
    private bool _vocalKeyResolved;

    public EnemyAudioPresenter(Transform emitterTransform, EnemyController enemyController)
    {
        _emitter = emitterTransform;
        _controller = enemyController;
        Reset();
    }

    public void Reset()
    {
        StopAll();
        _footstepTimer = InitialFootstepDelay;
        _vocalTimer = UnityEngine.Random.Range(1.5f, 6.0f);
        _vocalKey = SoundKey.None;
        _vocalKeyResolved = false;
    }

    public void StopAll()
    {
        _chargeLoopHandle?.Stop();
        _chargeLoopHandle = null;
    }

    public void Tick(bool isMoving, float deltaTime)
    {
        if (_emitter == null || deltaTime <= 0f) return;

        if (isMoving)
        {
            _footstepTimer -= deltaTime;
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = FootstepInterval;
                SoundManager.PlayAt(SoundKey.Footstep, _emitter.position);
            }
        }
        else
        {
            _footstepTimer = InitialFootstepDelay;
        }

        SoundKey vocalKey = ResolveVocalKey();
        if (vocalKey != SoundKey.None)
        {
            _vocalTimer -= deltaTime;
            if (_vocalTimer <= 0f)
            {
                _vocalTimer = UnityEngine.Random.Range(MinVocalInterval, MaxVocalInterval);
                SoundManager.PlayAt(vocalKey, _emitter.position);
            }
        }
    }

    public void OnSkillAnimationStarted(string stateName)
    {
        StopAll();
        if (_emitter == null || string.IsNullOrEmpty(stateName)) return;

        if (EndsWithState(stateName, "Boar_ChargePrepare"))
        {
            SoundManager.PlayAt(SoundKey.BoarStomp, _emitter.position);
        }
        else if (EndsWithState(stateName, "Boar_Charge"))
        {
            _chargeLoopHandle = SoundManager.PlayLoopAttached(SoundKey.BoarCharge, _emitter);
        }
    }

    private SoundKey ResolveVocalKey()
    {
        if (_vocalKeyResolved) return _vocalKey;

        EnemyData data = _controller != null ? _controller.GetEnemyData() : null;
        if (data != null)
        {
            _vocalKey = MapVocalKey(data.prefabName);
            _vocalKeyResolved = true;
            return _vocalKey;
        }

        string rawName = _controller != null ? _controller.gameObject.name : _emitter.name;
        SoundKey fallbackKey = MapVocalKey(CleanObjectName(rawName));
        if (DataManager.Instance != null && DataManager.Instance.IsDataLoaded)
        {
            _vocalKey = fallbackKey;
            _vocalKeyResolved = true;
        }
        return fallbackKey;
    }

    private static string CleanObjectName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return string.Empty;
        string trimmed = rawName.Replace("(Clone)", "").Trim();
        int spaceIndex = trimmed.IndexOf(' ');
        return spaceIndex > 0 ? trimmed.Substring(0, spaceIndex) : trimmed;
    }

    private static SoundKey MapVocalKey(string enemyKey)
    {
        if (string.Equals(enemyKey, "Animal_Rooster", StringComparison.Ordinal))
            return SoundKey.ChickenCluck;
        if (string.Equals(enemyKey, "Animal_Boar", StringComparison.Ordinal))
            return SoundKey.BoarGrunt;
        return SoundKey.None;
    }

    private static bool EndsWithState(string stateName, string target)
    {
        return string.Equals(stateName, target, StringComparison.Ordinal)
            || stateName.EndsWith("." + target, StringComparison.Ordinal);
    }
}
