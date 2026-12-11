using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 현재 조작 중인 캐릭터의 체력이 임계치 이하일 때 전용 글로벌 Volume의 채도 오버라이드를 서서히 적용합니다.
/// </summary>
[RequireComponent(typeof(Volume))]
public class LowHealthVisualFeedback : MonoBehaviour
{
    [Header("Threshold & Desaturation")]
    [SerializeField, Range(0.01f, 1f)] private float lowHealthThreshold = 0.4f;
    [SerializeField, Range(0f, 1f)] private float maxDesaturationWeight = 1f;
    [SerializeField, Range(-100f, 0f)] private float targetSaturation = -100f;
    [SerializeField] private float smoothSpeed = 6f;
    [SerializeField] private AnimationCurve intensityCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    [SerializeField] private float volumePriority = 100f;

    private Volume _overlayVolume;
    private VolumeProfile _runtimeProfile;
    private CharacterStateManager _subscribedManager;
    private float _targetWeight;

    private void Awake()
    {
        _overlayVolume = GetComponent<Volume>();
        _overlayVolume.isGlobal = true;
        _overlayVolume.priority = volumePriority;
        _overlayVolume.weight = 0f;

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        ColorAdjustments colorAdjustments = _runtimeProfile.Add<ColorAdjustments>(false);
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.saturation.value = targetSaturation;

        _overlayVolume.profile = _runtimeProfile;
    }

    private void OnEnable()
    {
        SubscribeEvents();
        RefreshFromCurrentCharacter();
    }

    private void Start()
    {
        SubscribeEvents();
        RefreshFromCurrentCharacter();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
        _targetWeight = 0f;
        if (_overlayVolume != null)
        {
            _overlayVolume.weight = 0f;
        }
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
        if (_runtimeProfile != null)
        {
            Destroy(_runtimeProfile);
            _runtimeProfile = null;
        }
    }

    private void Update()
    {
        if (_overlayVolume == null) return;

        if (Mathf.Approximately(_overlayVolume.weight, _targetWeight))
        {
            _overlayVolume.weight = _targetWeight;
            return;
        }

        float t = smoothSpeed > 0f ? 1f - Mathf.Exp(-smoothSpeed * Time.unscaledDeltaTime) : 1f;
        _overlayVolume.weight = Mathf.Lerp(_overlayVolume.weight, _targetWeight, t);
        if (Mathf.Abs(_overlayVolume.weight - _targetWeight) < 0.001f)
        {
            _overlayVolume.weight = _targetWeight;
        }
    }

    /// <summary>
    /// 체력 비율(0~1)에 대응하는 최종 디새츄레이션 Volume 가중치를 계산합니다.
    /// </summary>
    public float EvaluateWeightForHealthRatio(float hpRatio)
    {
        float clampedRatio = Mathf.Clamp01(hpRatio);
        if (lowHealthThreshold <= 0f || clampedRatio >= lowHealthThreshold)
        {
            return 0f;
        }

        float severity = Mathf.Clamp01((lowHealthThreshold - clampedRatio) / lowHealthThreshold);
        float curved = intensityCurve != null ? intensityCurve.Evaluate(severity) : severity;
        return Mathf.Clamp01(curved) * Mathf.Clamp01(maxDesaturationWeight);
    }

    private void SubscribeEvents()
    {
        CharacterStateManager manager = CharacterStateManager.Instance;
        if (manager == null) return;

        if (_subscribedManager != null && _subscribedManager != manager)
        {
            UnsubscribeEvents();
        }

        _subscribedManager = manager;
        _subscribedManager.OnCharacterHealthChanged -= HandleCharacterHealthChanged;
        _subscribedManager.OnCharacterChanged -= HandleCharacterChanged;
        _subscribedManager.OnCharacterHealthChanged += HandleCharacterHealthChanged;
        _subscribedManager.OnCharacterChanged += HandleCharacterChanged;
    }

    private void UnsubscribeEvents()
    {
        if (_subscribedManager == null) return;

        _subscribedManager.OnCharacterHealthChanged -= HandleCharacterHealthChanged;
        _subscribedManager.OnCharacterChanged -= HandleCharacterChanged;
        _subscribedManager = null;
    }

    private void HandleCharacterChanged(CharData charData)
    {
        RefreshFromCurrentCharacter();
    }

    private void HandleCharacterHealthChanged(int charId, float currentHealth, float currentMaxHealth, float maxHealth)
    {
        if (_subscribedManager != null && _subscribedManager.CurrentCharId > 0 && charId != _subscribedManager.CurrentCharId)
        {
            return;
        }

        UpdateTargetFromHealth(currentHealth, maxHealth);
    }

    private void RefreshFromCurrentCharacter()
    {
        if (_subscribedManager == null)
        {
            _targetWeight = 0f;
            return;
        }

        int charId = _subscribedManager.CurrentCharId;
        if (charId <= 0 && _subscribedManager.CurrentCharData != null)
        {
            charId = _subscribedManager.CurrentCharData.id;
        }

        if (charId <= 0)
        {
            _targetWeight = 0f;
            return;
        }

        CharacterState state = _subscribedManager.GetState(charId);
        if (state == null)
        {
            _targetWeight = 0f;
            return;
        }

        UpdateTargetFromHealth(state.currentHealth, state.maxHealth);
    }

    private void UpdateTargetFromHealth(float currentHealth, float maxHealth)
    {
        if (maxHealth <= 0f)
        {
            _targetWeight = 0f;
            return;
        }

        _targetWeight = EvaluateWeightForHealthRatio(currentHealth / maxHealth);
    }
}
