using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 인벤토리 상단에 선택된 아이템의 이름, 기능 설명, 사용 버튼을 표시합니다.
/// </summary>
public sealed class InventoryItemDetailPanel : MonoBehaviour
{
    private const string UseButtonLocalizationKey = "UI_INVENTORY_USE_BUTTON";
    private const string FallbackUseButtonLabel = "사용";

    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Button useButton;
    [SerializeField] private TMP_Text useButtonText;

    private int _slotIndex = -1;

    private void Awake()
    {
        if (panelRoot == null) panelRoot = gameObject;
        if (useButton != null)
        {
            useButton.onClick.RemoveListener(OnUseClicked);
            useButton.onClick.AddListener(OnUseClicked);
        }
    }

    public void Show(InventoryItem item, int slotIndex, bool canUse, bool isBusy)
    {
        if (item == null || item.IsEmpty || item.Data == null)
        {
            Hide();
            return;
        }

        _slotIndex = slotIndex;

        if (panelRoot != null && !panelRoot.activeSelf)
        {
            panelRoot.SetActive(true);
        }

        if (iconImage != null)
        {
            Sprite sprite = SpriteManager.Instance != null
                ? SpriteManager.Instance.LoadSprite(item.Data.uiResource)
                : null;
            iconImage.sprite = sprite;
            iconImage.enabled = sprite != null;
        }

        if (nameText != null)
        {
            nameText.text = item.Data.GetLocalizedName();
        }

        if (descriptionText != null)
        {
            descriptionText.text = item.Data.GetLocalizedEffectDesc();
        }

        if (useButtonText != null)
        {
            string localizedLabel = LocalizationManager.Get(UseButtonLocalizationKey);
            useButtonText.text = string.IsNullOrEmpty(localizedLabel) || localizedLabel == UseButtonLocalizationKey
                ? FallbackUseButtonLabel
                : localizedLabel;
        }

        if (useButton != null)
        {
            useButton.gameObject.SetActive(canUse);
            useButton.interactable = canUse && !isBusy;
        }
    }

    public void Hide()
    {
        _slotIndex = -1;
        if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }
        else if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    private void OnUseClicked()
    {
        if (_slotIndex < 0 || PlayerInventory.Instance == null) return;
        PlayerInventory.Instance.UseItem(_slotIndex);
    }
}
