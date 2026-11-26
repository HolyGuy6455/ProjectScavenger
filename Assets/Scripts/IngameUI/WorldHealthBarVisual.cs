using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Flat Minimal 월드 체력바의 셰이더 머티리얼 인스턴스, 지연 잔상(Trail), 피격 플래시/흔들림,
/// 동적 체력 눈금 및 저체력 펄스 연출을 담당하는 단일 목적 비주얼 컴포넌트입니다.
/// </summary>
public class WorldHealthBarVisual : MonoBehaviour
{
    private static readonly int RectSizeId = Shader.PropertyToID("_RectSize");
    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int FillAmountId = Shader.PropertyToID("_FillAmount");
    private static readonly int TrailAmountId = Shader.PropertyToID("_TrailAmount");
    private static readonly int SegmentCountId = Shader.PropertyToID("_SegmentCount");
    private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
    private static readonly int PulseAmountId = Shader.PropertyToID("_PulseAmount");

    [Header("References")]
    [SerializeField] private Image barImage;
    [Tooltip("피격 시 미세 흔들림을 적용할 자식 RectTransform (positionContainer 자체는 LateUpdate에서 덮어쓰므로 자식을 지정)")]
    [SerializeField] private RectTransform shakeTarget;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Segment Ticks")]
    [SerializeField] private float hpPerSegment = 25f;
    [SerializeField] private int maxVisibleSegments = 10;

    [Header("Delayed Trail")]
    [SerializeField] private float trailDelay = 0.16f;
    [SerializeField] private float trailCatchupSpeed = 7.5f;

    [Header("Hit Feedback")]
    [SerializeField] private float hitFlashDuration = 0.08f;
    [SerializeField] private float minShakeAmplitude = 1.5f;
    [SerializeField] private float maxShakeAmplitude = 3.8f;
    [SerializeField] private float shakeDuration = 0.11f;

    [Header("Low HP Pulse")]
    [SerializeField, Range(0f, 1f)] private float lowHpThreshold = 0.25f;
    [SerializeField] private float lowHpPulseSpeed = 3.8f;

    [Header("Visibility")]
    [SerializeField] private bool hideWhenFull = false;
    [SerializeField] private float fadeInDuration = 0.12f;

    private Material _runtimeMaterial;
    private bool _hasCustomFillColor;
    private Color _pendingFillColor = Color.white;

    private bool _isInitialized;
    private float _fillAmount = 1f;
    private float _trailAmount = 1f;
    private float _segmentCount = 4f;

    private float _trailDelayTimer;
    private float _flashTimer;
    private float _shakeTimer;
    private float _activeShakeAmplitude;

    private Vector2 _shakeBaseAnchoredPos;
    private bool _hasCachedShakeBasePos;
    private float _currentAlpha = 1f;

    private void Awake()
    {
        EnsureMaterial();
        CacheShakeBasePosition();
    }

    private void OnEnable()
    {
        EnsureMaterial();
        CacheShakeBasePosition();
        ResetTransientEffects();
        ApplyMaterialProperties();
    }

    private void OnDisable()
    {
        ResetTransientEffects();
        RestoreShakeTargetPosition();
    }

    private void OnDestroy()
    {
        if (_runtimeMaterial != null)
        {
            Destroy(_runtimeMaterial);
            _runtimeMaterial = null;
        }
    }

    private void OnRectTransformDimensionsChange()
    {
        SyncRectSizeProperty();
    }

    /// <summary>
    /// 스폰 시점 초기 체력 설정 (잔상/플래시/흔들림 없이 즉시 동기화).
    /// </summary>
    public void Initialize(float currentHealth, float maxHealth)
    {
        EnsureMaterial();
        CacheShakeBasePosition();

        float ratio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        _fillAmount = ratio;
        _trailAmount = ratio;
        _segmentCount = ComputeSegmentCount(maxHealth);

        _trailDelayTimer = 0f;
        _flashTimer = 0f;
        _shakeTimer = 0f;
        _isInitialized = true;

        _currentAlpha = (hideWhenFull && ratio >= 0.999f) ? 0f : 1f;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = _currentAlpha;
        }

