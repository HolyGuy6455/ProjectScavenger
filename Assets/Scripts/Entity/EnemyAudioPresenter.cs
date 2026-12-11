using System;
using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 적의 이동 발걸음, 주기적 울음소리 및 돌진/발구르기 스킬 효과음을 클라이언트에서 재생합니다.
/// </summary>
internal sealed class EnemyAudioPresenter
{
    private const float FootstepInterval = 0.42f;
    private const float ProctorFootstepInterval = 0.38f;
    private const float InitialFootstepDelay = 0.12f;
    private const float MinVocalInterval = 4.5f;
    private const float MaxVocalInterval = 8.5f;

    private readonly Transform _emitter;
    private readonly EnemyController _controller;
    private readonly AIBrain _brain;

    private SoundHandle _skillLoopHandle;
    private SoundHandle _treadLoopHandle;
    private float _footstepTimer;
    private float _vocalTimer;
    private SoundKey _vocalKey;
    private SoundKey _alertKey;
    private bool _isWorkerRobot;
    private bool _isProctor;
    private bool _isSecurityRobot;
    private bool _identityResolved;
    private AIAwarenessState _lastAwareness = AIAwarenessState.Unaware;

    public EnemyAudioPresenter(Transform emitterTransform, EnemyController enemyController, AIBrain brain = null)
    {
        _emitter = emitterTransform;
        _controller = enemyController;
        _brain = brain;
        Reset();
    }

    public void Reset()
    {
        StopAll();
        _footstepTimer = InitialFootstepDelay;
        _vocalTimer = UnityEngine.Random.Range(1.5f, 6.0f);
        _vocalKey = SoundKey.None;
        _alertKey = SoundKey.None;
        _isWorkerRobot = false;
        _isProctor = false;
        _isSecurityRobot = false;
        _identityResolved = false;
        _lastAwareness = AIAwarenessState.Unaware;
    }

    public void StopAll()
    {
        _skillLoopHandle?.Stop();
        _skillLoopHandle = null;
        _treadLoopHandle?.Stop();
        _treadLoopHandle = null;
    }

    public void Tick(bool isMoving, float deltaTime)
    {
        if (_emitter == null || deltaTime <= 0f) return;

        SoundKey vocalKey = ResolveVocalKey(out bool isWorkerRobot);

        if (isWorkerRobot)
        {
            if (isMoving)
            {
                if (_treadLoopHandle == null)
                {
                    _treadLoopHandle = SoundManager.PlayLoopAttached(SoundKey.WorkerRobotTread, _emitter);
                }
            }
            else if (_treadLoopHandle != null)
            {
                _treadLoopHandle.Stop();
                _treadLoopHandle = null;
            }
        }
        else if (isMoving)
        {
            _footstepTimer -= deltaTime;
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = _isProctor ? ProctorFootstepInterval : FootstepInterval;
                SoundKey footstepKey = _isProctor
                    ? SoundKey.ProctorFootstep
                    : (_isSecurityRobot ? SoundKey.SecurityRobotFootstep : SoundKey.Footstep);
                SoundManager.PlayAt(footstepKey, _emitter.position);
            }
        }
        else
        {
            _footstepTimer = InitialFootstepDelay;
        }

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

        ResolveVocalKey(out bool isWorkerRobot);

