using System;
using System.Collections;
using Scavenger.Audio;
using Scavenger.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CharacterLevelUpCelebrationPopup : MonoBehaviour
{
    private const string TitleKey = "UI_CHAR_LEVELUP_TITLE";
    private const string TitleFallback = "레벨 업!";
    private const string SubtitleKey = "UI_CHAR_LEVELUP_SUBTITLE";
    private const string SubtitleFallback = "성장 완료";
    private const string TapToContinueKey = "UI_COMMON_TAP_TO_CONTINUE";
    private const string TapToContinueFallback = "화면을 터치하여 계속하기";
    private const float CloseInputGuardSeconds = 0.25f;

    [Header("기존 바인딩")]
    [SerializeField] private TextMeshProUGUI levelAmount;
    [SerializeField] private Image characterStandingImage;
    [SerializeField] private Button closeButton;

    [Header("화이트 배너 추가 요소")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI subtitleText;
    [SerializeField] private TextMeshProUGUI tapToContinueText;
    [SerializeField] private GameObject statDeltaRoot;
    [SerializeField] private TextMeshProUGUI statDeltaText;
    [SerializeField] private RectTransform bannerRect;
    [SerializeField] private RectTransform characterRect;
    [SerializeField] private RectTransform emblemRect;

    private CharData _currentCharData;
    private string _previewCharName;
    private string _previewStatDelta;
    private int _previousLevel = -1;
    private int _newLevel = -1;
    private Action _onCloseCallback;
    private Coroutine _openAnimCoroutine;
    private Vector2 _baseCharacterPos;
    private bool _hasBaseCharacterPos;
    private float _interactableAfterTime;
    private bool _isClosing;

    private void Awake()
    {
        if (characterRect != null)
        {
            _baseCharacterPos = characterRect.anchoredPosition;
            _hasBaseCharacterPos = true;
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    private void OnEnable()
    {
        _isClosing = false;
        _interactableAfterTime = Time.unscaledTime + CloseInputGuardSeconds;

        if (!_hasBaseCharacterPos && characterRect != null)
        {
            _baseCharacterPos = characterRect.anchoredPosition;
            _hasBaseCharacterPos = true;
        }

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
        if (characterRect != null && _hasBaseCharacterPos) characterRect.anchoredPosition = _baseCharacterPos;

        _isClosing = false;
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
        }
    }

    public void Open(int newLevel, CharData charData, Action onCloseCallback = null, int previousLevel = -1)
    {
        if (charData == null) return;

        _currentCharData = charData;
        _previewCharName = null;
        _previewStatDelta = null;
        _newLevel = newLevel;
        _previousLevel = (previousLevel > 0 && previousLevel < newLevel) ? previousLevel : Mathf.Max(1, newLevel - 1);
        _onCloseCallback = onCloseCallback;
        _isClosing = false;
        _interactableAfterTime = Time.unscaledTime + CloseInputGuardSeconds;

        if (levelAmount != null)
        {
            LocalizedText.ApplyFont(levelAmount);
            levelAmount.text = $"LV. {newLevel}";
        }

        if (characterStandingImage != null)
        {
            Sprite loadedSprite = SpriteManager.Instance != null
                ? SpriteManager.Instance.LoadSprite(charData.resourceStand)
                : null;
            characterStandingImage.sprite = loadedSprite;
            characterStandingImage.preserveAspect = true;
            characterStandingImage.enabled = loadedSprite != null;
        }

        // 인게임(ClearResultPanel) 등 OutGameUIManager 밖에서 직접 열 때도 알파 1을 보장합니다.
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
    /// 에디터 미리보기 또는 테스트에서 Sprite와 이름을 직접 주입해 시각 상태를 확인합니다.
    /// </summary>
    public void ApplyPreview(int level, Sprite standSprite, string charDisplayName, string statDeltaPreview = null)
    {
        _currentCharData = null;
        _previewCharName = charDisplayName;
        _previewStatDelta = statDeltaPreview;
        _newLevel = level;
        _previousLevel = Mathf.Max(1, level - 1);

        if (levelAmount != null)
        {
            LocalizedText.ApplyFont(levelAmount);
            levelAmount.text = $"LV. {level}";
        }

        if (characterStandingImage != null)
        {
            characterStandingImage.sprite = standSprite;
            characterStandingImage.preserveAspect = true;
            characterStandingImage.enabled = standSprite != null;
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

        if (subtitleText != null)
        {
            LocalizedText.ApplyFont(subtitleText);
            string baseSub = ResolveLocalized(SubtitleKey, SubtitleFallback);
            string charName = ResolveCharDisplayName();
            subtitleText.text = string.IsNullOrWhiteSpace(charName)
                ? baseSub
                : $"{charName} · {baseSub}";
        }

        if (tapToContinueText != null)
        {
            LocalizedText.ApplyFont(tapToContinueText);
            tapToContinueText.text = ResolveLocalized(TapToContinueKey, TapToContinueFallback);
        }

        RefreshStatDeltaText();
    }

    private void RefreshStatDeltaText()
    {
        if (statDeltaText == null) return;

        if (!string.IsNullOrEmpty(_previewStatDelta))
        {
            LocalizedText.ApplyFont(statDeltaText);
            statDeltaText.text = _previewStatDelta;
            if (statDeltaRoot != null) statDeltaRoot.SetActive(true);
            else statDeltaText.gameObject.SetActive(true);
            return;
        }

        if (_currentCharData == null || DataManager.Instance == null || _newLevel <= 0)
        {
            if (statDeltaRoot != null) statDeltaRoot.SetActive(false);
            else statDeltaText.gameObject.SetActive(false);
            return;
        }

        var prevStat = DataManager.Instance.GetCharLvlData(_currentCharData.id, _previousLevel);
        var newStat = DataManager.Instance.GetCharLvlData(_currentCharData.id, _newLevel);
        if (prevStat == null || newStat == null)
        {
            if (statDeltaRoot != null) statDeltaRoot.SetActive(false);
            else statDeltaText.gameObject.SetActive(false);
            return;
        }

        string hpLabel = ResolveLocalized("UI_STAT_HP", "체력");
        string atkLabel = ResolveLocalized("UI_STAT_ATK", "공격력");
        int hpDelta = newStat.hp - prevStat.hp;
        int atkDelta = newStat.atk - prevStat.atk;

        LocalizedText.ApplyFont(statDeltaText);
        statDeltaText.text =
            $"{hpLabel} {prevStat.hp:N0} → {newStat.hp:N0} <color=#2E7D32>(+{hpDelta:N0})</color>   ·   " +
            $"{atkLabel} {prevStat.atk:N0} → {newStat.atk:N0} <color=#2E7D32>(+{atkDelta:N0})</color>";

        if (statDeltaRoot != null) statDeltaRoot.SetActive(true);
        else statDeltaText.gameObject.SetActive(true);
    }

    private string ResolveCharDisplayName()
    {
        if (!string.IsNullOrWhiteSpace(_previewCharName))
        {
            return _previewCharName;
        }

        if (_currentCharData == null || string.IsNullOrEmpty(_currentCharData.name))
        {
            return string.Empty;
        }

        return ResolveLocalized(_currentCharData.name, _currentCharData.name);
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

        if (!_hasBaseCharacterPos && characterRect != null)
        {
            _baseCharacterPos = characterRect.anchoredPosition;
            _hasBaseCharacterPos = true;
        }

        if (_openAnimCoroutine != null)
        {
            StopCoroutine(_openAnimCoroutine);
        }
        _openAnimCoroutine = StartCoroutine(OpenAnimationRoutine());
    }

    private IEnumerator OpenAnimationRoutine()
    {
        const float duration = 0.22f;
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

            if (characterRect != null && _hasBaseCharacterPos)
            {
                characterRect.anchoredPosition = _baseCharacterPos + new Vector2(0f, Mathf.Lerp(-36f, 0f, ease));
            }

            yield return null;
        }

        if (bannerRect != null) bannerRect.localScale = Vector3.one;
        if (emblemRect != null) emblemRect.localScale = Vector3.one;
        if (characterRect != null && _hasBaseCharacterPos) characterRect.anchoredPosition = _baseCharacterPos;
        _openAnimCoroutine = null;
    }

    private void OnCloseClicked()
    {
        if (_isClosing || !isActiveAndEnabled) return;
        if (Time.unscaledTime < _interactableAfterTime) return;

        _isClosing = true;
        Action callback = _onCloseCallback;
        _onCloseCallback = null;

        if (OutGameUIManager.Instance != null)
        {
            OutGameUIManager.Instance.ClosePopup(gameObject);
        }
        else
        {
            gameObject.SetActive(false);
        }

        callback?.Invoke();
    }
}
