using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 적의 AIBrain 경계 상태에 따라 전조등(Spot Light) 색상을 전환하고,
/// 사망 시 깜빡임 후 소등하는 범용 전조등 컨트롤러입니다.
/// </summary>
public class EnemyHeadlightController : MonoBehaviour
{
    [Header("Headlight")]
    [SerializeField] private Light headlight;
    [SerializeField, Min(0f)] private float baseIntensity = 95f;
    [SerializeField] private Color unawareColor = new Color(0.75f, 1.0f, 0.92f, 1f);
    [SerializeField] private Color suspiciousColor = new Color(1.0f, 0.72f, 0.22f, 1f);
    [SerializeField] private Color spottedColor = new Color(1.0f, 0.22f, 0.16f, 1f);
    [SerializeField, Min(0.1f)] private float colorLerpSpeed = 8f;
    [SerializeField, Min(0.05f)] private float deathFadeDuration = 0.6f;
    [SerializeField, Min(0.1f)] private float spottedIntensityMultiplier = 1.25f;
    [SerializeField, Range(0f, 0.9f)] private float spottedPulseAmplitude = 0.35f;
    [SerializeField, Min(0f)] private float spottedPulseSpeed = 10f;

    [Header("Audio")]
    [SerializeField] private SoundKey spottedSound = SoundKey.None;

    private AIBrain _brain;
    private Health _health;
    private float _deathElapsed;
    private bool _wasDead;
    private AIAwarenessState _lastAwareness = AIAwarenessState.Unaware;

    private void Awake()
    {
        _brain = GetComponentInParent<AIBrain>();
        _health = GetComponentInParent<Health>();
        ApplyInitialState();
    }

    private void OnEnable()
    {
        _deathElapsed = 0f;
        _wasDead = false;
        _lastAwareness = AIAwarenessState.Unaware;
        ApplyInitialState();
    }

    private void Update()
    {
        if (headlight == null || Application.isBatchMode) return;

        if (_health != null && _health.IsDead)
        {
            UpdateDeathFade();
            return;
        }

        _wasDead = false;
        _deathElapsed = 0f;

        AIAwarenessState currentAwareness = _brain != null ? _brain.AwarenessState : AIAwarenessState.Unaware;
        if (currentAwareness == AIAwarenessState.Spotted && _lastAwareness != AIAwarenessState.Spotted && spottedSound != SoundKey.None)
        {
            SoundManager.PlayAt(spottedSound, transform.position);
        }
        _lastAwareness = currentAwareness;

        Color targetColor = ResolveStateColor();
        float targetIntensity = baseIntensity;
        if (currentAwareness == AIAwarenessState.Spotted)
        {
            float pulse = spottedPulseAmplitude > 0f && spottedPulseSpeed > 0f
                ? 1f + Mathf.Sin(Time.time * spottedPulseSpeed) * spottedPulseAmplitude
                : 1f;
            targetIntensity = baseIntensity * spottedIntensityMultiplier * pulse;
        }

        headlight.color = Color.Lerp(headlight.color, targetColor, Time.deltaTime * colorLerpSpeed);
        headlight.intensity = Mathf.Lerp(headlight.intensity, targetIntensity, Time.deltaTime * colorLerpSpeed);
        headlight.enabled = headlight.intensity > 0.01f;
    }

    private void ApplyInitialState()
    {
        if (headlight == null || Application.isBatchMode) return;
        headlight.color = ResolveStateColor();
        headlight.intensity = baseIntensity;
        headlight.enabled = baseIntensity > 0.01f;
    }

    private Color ResolveStateColor()
    {
        if (_brain == null) return unawareColor;

        switch (_brain.AwarenessState)
        {
            case AIAwarenessState.Suspicious:
                return suspiciousColor;
            case AIAwarenessState.Spotted:
                return spottedColor;
            default:
                return unawareColor;
        }
    }

    private void UpdateDeathFade()
    {
        if (!_wasDead)
        {
            _wasDead = true;
            _deathElapsed = 0f;
        }

        _deathElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_deathElapsed / Mathf.Max(0.05f, deathFadeDuration));
        if (t >= 1f)
        {
            headlight.intensity = 0f;
            headlight.enabled = false;
            return;
        }

        // 전력 차단 직전 짧은 깜빡임 후 서서히 소등합니다.
        float flicker = t < 0.35f ? (Mathf.Sin(t * 75f) > -0.25f ? 1f : 0.15f) : 1f;
        float fade = 1f - t;
        headlight.intensity = baseIntensity * fade * flicker;
        headlight.enabled = headlight.intensity > 0.01f;
    }
}
