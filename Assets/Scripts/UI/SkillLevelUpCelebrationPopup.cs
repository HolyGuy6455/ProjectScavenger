using System.Collections;
using Scavenger.Audio;
using Scavenger.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillLevelUpCelebrationPopup : MonoBehaviour
{
    private const string TitleKey = "UI_SKILL_LEVELUP_TITLE";
    private const string TitleFallback = "스킬 레벨 업!";
    private const string TapToContinueKey = "UI_COMMON_TAP_TO_CONTINUE";
    private const string TapToContinueFallback = "화면을 터치하여 계속하기";
    private const float CloseInputGuardSeconds = 0.25f;

    [Header("기존 바인딩")]
    [SerializeField] private TextMeshProUGUI levelAmount;
    [SerializeField] private Image skillIcon;
    [SerializeField] private TextMeshProUGUI skillName;
    [SerializeField] private TextMeshProUGUI skillDescription;

    [Header("화이트 배너 추가 요소")]
    [SerializeField] private Button closeButton;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI tapToContinueText;
    [SerializeField] private RectTransform bannerRect;
    [SerializeField] private RectTransform medallionRect;
    [SerializeField] private RectTransform emblemRect;

    private SkillData _currentSkillData;
    private SkillData _previousSkillData;
    private string _previewName;
    private string _previewDesc;
    private Coroutine _openAnimCoroutine;
    private float _interactableAfterTime;
    private bool _isClosing;

    private void Awake()
    {
        if (closeButton != null)
        {
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    private void OnEnable()
    {
        _isClosing = false;
        _interactableAfterTime = Time.unscaledTime + CloseInputGuardSeconds;

        LocalizationManager.OnLanguageChanged += RefreshLocalizedTexts;
        RefreshLocalizedTexts();
    }

    private void Update()
    {
        if (tapToContinueText == null || !isActiveAndEnabled) return;

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.6f);
        Color c = tapToContinueText.color;
        c.a = Mathf.Lerp(0.55f, 1.0f, pulse);
        tapToContinueText.color = c;
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= RefreshLocalizedTexts;

        if (_openAnimCoroutine != null)
        {
            StopCoroutine(_openAnimCoroutine);
            _openAnimCoroutine = null;
        }

        if (bannerRect != null) bannerRect.localScale = Vector3.one;
        if (emblemRect != null) emblemRect.localScale = Vector3.one;
        if (medallionRect != null) medallionRect.localScale = Vector3.one;

        _isClosing = false;
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
        }
    }

    public void Open(SkillData newSkillData, SkillData previousSkillData = null)
    {
        if (newSkillData == null) return;

        _currentSkillData = newSkillData;
        _previousSkillData = previousSkillData;
        _previewName = null;
        _previewDesc = null;
        _isClosing = false;
        _interactableAfterTime = Time.unscaledTime + CloseInputGuardSeconds;

        if (levelAmount != null)
        {
            LocalizedText.ApplyFont(levelAmount);
            levelAmount.text = $"LV. {newSkillData.lvl}";
        }

        if (skillIcon != null)
        {
            Sprite loadedSprite = SpriteManager.Instance != null
                ? SpriteManager.Instance.LoadSprite(newSkillData.resourceIcon)
                : null;
            skillIcon.sprite = loadedSprite;
            skillIcon.preserveAspect = true;
            skillIcon.enabled = loadedSprite != null;
        }

        if (OutGameUIManager.Instance == null)
        {
            var cg = GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
        }

        gameObject.SetActive(true);
        RefreshLocalizedTexts();
        PlayOpenAnimation();
        SoundManager.Play(SoundKey.LevelUpCelebration);
    }

    /// <summary>
    /// 에디터 미리보기 또는 테스트에서 아이콘과 텍스트를 직접 주입해 시각 상태를 확인합니다.
    /// </summary>
    public void ApplyPreview(int level, Sprite iconSprite, string nameText, string descText)
    {
        _currentSkillData = null;
        _previousSkillData = null;
        _previewName = nameText;
        _previewDesc = descText;

        if (levelAmount != null)
        {
            LocalizedText.ApplyFont(levelAmount);
            levelAmount.text = $"LV. {level}";
        }

        if (skillIcon != null)
        {
            skillIcon.sprite = iconSprite;
            skillIcon.preserveAspect = true;
            skillIcon.enabled = iconSprite != null;
        }

        var cg = GetComponent<CanvasGroup>();
        if (cg != null) cg.alpha = 1f;

        RefreshLocalizedTexts();
    }

    private void RefreshLocalizedTexts()
    {
        if (titleText != null)
        {
            LocalizedText.ApplyFont(titleText);
            titleText.text = ResolveLocalized(TitleKey, TitleFallback);
        }

        if (skillName != null)
        {
            LocalizedText.ApplyFont(skillName);
            if (_currentSkillData != null)
            {
                skillName.text = ResolveLocalized(_currentSkillData.name, _currentSkillData.name ?? string.Empty);
            }
            else if (_previewName != null)
            {
                skillName.text = _previewName;
            }
        }

        if (skillDescription != null)
        {
            LocalizedText.ApplyFont(skillDescription);
            string resolvedDesc = null;
            if (_currentSkillData != null)
            {
                string newDesc = ResolveLocalized(_currentSkillData.description, _currentSkillData.description ?? string.Empty);
                if (_previousSkillData != null)
                {
                    string prevDesc = ResolveLocalized(_previousSkillData.description, _previousSkillData.description ?? string.Empty);
                    resolvedDesc = SkillDescriptionDiffFormatter.FormatComparison(prevDesc, newDesc);
                }
                else
                {
                    resolvedDesc = newDesc;
                }
            }
            else if (_previewDesc != null)
            {
                resolvedDesc = _previewDesc;
            }

            if (resolvedDesc != null)
            {
                var trigger = KeywordRichTextFormatter.ApplyTo(skillDescription, resolvedDesc);
                trigger?.SetNonKeywordClickFallback(OnCloseClicked);
            }
        }

        if (tapToContinueText != null)
        {
            LocalizedText.ApplyFont(tapToContinueText);
            tapToContinueText.text = ResolveLocalized(TapToContinueKey, TapToContinueFallback);
        }
    }

    private static string ResolveLocalized(string keyOrText, string fallback)
    {
        if (string.IsNullOrEmpty(keyOrText))
        {
            return fallback ?? string.Empty;
        }

        if (LocalizationManager.HasKey(keyOrText))
        {
            return LocalizationManager.Get(keyOrText);
        }

        return !string.IsNullOrEmpty(fallback) ? fallback : keyOrText;
    }

    private void PlayOpenAnimation()
    {
        if (!Application.isPlaying) return;

        if (_openAnimCoroutine != null)
        {
            StopCoroutine(_openAnimCoroutine);
        }
        _openAnimCoroutine = StartCoroutine(OpenAnimationRoutine());
    }

    private IEnumerator OpenAnimationRoutine()
    {
        const float duration = 0.24f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);

            if (bannerRect != null)
            {
                bannerRect.localScale = new Vector3(1f, Mathf.Lerp(0.92f, 1f, ease), 1f);
            }

            if (emblemRect != null)
            {
                float s = Mathf.Lerp(0.85f, 1f, ease);
                emblemRect.localScale = new Vector3(s, s, 1f);
            }

            if (medallionRect != null)
            {
                // 0.82 -> 1.03 -> 1.0 부드러운 탄성 정착
                float ms = t < 0.72f
                    ? Mathf.Lerp(0.82f, 1.03f, Mathf.Clamp01(t / 0.72f))
                    : Mathf.Lerp(1.03f, 1f, Mathf.Clamp01((t - 0.72f) / 0.28f));
                medallionRect.localScale = new Vector3(ms, ms, 1f);
            }

            yield return null;
        }

        if (bannerRect != null) bannerRect.localScale = Vector3.one;
        if (emblemRect != null) emblemRect.localScale = Vector3.one;
        if (medallionRect != null) medallionRect.localScale = Vector3.one;
        _openAnimCoroutine = null;
    }

    private void OnCloseClicked()
    {
        if (_isClosing || !isActiveAndEnabled) return;
        if (Time.unscaledTime < _interactableAfterTime) return;

        _isClosing = true;
        if (OutGameUIManager.Instance != null)
        {
            OutGameUIManager.Instance.ClosePopup(gameObject);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }
}
