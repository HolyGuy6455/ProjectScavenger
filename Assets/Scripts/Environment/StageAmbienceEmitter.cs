using Scavenger.Audio;
using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Plays scene-scoped 2D/3D ambience loops or periodic 3D environmental one-shots once FMOD and the world listener are ready.
    /// </summary>
    public sealed class StageAmbienceEmitter : MonoBehaviour
    {
        public enum PlaybackMode
        {
            Loop2D,
            Loop3D,
            PeriodicOneShot3D
        }

        [SerializeField] private PlaybackMode mode = PlaybackMode.Loop3D;
        [SerializeField] private SoundKey soundKey = SoundKey.None;

        [Header("Periodic One-Shot")]
        [SerializeField, Min(0.5f)] private float minInterval = 10f;
        [SerializeField, Min(0.5f)] private float maxInterval = 20f;
        [SerializeField, Min(0f)] private float initialDelayMin = 2f;
        [SerializeField, Min(0f)] private float initialDelayMax = 8f;

        [Header("Optional Player Ring Placement")]
        [SerializeField, Min(0f)] private float spawnAroundPlayerRadiusMin = 0f;
        [SerializeField, Min(0f)] private float spawnAroundPlayerRadiusMax = 0f;

        private SoundHandle _handle;
        private float _nextRetryTime;
        private float _nextOneShotTime;

        private void OnEnable()
        {
            _nextRetryTime = 0f;
            float delayMax = Mathf.Max(initialDelayMin, initialDelayMax);
            _nextOneShotTime = Time.time + Random.Range(initialDelayMin, delayMax);
        }

        private void Update()
        {
            if (!SoundManager.IsAudioEnabled || soundKey == SoundKey.None || !SoundManager.IsInitialized)
            {
                return;
            }

            if (mode == PlaybackMode.Loop2D)
            {
                if ((_handle == null || !_handle.IsValid) && Time.time >= _nextRetryTime)
                {
                    _handle = SoundManager.PlayLoop(soundKey, SoundLifetime.Scene);
                    _nextRetryTime = Time.time + 0.35f;
                }
                return;
            }

            if (!SoundManager.IsWorldListenerReady)
            {
                return;
            }

            if (mode == PlaybackMode.Loop3D)
            {
                if ((_handle == null || !_handle.IsValid) && Time.time >= _nextRetryTime)
                {
                    _handle = SoundManager.PlayLoopAt(soundKey, transform.position, SoundLifetime.Scene);
                    _nextRetryTime = Time.time + 0.35f;
                }
                return;
            }

            if (Time.time < _nextOneShotTime)
            {
                return;
            }

            Vector3 playPos = ResolveOneShotPosition();
            SoundManager.PlayAt(soundKey, playPos);
            float intervalMax = Mathf.Max(minInterval, maxInterval);
            _nextOneShotTime = Time.time + Random.Range(minInterval, intervalMax);
        }

        private Vector3 ResolveOneShotPosition()
        {
            if (spawnAroundPlayerRadiusMax > 0f && PlayerController.LocalInstance != null)
            {
                Vector3 playerPos = PlayerController.LocalInstance.transform.position;
                float rMin = Mathf.Min(spawnAroundPlayerRadiusMin, spawnAroundPlayerRadiusMax);
                float radius = Random.Range(rMin, spawnAroundPlayerRadiusMax);
                float angle = Random.Range(0f, Mathf.PI * 2f);
                return new Vector3(
                    playerPos.x + Mathf.Cos(angle) * radius,
                    playerPos.y + 1.5f,
                    playerPos.z + Mathf.Sin(angle) * radius);
            }

            return transform.position;
        }

        private void OnDisable()
        {
            StopLoop();
        }

        private void OnDestroy()
        {
            StopLoop();
        }

        private void StopLoop()
        {
            if (_handle != null && _handle.IsValid)
            {
                _handle.Stop(false);
            }
            _handle = null;
        }
    }
}