        if (EndsWithState(stateName, "Boar_ChargePrepare"))
        {
            SoundManager.PlayAt(SoundKey.BoarStomp, _emitter.position);
        }
        else if (EndsWithState(stateName, "Boar_Charge"))
        {
            _skillLoopHandle = SoundManager.PlayLoopAttached(SoundKey.BoarCharge, _emitter);
        }
        else if (isWorkerRobot)
        {
            if (EndsWithState(stateName, "Surprised"))
            {
                SoundManager.PlayAt(SoundKey.WorkerRobotSurprised, _emitter.position);
            }
            else if (EndsWithState(stateName, "Runaway"))
            {
                _skillLoopHandle = SoundManager.PlayLoopAttached(SoundKey.WorkerRobotRunaway, _emitter);
            }
            else if (EndsWithState(stateName, "Attack"))
            {
                SoundManager.PlayAt(SoundKey.WorkerRobotAttack, _emitter.position);
            }
            else if (EndsWithState(stateName, "Work"))
            {
                _skillLoopHandle = SoundManager.PlayLoopAttached(SoundKey.WorkerRobotWork, _emitter);
            }
            else if (EndsWithState(stateName, "Dance"))
            {
                _skillLoopHandle = SoundManager.PlayLoopAttached(SoundKey.WorkerRobotDance, _emitter);
            }
        }
        else if (_isProctor)
        {
            if (EndsWithState(stateName, "Slash"))
            {
                SoundManager.PlayAt(SoundKey.ProctorSlash, _emitter.position);
            }
            else if (EndsWithState(stateName, "Dash_F")
                  || EndsWithState(stateName, "Dash_B")
                  || EndsWithState(stateName, "Dash_L")
                  || EndsWithState(stateName, "Dash_R"))
            {
                SoundManager.PlayAt(SoundKey.ProctorDash, _emitter.position);
            }
        }
    }

    public void TickAwareness()
    {
        if (_emitter == null || _brain == null) return;
        ResolveVocalKey(out _);
        AIAwarenessState current = _brain.AwarenessState;
        if (current == AIAwarenessState.Spotted && _lastAwareness != AIAwarenessState.Spotted && _alertKey != SoundKey.None)
        {
            SoundManager.PlayAt(_alertKey, _emitter.position);
        }
        _lastAwareness = current;
    }

    private SoundKey ResolveVocalKey(out bool isWorkerRobot)
    {
        if (_identityResolved)
        {
            isWorkerRobot = _isWorkerRobot;
            return _vocalKey;
        }

        EnemyData data = _controller != null ? _controller.GetEnemyData() : null;
        if (data != null)
        {
            _vocalKey = MapIdentity(data.prefabName, out _isWorkerRobot, out _isProctor, out _isSecurityRobot, out _alertKey);
            _identityResolved = true;
            isWorkerRobot = _isWorkerRobot;
            return _vocalKey;
        }

        string rawName = _controller != null ? _controller.gameObject.name : _emitter.name;
        SoundKey fallbackKey = MapIdentity(CleanObjectName(rawName), out isWorkerRobot, out bool isProctor, out bool isSecurityRobot, out SoundKey alertKey);
        _isProctor = isProctor;
        _isSecurityRobot = isSecurityRobot;
        _alertKey = alertKey;
        if (DataManager.Instance != null && DataManager.Instance.IsDataLoaded)
        {
            _vocalKey = fallbackKey;
            _isWorkerRobot = isWorkerRobot;
            _identityResolved = true;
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

    private static SoundKey MapIdentity(
        string enemyKey,
        out bool isWorkerRobot,
        out bool isProctor,
        out bool isSecurityRobot,
        out SoundKey alertKey)
    {
        isWorkerRobot = !string.IsNullOrEmpty(enemyKey) && enemyKey.StartsWith("WorkerRobot", StringComparison.Ordinal);
        isProctor = string.Equals(enemyKey, "Proctor", StringComparison.Ordinal);
        isSecurityRobot = !string.IsNullOrEmpty(enemyKey) && enemyKey.StartsWith("SecurityRobot", StringComparison.Ordinal);
        bool isBossBrownie = !string.IsNullOrEmpty(enemyKey) && enemyKey.StartsWith("Boss_Brownie", StringComparison.Ordinal);

        if (string.Equals(enemyKey, "Animal_Boar", StringComparison.Ordinal))
            alertKey = SoundKey.BoarAlert;
        else if (isSecurityRobot)
            alertKey = SoundKey.SecurityRobotAlert;
        else if (isBossBrownie)
            alertKey = SoundKey.BossBrownieAlert;
        else
            alertKey = SoundKey.None;

        if (isWorkerRobot)
            return SoundKey.WorkerRobotChirp;
        if (isProctor)
            return SoundKey.ProctorScan;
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
