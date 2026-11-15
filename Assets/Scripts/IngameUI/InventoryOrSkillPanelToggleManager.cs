using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class InventoryOrSkillPanelToggleManager : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject skillPanel;
    [SerializeField] private GameObject inventoryPanel;

    [Header("Toggle Buttons (Supports multiple buttons)")]
    [SerializeField] private List<Button> toggleButtons = new List<Button>();

    [Header("Legacy Single Button Settings (Optional)")]
    [SerializeField] private Image buttonImage;
    [SerializeField] private Sprite backpackIcon; // Shown when skill panel is active
    [SerializeField] private Sprite gunIcon;      // Shown when inventory panel is active

    public static InventoryOrSkillPanelToggleManager Instance { get; private set; }

    public bool IsInventoryActive => inventoryPanel != null && inventoryPanel.activeInHierarchy;
    public bool IsSkillActive => skillPanel != null && skillPanel.activeInHierarchy;

    private CanvasGroup _parentCanvasGroup;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _parentCanvasGroup = GetComponentInParent<CanvasGroup>();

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
        // Initial state sync
        UpdateButtonIcon();
    }

    private void Update()
    {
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

    public void OnToggleClicked()
    {
        // Check current active states
        bool isSkillActive = skillPanel != null && skillPanel.activeSelf;
        
        // Toggle logic: If skill is active, switch to inventory. Otherwise, switch to skill.
        if (isSkillActive)
        {
            if (skillPanel != null) skillPanel.SetActive(false);
            if (inventoryPanel != null) inventoryPanel.SetActive(true);
        }
        else
        {
            if (skillPanel != null) skillPanel.SetActive(true);
            if (inventoryPanel != null) inventoryPanel.SetActive(false);
        }

        UpdateButtonIcon();
    }

    private void UpdateButtonIcon()
    {
        if (buttonImage == null) return;

        bool isInventoryActive = inventoryPanel != null && inventoryPanel.activeSelf;

        if (isInventoryActive)
        {
            if (gunIcon != null) buttonImage.sprite = gunIcon;
        }
        else 
        {
            // If inventory is not active, we assume skill is active (or should show backpack)
            if (backpackIcon != null) buttonImage.sprite = backpackIcon;
        }
    }
}
