using Scavenger.Audio;
using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Drives subtle fluorescent dips or slow emergency beacon pulsing on indoor URP lights.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IndoorLightFlicker : MonoBehaviour
    {
        public enum Mode
        {
            FluorescentFlicker,
            EmergencyPulse
        }

        [SerializeField] private Mode mode = Mode.FluorescentFlicker;
        [SerializeField, Range(0.05f, 1f)] private float minMultiplier = 0.35f;
        [SerializeField, Min(0.1f)] private float speed = 1f;
        [SerializeField] private SoundKey flickerSound = SoundKey.None;
        [SerializeField, Min(0.2f)] private float flickerSoundCooldown = 2.0f;

        private Light _light;
        private float _baseIntensity;
        private float _phaseOffset;
        private bool _wasDipping;
        private float _nextSoundTime;

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (_light != null)
                _baseIntensity = _light.intensity;

            Vector3 p = transform.position;
            _phaseOffset = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f)) * 47.0f;
        }

        private void Update()
        {
            if (_light == null || !Application.isPlaying)
                return;

            float t = Time.time * speed + _phaseOffset;
            if (mode == Mode.EmergencyPulse)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(t * 2.5f);
                _light.intensity = _baseIntensity * Mathf.Lerp(minMultiplier, 1f, wave);
                return;
            }

            // Mostly steady (~92%) with occasional brief fluorescent dips
            float n0 = Mathf.PerlinNoise(t * 1.35f, _phaseOffset);
            float n1 = Mathf.PerlinNoise(t * 7.8f, _phaseOffset * 0.5f);
            bool dipping = n0 > 0.72f;
            float mult = dipping ? Mathf.Lerp(minMultiplier, 0.92f, n1) : 1f;
            _light.intensity = _baseIntensity * mult;

            if (dipping && !_wasDipping && flickerSound != SoundKey.None && Time.time >= _nextSoundTime && SoundManager.IsWorldListenerReady)
            {
                SoundManager.PlayAt(flickerSound, transform.position);
                _nextSoundTime = Time.time + flickerSoundCooldown;
            }
            _wasDipping = dipping;
        }
    }
}
