using Scavenger.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>보스방 안에 있을 때 화면 상단 중앙에 보스 이름, 체력, 무력화 게이지를 표시합니다.</summary>
[DisallowMultipleComponent]
public class BossHealthBarUI : MonoBehaviour
{
    private static readonly int RectSizeId = Shader.PropertyToID("_RectSize");
    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int FillAmountId = Shader.PropertyToID("_FillAmount");
    private static readonly int TrailAmountId = Shader.PropertyToID("_TrailAmount");
    private static readonly int PulseAmountId = Shader.PropertyToID("_PulseAmount");

    [Header("References")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TextMeshProUGUI bossNameText;
    [SerializeField] private WorldHealthBarVisual hpBarVisual;
    [SerializeField] private TextMeshProUGUI hpValueText;
    [SerializeField] private GameObject staggerContainer;
    [SerializeField] private Image staggerFillImage;

    [Header("Stagger Colors")]
    [SerializeField] private Color staggerNormalColor = new Color(0.95f, 0.72f, 0.16f, 1f);
    [SerializeField] private Color staggerGroggyColorA = new Color(1.0f, 0.36f, 0.12f, 1f);
    [SerializeField] private Color staggerGroggyColorB = new Color(1.0f, 0.76f, 0.25f, 1f);

    [Header("Timing")]
    [SerializeField, Min(0.5f)] private float fadeSpeed = 4.5f;
    [SerializeField, Min(0f)] private float deathHoldDuration = 0.9f;

    private TMP_FontAsset _baseNameFont;
    private Material _staggerRuntimeMaterial;
    private BossIntroController _bossIntro;
    private BossRoomTrigger _roomTrigger;
    private EnemyController _bossEnemy;
    private Health _bossHealth;
    private EnemyGroggyController _bossGroggy;

    private bool _deathPending;
    private float _deathTimer;

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (bossNameText != null)
            _baseNameFont = bossNameText.font;

        EnsureStaggerMaterial();
        BossIntroController.AnyBossEncounterStarted += HandleBossEncounterStarted;

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }
    }

    private void OnDestroy()
    {
        BossIntroController.AnyBossEncounterStarted -= HandleBossEncounterStarted;
        UnbindBoss();

        if (_staggerRuntimeMaterial != null)
        {
            Destroy(_staggerRuntimeMaterial);
            _staggerRuntimeMaterial = null;
        }
    }

    private void OnEnable()
    {
        LocalizationManager.OnLanguageChanged += HandleLanguageChanged;

        if (_bossHealth == null && BossIntroController.ActiveEncounterBoss != null)
        {
            Health activeHealth = BossIntroController.ActiveEncounterBoss.GetComponent<Health>();
            if (activeHealth != null && !activeHealth.IsDead)
                BindBoss(BossIntroController.ActiveEncounterBoss, BossIntroController.ActiveEncounterTrigger);
        }
        else if (_bossHealth != null)
        {
            if (staggerContainer != null)
                staggerContainer.SetActive(_bossGroggy != null);
            RefreshBossName();
            ApplyHealth(_bossHealth.CurrentHealth, _bossHealth.MaxHealth, snapTrail: true);
            RefreshStagger();
        }
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
    }

    private void HandleBossEncounterStarted(BossIntroController intro, BossRoomTrigger trigger)
    {
        if (intro == null) return;
        BindBoss(intro, trigger);
    }

    private void BindBoss(BossIntroController intro, BossRoomTrigger trigger)
    {
        UnbindBoss();

        _bossIntro = intro;
        _roomTrigger = trigger;
        _bossEnemy = intro.GetComponent<EnemyController>();
        _bossHealth = intro.GetComponent<Health>();
        _bossGroggy = intro.GetComponent<EnemyGroggyController>();

        if (_bossHealth == null) return;

        _bossHealth.OnHealthChanged += HandleHealthChanged;
        _bossHealth.OnDeath += HandleDeath;

        if (_bossGroggy != null)
        {
            _bossGroggy.OnStaggerChanged += HandleStaggerChanged;
            _bossGroggy.OnGroggyStarted += HandleGroggyChanged;
            _bossGroggy.OnGroggyEnded += HandleGroggyChanged;
        }

        if (staggerContainer != null)
            staggerContainer.SetActive(_bossGroggy != null);

        RefreshBossName();
        ApplyHealth(_bossHealth.CurrentHealth, _bossHealth.MaxHealth, snapTrail: true);
        RefreshStagger();

        _deathPending = false;
        _deathTimer = 0f;
    }

    private void UnbindBoss()
    {
        if (_bossHealth != null)
        {
            _bossHealth.OnHealthChanged -= HandleHealthChanged;
            _bossHealth.OnDeath -= HandleDeath;
        }
        if (_bossGroggy != null)
        {
            _bossGroggy.OnStaggerChanged -= HandleStaggerChanged;
            _bossGroggy.OnGroggyStarted -= HandleGroggyChanged;
            _bossGroggy.OnGroggyEnded -= HandleGroggyChanged;
        }

        _bossIntro = null;
        _roomTrigger = null;
        _bossEnemy = null;
        _bossHealth = null;
        _bossGroggy = null;
        _deathPending = false;
        _deathTimer = 0f;
    }

    private void HandleLanguageChanged()
    {
        RefreshBossName();
    }

    private void RefreshBossName()
    {
        if (bossNameText == null || _bossIntro == null) return;

        EnemyData data = _bossEnemy != null ? _bossEnemy.GetEnemyData() : null;
        string resolvedName = (data != null && !string.IsNullOrEmpty(data.name))
            ? LocalizationManager.Get(data.name)
            : _bossIntro.name.Replace("(Clone)", "").Trim();

        bossNameText.text = resolvedName;

        if (_baseNameFont != null)
        {
            TMP_FontAsset font = LocalizationManager.ResolveFont(_baseNameFont, LocalizationManager.CurrentLanguage);
            if (font != null)
                bossNameText.font = font;
        }
    }

    private void HandleHealthChanged(float current, float max)
    {
        ApplyHealth(current, max, snapTrail: false);
    }

    private void HandleDeath(DamageInfo _)
    {
        if (_bossHealth != null)
            ApplyHealth(0f, _bossHealth.MaxHealth, snapTrail: false);
        _deathPending = true;
        _deathTimer = deathHoldDuration;
    }

    private void HandleStaggerChanged(float _, float __) => RefreshStagger();
    private void HandleGroggyChanged() => RefreshStagger();

    private void ApplyHealth(float current, float max, bool snapTrail)
    {
        float safeMax = Mathf.Max(1f, max);

        if (hpBarVisual != null)
        {
            if (snapTrail)
                hpBarVisual.Initialize(current, safeMax);
            else
                hpBarVisual.SetHealth(current, safeMax);
        }

        int displayCur = current <= 0f ? 0 : Mathf.Max(1, Mathf.CeilToInt(current));
        int displayMax = Mathf.Max(1, Mathf.CeilToInt(safeMax));
        if (hpValueText != null)
            hpValueText.text = $"{displayCur} / {displayMax}";
    }

    private void RefreshStagger()
    {
        if (_bossGroggy == null || staggerFillImage == null) return;

        EnsureStaggerMaterial();

        bool isGroggy = _bossGroggy.IsGroggy;
        float ratio = isGroggy ? 1f : _bossGroggy.StaggerNormalized;
        float pulse = isGroggy ? (Mathf.Sin(Time.unscaledTime * 8f) + 1f) * 0.5f : 0f;
        Color color = isGroggy ? Color.Lerp(staggerGroggyColorA, staggerGroggyColorB, pulse) : staggerNormalColor;

        if (_staggerRuntimeMaterial != null)
        {
            _staggerRuntimeMaterial.SetFloat(FillAmountId, ratio);
            _staggerRuntimeMaterial.SetFloat(TrailAmountId, ratio);
            _staggerRuntimeMaterial.SetColor(FillColorId, color);
            _staggerRuntimeMaterial.SetFloat(PulseAmountId, pulse);

            RectTransform rt = staggerFillImage.rectTransform;
            Vector2 size = rt.rect.size;
            if (size.x < 4f || size.y < 4f)
                size = rt.sizeDelta;
            if (size.x >= 4f && size.y >= 4f)
                _staggerRuntimeMaterial.SetVector(RectSizeId, new Vector4(size.x, size.y, 0f, 0f));
        }
        else
        {
            staggerFillImage.fillAmount = ratio;
            staggerFillImage.color = color;
        }
    }

    private void EnsureStaggerMaterial()
    {
        if (_staggerRuntimeMaterial != null || staggerFillImage == null) return;

        Material sourceMat = staggerFillImage.material;
        if (sourceMat != null && sourceMat.HasProperty(FillAmountId))
        {
            _staggerRuntimeMaterial = new Material(sourceMat)
            {
                name = $"{sourceMat.name} (Instance)",
                hideFlags = HideFlags.DontSave
            };
            staggerFillImage.material = _staggerRuntimeMaterial;
        }
    }

    private void Update()
    {
        if (canvasGroup == null) return;

        float dt = Time.unscaledDeltaTime;

        if (_bossHealth == null)
        {
            if (_bossIntro != null)
                UnbindBoss();
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, fadeSpeed * dt);
            return;
        }

        if (_deathPending)
        {
            _deathTimer -= dt;
            float targetAlpha = (_deathTimer > 0f && _roomTrigger != null && _roomTrigger.IsLocalPlayerInside) ? 1f : 0f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, fadeSpeed * dt);
            if (_deathTimer <= 0f && canvasGroup.alpha <= 0.001f)
            {
                UnbindBoss();
                return;
            }
        }
        else
        {
            bool shouldShow = !_bossHealth.IsDead
                && (_bossIntro == null || !_bossIntro.IsIntroActive)
                && _roomTrigger != null
                && _roomTrigger.IsLocalPlayerInside;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, shouldShow ? 1f : 0f, fadeSpeed * dt);
        }

        if (_bossGroggy != null && _bossGroggy.IsGroggy)
            RefreshStagger();
    }
}
