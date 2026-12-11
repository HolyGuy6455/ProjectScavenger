using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityFigmaBridge.Runtime.UI;

public class InventoryOrSkillPanelToggleManager : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject skillPanel;
    [SerializeField] private GameObject inventoryPanel;
    [SerializeField] private GameObject itemPickupPanel;

    [Header("Toggle Buttons (Supports multiple buttons)")]
    [SerializeField] private List<Button> toggleButtons = new List<Button>();

    [Header("Legacy Single Button Settings (Optional)")]
    [SerializeField] private Image buttonImage;
    [SerializeField] private Sprite backpackIcon; // Shown when drawer is closed
    [SerializeField] private Sprite gunIcon;      // Shown when drawer is open

    [Header("Drawer Slide")]
    [SerializeField] private RectTransform inventoryDrawerRect;
    [SerializeField] private float openAnchoredX = 48f;
    [SerializeField] private float closedAnchoredX = 548f;
    [SerializeField] private float slideDuration = 0.22f;
    [SerializeField] private CanvasGroup skillPanelCanvasGroup;
    [SerializeField, Range(0f, 1f)] private float skillPanelOpenAlpha = 0f;

    [Header("Pull Tab Visuals")]
    [SerializeField] private FigmaImage tabBackground;
    [SerializeField] private Image tabBagIcon;
    [SerializeField] private Image tabArrowIcon;
    [SerializeField] private Color closedTabFillColor = new Color(0.067f, 0.071f, 0.086f, 0.94f);
    [SerializeField] private Color closedTabStrokeColor = new Color(1f, 1f, 1f, 0.16f);
    [SerializeField] private Color closedIconColor = new Color(0.94f, 0.95f, 0.98f, 1f);
    [SerializeField] private Color openTabFillColor = new Color(0.95f, 0.94f, 0.91f, 0.98f);
    [SerializeField] private Color openTabStrokeColor = new Color(0.08f, 0.09f, 0.12f, 0.25f);
    [SerializeField] private Color openIconColor = new Color(0.09f, 0.10f, 0.13f, 1f);

    public static InventoryOrSkillPanelToggleManager Instance { get; private set; }

    public bool IsInventoryActive => _isInventoryOpen;
    public bool IsSkillActive => !_isInventoryOpen;

    private CanvasGroup _parentCanvasGroup;
    private bool _isInventoryOpen;
    private bool _isAnimating;
    private float _slideElapsed;
    private float _slideStartX;
    private float _slideTargetX;
    private float _slideStartAlpha;
    private float _slideTargetAlpha;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _parentCanvasGroup = GetComponentInParent<CanvasGroup>();
        if (inventoryDrawerRect == null && inventoryPanel != null)
        {
            inventoryDrawerRect = inventoryPanel.GetComponent<RectTransform>();
        }
        EnsureSkillPanelCanvasGroup();

        // Register any attached Button component
        Button selfButton = GetComponent<Button>();
        if (selfButton != null && !toggleButtons.Contains(selfButton))
        {
            toggleButtons.Add(selfButton);
        }

        // Register listeners for all toggle buttons
        foreach (var btn in toggleButtons)
        {
            if (btn != null)
            {
                btn.onClick.RemoveListener(OnToggleClicked);
                btn.onClick.AddListener(OnToggleClicked);
            }
        }
    }

    private void Start()
    {
        if (skillPanel != null && !skillPanel.activeSelf) skillPanel.SetActive(true);
        if (inventoryPanel != null && !inventoryPanel.activeSelf) inventoryPanel.SetActive(true);
        SetInventoryOpen(false, immediate: true);
    }

    private void Update()
    {
        UpdateDrawerSlide();

        if (Keyboard.current == null || !Keyboard.current.tabKey.wasPressedThisFrame) return;
        if (_parentCanvasGroup != null && !_parentCanvasGroup.interactable) return;
        if (PlayerController.LocalInstance != null && PlayerController.LocalInstance.IsInputLocked) return;

        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
            && EventSystem.current.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null)
        {
            return;
        }

        OnToggleClicked();
    }

    private void EnsureSkillPanelCanvasGroup()
    {
        if (skillPanelCanvasGroup != null || skillPanel == null) return;
        skillPanelCanvasGroup = skillPanel.GetComponent<CanvasGroup>();
        if (skillPanelCanvasGroup == null)
        {
            skillPanelCanvasGroup = skillPanel.AddComponent<CanvasGroup>();
        }
    }

    public void OnToggleClicked()
    {
        SetInventoryOpen(!_isInventoryOpen, immediate: false);
    }

    public void SetInventoryOpen(bool open, bool immediate = false)
    {
        _isInventoryOpen = open;

        if (inventoryDrawerRect == null && inventoryPanel != null)
        {
            inventoryDrawerRect = inventoryPanel.GetComponent<RectTransform>();
        }
        EnsureSkillPanelCanvasGroup();

        if (inventoryPanel != null && !inventoryPanel.activeSelf)
        {
            inventoryPanel.SetActive(true);
        }

        float targetX = _isInventoryOpen ? openAnchoredX : closedAnchoredX;
        float targetAlpha = _isInventoryOpen ? skillPanelOpenAlpha : 1f;
        bool useImmediate = immediate || slideDuration <= 0f;

        if (skillPanelCanvasGroup != null)
        {
            skillPanelCanvasGroup.interactable = !_isInventoryOpen;
            skillPanelCanvasGroup.blocksRaycasts = !_isInventoryOpen;
            if (useImmediate)
            {
                skillPanelCanvasGroup.alpha = targetAlpha;
            }
            else
            {
                _slideStartAlpha = skillPanelCanvasGroup.alpha;
                _slideTargetAlpha = targetAlpha;
            }
        }

        if (inventoryDrawerRect != null)
        {
            if (useImmediate)
            {
                Vector2 pos = inventoryDrawerRect.anchoredPosition;
                pos.x = targetX;
                inventoryDrawerRect.anchoredPosition = pos;
                _isAnimating = false;
            }
            else
            {
                _slideStartX = inventoryDrawerRect.anchoredPosition.x;
                _slideTargetX = targetX;
                _slideElapsed = 0f;
                _isAnimating = true;
            }
        }
        else if (!useImmediate && skillPanelCanvasGroup != null)
        {
            _slideElapsed = 0f;
            _isAnimating = true;
        }

        UpdateButtonIcon();
        SyncPickupPanelVisibility();
        if (!_isInventoryOpen)
        {
            PlayerInventory.Instance?.SelectSlot(-1);
        }
    }

    private void UpdateDrawerSlide()
    {
        if (!_isAnimating) return;

        _slideElapsed += Time.unscaledDeltaTime;
        float t = slideDuration > 0f ? Mathf.Clamp01(_slideElapsed / slideDuration) : 1f;
        float eased = 1f - Mathf.Pow(1f - t, 3f);

        if (inventoryDrawerRect != null)
        {
            Vector2 pos = inventoryDrawerRect.anchoredPosition;
            pos.x = Mathf.Lerp(_slideStartX, _slideTargetX, eased);
            inventoryDrawerRect.anchoredPosition = pos;
        }

        if (skillPanelCanvasGroup != null)
        {
            skillPanelCanvasGroup.alpha = Mathf.Lerp(_slideStartAlpha, _slideTargetAlpha, eased);
        }

        if (t >= 1f)
        {
            if (inventoryDrawerRect != null)
            {
                Vector2 pos = inventoryDrawerRect.anchoredPosition;
                pos.x = _slideTargetX;
                inventoryDrawerRect.anchoredPosition = pos;
            }
            if (skillPanelCanvasGroup != null)
            {
                skillPanelCanvasGroup.alpha = _slideTargetAlpha;
            }
            _isAnimating = false;
        }
    }

    private void SyncPickupPanelVisibility()
    {
        if (itemPickupPanel == null) return;
        itemPickupPanel.SetActive(!_isInventoryOpen);
    }

    private void UpdateButtonIcon()
    {
        if (tabBackground != null)
        {
            tabBackground.FillColor = _isInventoryOpen ? openTabFillColor : closedTabFillColor;
            tabBackground.StrokeColor = _isInventoryOpen ? openTabStrokeColor : closedTabStrokeColor;
        }

        Color iconColor = _isInventoryOpen ? openIconColor : closedIconColor;
        if (tabBagIcon != null)
        {
            tabBagIcon.color = iconColor;
        }
        if (tabArrowIcon != null)
        {
            tabArrowIcon.color = iconColor;
            tabArrowIcon.rectTransform.localEulerAngles = new Vector3(0f, 0f, _isInventoryOpen ? 180f : 0f);
        }

        if (tabBackground == null && buttonImage != null)
        {
            if (_isInventoryOpen)
            {
                if (gunIcon != null) buttonImage.sprite = gunIcon;
            }
            else
            {
                if (backpackIcon != null) buttonImage.sprite = backpackIcon;
            }
        }
    }
}
