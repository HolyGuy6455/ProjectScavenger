using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 현재 활성 입력 스킴(Touch / KeyboardMouse / Gamepad)에 맞춰 단축키 배지의 표시 여부와 라벨을 자동 갱신한다.
/// GameObject 비활성화 시 이벤트 구독이 끊기므로 Graphic.enabled만 토글한다.
/// </summary>
public class KeyPromptBadge : MonoBehaviour
{
    [SerializeField] private string keyboardLabel = "";
    [SerializeField] private string gamepadLabel = "";
    [SerializeField] private RectTransform badgeRect;
    [SerializeField] private Graphic badgeBackground;
    [SerializeField] private TMP_Text labelText;

    [Header("Auto Size")]
    [SerializeField] private bool autoResizeWidth = true;
    [SerializeField] private float minWidth = 28f;
    [SerializeField] private float badgeHeight = 24f;
    [SerializeField] private float horizontalPadding = 12f;

    private bool _contextVisible = true;

    private void Awake()
    {
        EnsureReferences();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            InputDeviceTracker.EnsureInstance();
        }

        InputDeviceTracker.OnSchemeChanged -= HandleSchemeChanged;
        InputDeviceTracker.OnSchemeChanged += HandleSchemeChanged;
        RefreshImmediate();
    }

    private void OnDisable()
    {
        InputDeviceTracker.OnSchemeChanged -= HandleSchemeChanged;
    }

    public void SetLabels(string keyboard, string gamepad)
    {
        keyboardLabel = keyboard ?? "";
        gamepadLabel = gamepad ?? "";
        RefreshImmediate();
    }

    public void SetContextVisible(bool visible)
    {
        if (_contextVisible == visible) return;
        _contextVisible = visible;
        RefreshImmediate();
    }

    public void RefreshImmediate()
    {
        ApplyScheme(InputDeviceTracker.CurrentScheme);
    }

    private void HandleSchemeChanged(ActiveInputScheme scheme)
    {
        ApplyScheme(scheme);
    }

    private void EnsureReferences()
    {
        if (badgeRect == null) badgeRect = GetComponent<RectTransform>();
        if (badgeBackground == null) badgeBackground = GetComponent<Graphic>();
        if (labelText == null) labelText = GetComponentInChildren<TMP_Text>(true);

        if (badgeBackground != null) badgeBackground.raycastTarget = false;
        if (labelText != null) labelText.raycastTarget = false;
    }

    private void ApplyScheme(ActiveInputScheme scheme)
    {
        EnsureReferences();

        string activeLabel = scheme == ActiveInputScheme.Gamepad ? gamepadLabel : keyboardLabel;
        bool show = _contextVisible
            && scheme != ActiveInputScheme.Touch
            && !string.IsNullOrEmpty(activeLabel);

        if (!show)
        {
            if (badgeBackground != null) badgeBackground.enabled = false;
            if (labelText != null) labelText.enabled = false;
            return;
        }

        if (labelText != null)
        {
            labelText.text = activeLabel;
            labelText.enabled = true;

            if (autoResizeWidth && badgeRect != null)
            {
                Vector2 preferred = labelText.GetPreferredValues(activeLabel);
                float targetWidth = Mathf.Max(minWidth, Mathf.Ceil(preferred.x + horizontalPadding));
                badgeRect.sizeDelta = new Vector2(targetWidth, badgeHeight);
            }
        }

        if (badgeBackground != null)
        {
            badgeBackground.enabled = true;
            badgeBackground.SetVerticesDirty();
        }
    }
}
