using Scavenger.Audio;
using UnityEngine;

/// <summary>보스 인트로·전투 구역 진입 상태에 따라 보스 전용 BGM 재생·페이드 일시정지·재개를 제어합니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BossIntroController), typeof(Health))]
public class BossMusicController : MonoBehaviour
{
    [SerializeField] private SoundKey bossMusicKey = SoundKey.None;
    [SerializeField, Min(0f)] private float fadeInDuration = 0.5f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 1.0f;

    private BossIntroController _intro;
    private Health _health;
    private BossRoomTrigger _roomTrigger;
    private bool _activated;
    private bool _stopped;
    private bool _introShowing;
    private bool _isPlaying;
    private bool _retryPending;

    private void Awake()
    {
        _intro = GetComponent<BossIntroController>();
        _health = GetComponent<Health>();
    }

    private void OnEnable()
    {
        if (_intro != null)
        {
            _intro.OnIntroStarted += HandleIntroStarted;
            _intro.OnIntroEnded += HandleIntroEnded;
        }
        if (_health != null)
            _health.OnDeath += HandleBossDeath;
    }

    private void OnDisable()
    {
        if (_intro != null)
        {
            _intro.OnIntroStarted -= HandleIntroStarted;
            _intro.OnIntroEnded -= HandleIntroEnded;
        }
        if (_health != null)
            _health.OnDeath -= HandleBossDeath;

        StopBossMusic();
    }

    private void Update()
    {
        if (_retryPending)
            RefreshPlayback();
    }

    private void HandleIntroStarted(BossRoomTrigger trigger)
    {
        if (bossMusicKey == SoundKey.None || _health == null || _health.IsDead)
            return;

        BindRoomTrigger(trigger);
        _activated = true;
        _stopped = false;
        _introShowing = true;
        _retryPending = false;
        RefreshPlayback();
    }

    private void HandleIntroEnded()
    {
        _introShowing = false;
        RefreshPlayback();
    }

    private void HandleRoomPresenceChanged(bool _)
    {
        RefreshPlayback();
    }

    private void HandleBossDeath(DamageInfo _)
    {
        StopBossMusic();
    }

    private void BindRoomTrigger(BossRoomTrigger trigger)
    {
        if (_roomTrigger == trigger) return;
        if (_roomTrigger != null)
            _roomTrigger.LocalPlayerPresenceChanged -= HandleRoomPresenceChanged;
        _roomTrigger = trigger;
        if (_roomTrigger != null)
            _roomTrigger.LocalPlayerPresenceChanged += HandleRoomPresenceChanged;
    }

    private void RefreshPlayback()
    {
        if (!_activated || _stopped || bossMusicKey == SoundKey.None || _health == null || _health.IsDead)
        {
            _retryPending = false;
            return;
        }

        _roomTrigger?.RefreshLocalPlayerPresence();
        bool shouldPlay = _introShowing || (_roomTrigger != null && _roomTrigger.IsLocalPlayerInside);
        if (shouldPlay)
        {
            if (_isPlaying)
            {
                _retryPending = false;
                return;
            }

            if (SoundManager.PlayOrResumeMusic(bossMusicKey, gameObject.scene, fadeInDuration))
            {
                _isPlaying = true;
                _retryPending = false;
            }
            else
            {
                _retryPending = true;
            }
            return;
        }

        _retryPending = false;
        if (!_isPlaying) return;
        _isPlaying = false;
        SoundManager.PauseMusic(bossMusicKey, fadeOutDuration);
    }

    private void StopBossMusic()
    {
        BindRoomTrigger(null);
        _retryPending = false;
        if (!_activated || _stopped) return;

        _stopped = true;
        _introShowing = false;
        _isPlaying = false;
        if (bossMusicKey != SoundKey.None)
            SoundManager.FadeOutAndStopMusic(bossMusicKey, fadeOutDuration);
    }
}
