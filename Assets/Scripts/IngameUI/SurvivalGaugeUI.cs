using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 선택된 캐릭터의 체력/배고픔/목마름 게이지를 UI(Image Fill Amount 및 수치 Text)에 표시해주는 컴포넌트입니다.
/// </summary>
public class SurvivalGaugeUI : MonoBehaviour
{
    public enum GaugeTextFormat
    {
        Percentage,
        CurrentSlashMax,
        CurrentOnly
    }

    [Header("Health UI")]
    [Tooltip("체력을 표시할 Image (Image Type: Filled)")]
    [SerializeField] private Image healthFillImage;
    [Tooltip("체력 수치를 표시할 텍스트 (선택사항)")]
    [SerializeField] private TextMeshProUGUI healthValueText;

    [Header("Hunger UI")]
    [Tooltip("배고픔을 표시할 Image (Image Type: Filled)")]
    [SerializeField] private Image hungerFillImage;
    [Tooltip("배고픔 퍼센트를 표시할 텍스트 (선택사항)")]
    [SerializeField] private TextMeshProUGUI hungerPercentageText;

    [Header("Thirst UI")]
    [Tooltip("현재 목마름을 표시할 Image (Image Type: Filled)")]
    [SerializeField] private Image thirstFillImage;
    [Tooltip("목마름 최대치(상한)를 뒤에 어두운 색으로 표시할 Image (Image Type: Filled)")]
    [SerializeField] private Image thirstMaxCapFillImage;
    [Tooltip("목마름 퍼센트를 표시할 텍스트 (선택사항)")]
    [SerializeField] private TextMeshProUGUI thirstPercentageText;

    [Header("Text Format")]
    [SerializeField] private GaugeTextFormat healthTextFormat = GaugeTextFormat.CurrentSlashMax;
    [SerializeField] private GaugeTextFormat hungerTextFormat = GaugeTextFormat.Percentage;
    [SerializeField] private GaugeTextFormat thirstTextFormat = GaugeTextFormat.Percentage;

    private void OnEnable()
    {
        SubscribeEvents();
        RefreshCurrentCharacterGauges();
    }

    private void Start()
    {
        // OnEnable에서 CharacterStateManager가 아직 초기화되지 않았을 경우를 대비해 Start에서도 구독
        SubscribeEvents();
        RefreshCurrentCharacterGauges();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void SubscribeEvents()
    {
        if (CharacterStateManager.Instance == null) return;

        CharacterStateManager.Instance.OnCharacterHealthChanged -= UpdateHealthBar;
        CharacterStateManager.Instance.OnCharacterHungerChanged -= UpdateHungerBar;
        CharacterStateManager.Instance.OnCharacterThirstChanged -= UpdateThirstBar;
        CharacterStateManager.Instance.OnCharacterChanged -= HandleCharacterChanged;

        CharacterStateManager.Instance.OnCharacterHealthChanged += UpdateHealthBar;
        CharacterStateManager.Instance.OnCharacterHungerChanged += UpdateHungerBar;
        CharacterStateManager.Instance.OnCharacterThirstChanged += UpdateThirstBar;
        CharacterStateManager.Instance.OnCharacterChanged += HandleCharacterChanged;
    }

    private void UnsubscribeEvents()
    {
        if (CharacterStateManager.Instance == null) return;

        CharacterStateManager.Instance.OnCharacterHealthChanged -= UpdateHealthBar;
        CharacterStateManager.Instance.OnCharacterHungerChanged -= UpdateHungerBar;
        CharacterStateManager.Instance.OnCharacterThirstChanged -= UpdateThirstBar;
        CharacterStateManager.Instance.OnCharacterChanged -= HandleCharacterChanged;
    }

    private void HandleCharacterChanged(CharData charData)
    {
        RefreshCurrentCharacterGauges();
    }

    public void RefreshCurrentCharacterGauges()
    {
        if (CharacterStateManager.Instance == null) return;

        int charId = CharacterStateManager.Instance.CurrentCharId;
        if (charId <= 0 && CharacterStateManager.Instance.CurrentCharData != null)
        {
            charId = CharacterStateManager.Instance.CurrentCharData.id;
        }
        if (charId <= 0) return;

        CharacterState state = CharacterStateManager.Instance.GetState(charId);
        if (state == null) return;

        UpdateHealthBar(charId, state.currentHealth, state.maxHealth);
        UpdateHungerBar(charId, state.currentHunger, state.maxHunger);
        UpdateThirstBar(charId, state.currentThirst, state.currentMaxThirst, state.maxThirst);
    }

    private bool ShouldIgnoreCharacterEvent(int charId)
    {
        return CharacterStateManager.Instance != null
            && CharacterStateManager.Instance.CurrentCharId > 0
            && charId != CharacterStateManager.Instance.CurrentCharId;
    }

    private void UpdateHealthBar(int charId, float currentHealth, float maxHealth)
    {
        if (ShouldIgnoreCharacterEvent(charId)) return;

        float ratio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        if (healthFillImage != null)
        {
            healthFillImage.fillAmount = ratio;
        }

        if (healthValueText != null)
        {
            healthValueText.text = FormatGaugeText(currentHealth, maxHealth, ratio, healthTextFormat);
        }
    }

    private void UpdateHungerBar(int charId, float currentHunger, float maxHunger)
    {
        if (ShouldIgnoreCharacterEvent(charId)) return;

        float ratio = maxHunger > 0f ? Mathf.Clamp01(currentHunger / maxHunger) : 0f;
        if (hungerFillImage != null)
        {
            hungerFillImage.fillAmount = ratio;
        }

        if (hungerPercentageText != null)
        {
            hungerPercentageText.text = FormatGaugeText(currentHunger, maxHunger, ratio, hungerTextFormat);
        }
    }

    private void UpdateThirstBar(int charId, float currentThirst, float currentMaxThirst, float maxThirst)
    {
        if (ShouldIgnoreCharacterEvent(charId)) return;

        float currentRatio = maxThirst > 0f ? Mathf.Clamp01(currentThirst / maxThirst) : 0f;
        float capRatio = maxThirst > 0f ? Mathf.Clamp01(currentMaxThirst / maxThirst) : 0f;

        if (thirstFillImage != null)
        {
            thirstFillImage.fillAmount = currentRatio;
        }

        if (thirstMaxCapFillImage != null)
        {
            thirstMaxCapFillImage.fillAmount = capRatio;
        }

        if (thirstPercentageText != null)
        {
            thirstPercentageText.text = FormatGaugeText(currentMaxThirst, maxThirst, capRatio, thirstTextFormat);
        }
    }

    private static string FormatGaugeText(float current, float max, float ratio, GaugeTextFormat format)
    {
        switch (format)
        {
            case GaugeTextFormat.CurrentSlashMax:
                int curInt = current <= 0f ? 0 : Mathf.CeilToInt(current);
                int maxInt = Mathf.RoundToInt(Mathf.Max(0f, max));
                return $"{curInt} / {maxInt}";
            case GaugeTextFormat.CurrentOnly:
                return $"{(current <= 0f ? 0 : Mathf.CeilToInt(current))}";
            default:
                return $"{Mathf.RoundToInt(ratio * 100f)}%";
        }
    }
}