        RestoreShakeTargetPosition();
        ApplyMaterialProperties();
    }

    /// <summary>
    /// 체력 변경 시 게이지, 잔상, 피격 플래시/흔들림을 갱신합니다.
    /// </summary>
    public void SetHealth(float currentHealth, float maxHealth)
    {
        EnsureMaterial();

        float newRatio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        _segmentCount = ComputeSegmentCount(maxHealth);

        if (!_isInitialized)
        {
            Initialize(currentHealth, maxHealth);
            return;
        }

        float delta = _fillAmount - newRatio;
        _fillAmount = newRatio;

        if (delta > 0.0001f)
        {
            // 피해: 잔상은 현재 위치 이상으로 유지하고 지연 후 추적, 플래시 & 미세 흔들림 발동
            _trailAmount = Mathf.Max(_trailAmount, newRatio + delta);
            _trailDelayTimer = trailDelay;
            _flashTimer = hitFlashDuration;

            float impactStrength = Mathf.Clamp01(delta * 4f);
            _activeShakeAmplitude = Mathf.Lerp(minShakeAmplitude, maxShakeAmplitude, impactStrength);
            _shakeTimer = shakeDuration;
        }
        else if (newRatio > _trailAmount)
        {
            // 회복: 잔상도 즉시 따라 올라옴
            _trailAmount = newRatio;
            _trailDelayTimer = 0f;
        }

        ApplyMaterialProperties();
    }

    /// <summary>
    /// 체력바 메인 필 색상을 설정합니다.
    /// </summary>
    public void SetFillColor(Color color)
    {
        _hasCustomFillColor = true;
        _pendingFillColor = color;
        EnsureMaterial();

        if (_runtimeMaterial != null)
        {
            _runtimeMaterial.SetColor(FillColorId, color);
        }
    }

    private void Update()
    {
        if (!_isInitialized || _runtimeMaterial == null)
        {
            return;
        }

        bool dirty = false;

        // 1. 지연 잔상 감쇠
        if (_trailAmount > _fillAmount + 0.0005f)
        {
            if (_trailDelayTimer > 0f)
            {
                _trailDelayTimer -= Time.deltaTime;
            }
            else
            {
                _trailAmount = Mathf.Lerp(_trailAmount, _fillAmount, 1f - Mathf.Exp(-trailCatchupSpeed * Time.deltaTime));
                if (_trailAmount - _fillAmount <= 0.001f)
                {
                    _trailAmount = _fillAmount;
                }
                dirty = true;
            }
        }
        else if (!Mathf.Approximately(_trailAmount, _fillAmount))
        {
            _trailAmount = _fillAmount;
            dirty = true;
        }

        // 2. 피격 플래시 감쇠
        if (_flashTimer > 0f)
        {
            _flashTimer = Mathf.Max(0f, _flashTimer - Time.deltaTime);
            dirty = true;
        }

        // 3. 피격 미세 흔들림
        if (_shakeTimer > 0f && shakeTarget != null)
        {
            _shakeTimer = Mathf.Max(0f, _shakeTimer - Time.deltaTime);
            float t = shakeDuration > 0f ? (_shakeTimer / shakeDuration) : 0f;
            float amp = _activeShakeAmplitude * t;
            Vector2 offset = new Vector2(
                Random.Range(-amp, amp),
                Random.Range(-amp * 0.65f, amp * 0.65f));
            shakeTarget.anchoredPosition = _shakeBaseAnchoredPos + offset;

            if (_shakeTimer <= 0f)
            {
                RestoreShakeTargetPosition();
            }
        }

        // 4. 저체력 펄스
        float pulse = 0f;
        if (_fillAmount > 0.001f && _fillAmount <= lowHpThreshold)
        {
            pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * lowHpPulseSpeed * Mathf.PI);
            dirty = true;
        }

        if (dirty)
        {
            _runtimeMaterial.SetFloat(FillAmountId, _fillAmount);
            _runtimeMaterial.SetFloat(TrailAmountId, _trailAmount);
            _runtimeMaterial.SetFloat(SegmentCountId, _segmentCount);
            _runtimeMaterial.SetFloat(FlashAmountId, hitFlashDuration > 0f ? Mathf.Clamp01(_flashTimer / hitFlashDuration) : 0f);
            _runtimeMaterial.SetFloat(PulseAmountId, pulse);
        }

        // 5. 풀피 자동 숨김 / 페이드
        if (canvasGroup != null)
        {
            bool shouldHide = hideWhenFull
                && _fillAmount >= 0.999f
                && _trailAmount >= 0.999f
                && _flashTimer <= 0f;
            float targetAlpha = shouldHide ? 0f : 1f;

            if (!Mathf.Approximately(_currentAlpha, targetAlpha))
            {
                float step = fadeInDuration > 0f ? (Time.deltaTime / fadeInDuration) : 1f;
                _currentAlpha = Mathf.MoveTowards(_currentAlpha, targetAlpha, step);
                canvasGroup.alpha = _currentAlpha;
            }
        }
    }

    private void EnsureMaterial()
    {
        if (barImage == null)
        {
            return;
        }

        if (_runtimeMaterial == null)
        {
            Material sourceMat = barImage.material;
            if (sourceMat != null)
            {
                _runtimeMaterial = new Material(sourceMat)
                {
                    name = $"{sourceMat.name} (Instance)",
                    hideFlags = HideFlags.DontSave
                };
                barImage.material = _runtimeMaterial;
            }
        }

        if (_runtimeMaterial != null)
        {
            if (_hasCustomFillColor)
            {
                _runtimeMaterial.SetColor(FillColorId, _pendingFillColor);
            }
            SyncRectSizeProperty();
        }
    }

    private void SyncRectSizeProperty()
    {
        if (_runtimeMaterial == null || barImage == null)
        {
            return;
        }

        RectTransform rt = barImage.rectTransform;
        Vector2 size = rt.rect.size;
        if (size.x < 4f || size.y < 4f)
        {
            size = rt.sizeDelta;
        }

        if (size.x >= 4f && size.y >= 4f)
        {
            _runtimeMaterial.SetVector(RectSizeId, new Vector4(size.x, size.y, 0f, 0f));
        }
    }

    private void ApplyMaterialProperties()
    {
        if (_runtimeMaterial == null)
        {
            return;
        }

        _runtimeMaterial.SetFloat(FillAmountId, _fillAmount);
        _runtimeMaterial.SetFloat(TrailAmountId, _trailAmount);
        _runtimeMaterial.SetFloat(SegmentCountId, _segmentCount);
        _runtimeMaterial.SetFloat(FlashAmountId, hitFlashDuration > 0f ? Mathf.Clamp01(_flashTimer / hitFlashDuration) : 0f);
        _runtimeMaterial.SetFloat(PulseAmountId, 0f);
        SyncRectSizeProperty();
    }

    private float ComputeSegmentCount(float maxHealth)
    {
        if (maxHealth <= 0f || hpPerSegment <= 0f)
        {
            return 1f;
        }

        float step = hpPerSegment;
        int cap = Mathf.Max(2, maxVisibleSegments);

        // 보스 등 고체력 대상은 25 -> 50 -> 100 -> 250 -> 500 순으로 단위 자동 확장
        while (maxHealth / step > cap)
        {
            if (Mathf.Approximately(step, 25f)) step = 50f;
            else if (Mathf.Approximately(step, 50f)) step = 100f;
            else step *= 2f;
        }

        return Mathf.Max(1f, maxHealth / step);
    }

    private void CacheShakeBasePosition()
    {
        if (shakeTarget != null && !_hasCachedShakeBasePos)
        {
            _shakeBaseAnchoredPos = shakeTarget.anchoredPosition;
            _hasCachedShakeBasePos = true;
        }
    }

    private void ResetTransientEffects()
    {
        _flashTimer = 0f;
        _shakeTimer = 0f;
        _trailDelayTimer = 0f;
        _trailAmount = _fillAmount;
    }

    private void RestoreShakeTargetPosition()
    {
        if (shakeTarget != null && _hasCachedShakeBasePos)
        {
            shakeTarget.anchoredPosition = _shakeBaseAnchoredPos;
        }
    }
}
