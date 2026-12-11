using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using UnityFigmaBridge.Runtime.UI;

public class InventorySlot : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TextMeshProUGUI quantityText;
    [SerializeField] private GameObject quantityParentObj;
    [SerializeField] private Button slotButton;
    [SerializeField] private KeyPromptBadge hotkeyBadge;
    [SerializeField] private FigmaImage rarityFrame;
    [SerializeField] private GameObject selectionHighlight;
    // [SerializeField] private Animator animator;
    // [SerializeField] private Image bgImage;

    private FigmaFrameVisualBackup _rarityFrameBackup;

    public int SlotIndex { get; private set; }

    private void Awake()
    {
        if (hotkeyBadge == null) hotkeyBadge = GetComponentInChildren<KeyPromptBadge>(true);
        EnsureRarityFrame();

        // 컴포넌트 누락 여부 검사
        if (iconImage == null || quantityText == null || slotButton == null)
        {
            Debug.LogWarning($"[InventorySlot] {gameObject.name}의 Inspector에 할당되지 않은 컴포넌트가 있습니다!");
        }
        
    }

    private void EnsureRarityFrame()
    {
        if (rarityFrame == null)
        {
            Transform bg = transform.Find("slot-bg");
            if (bg != null)
            {
                rarityFrame = bg.GetComponent<FigmaImage>();
            }
        }
        _rarityFrameBackup.CaptureIfNeeded(rarityFrame);
    }

    private void ApplyRarityVisual(ItemRarity? rarity)
    {
        EnsureRarityFrame();
        ItemRarityPalette.ApplyToFigmaFrame(rarityFrame, ref _rarityFrameBackup, rarity);
    }

    public void Setup(int index)
    {
        SlotIndex = index;
        if (slotButton != null)
        {
            slotButton.onClick.RemoveAllListeners();
            slotButton.onClick.AddListener(OnSlotClicked);
        }
    }

    private void OnSlotClicked()
    {
        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.SelectSlot(SlotIndex);
        }
    }

    public void UpdateSlot(InventoryItem item, Sprite sprite, bool isSelected)
    {
        if (item == null || item.IsEmpty)
        {
            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.enabled = false;
            }
            if (quantityText != null)
            {
                quantityText.text = "";
            }
            if (quantityParentObj != null)
            {
                quantityParentObj.SetActive(false);
            }
            SetSelected(false);
            ApplyRarityVisual(null);
            hotkeyBadge?.SetContextVisible(false);
            return;
        }

        hotkeyBadge?.SetContextVisible(true);
        ApplyRarityVisual(item.Data != null ? item.Data.Rarity : (ItemRarity?)null);

        if (iconImage != null)
        {
            iconImage.sprite = sprite;
            iconImage.enabled = sprite != null;
        }

        if (quantityText != null)
        {
            UpdateQuantityText(item);
        }
        
        SetSelected(isSelected);
    }

    private void SetSelected(bool isSelected)
    {
        if (selectionHighlight != null)
        {
            selectionHighlight.SetActive(isSelected);
        }
    }

    public void SetHighlight(bool isHighlighted)
    {
        // if (animator != null)
        // {
        //     animator.SetBool("IsHighlighted", isHighlighted);
        // }
    }

    private void UpdateQuantityText(InventoryItem item)
    {
        QuantityShowType showType = item.Data.QuantityShowType;

        if (showType == QuantityShowType.None)
        {
            quantityText.text = "";
            if (quantityParentObj != null) quantityParentObj.SetActive(false);
        }
        else if (showType == QuantityShowType.Integer)
        {
            quantityText.text = item.Quantity.ToString();
            quantityText.color = Color.white;
            if (quantityParentObj != null) quantityParentObj.SetActive(item.Quantity > 1);
        }
        else if (showType == QuantityShowType.Fraction)
        {
            int quantity = item.Quantity;
            int max = item.Data.maxQuantity;
            
            quantityText.text = $"{quantity} / {max}";
            if (quantityParentObj != null) quantityParentObj.SetActive(true);

            if (max > 0)
            {
                float ratio = (float)quantity / max;
                if (ratio <= 0.1f)
                {
                    quantityText.color = new Color(1f, 0.4f, 0.4f); // 밝은 빨간색
                }
                else if (ratio <= 0.333f)
                {
                    quantityText.color = new Color(1f, 1f, 0.6f); // 옅은 노란색
                }
                else
                {
                    quantityText.color = Color.white;
                }
            }
            else
            {
                quantityText.color = Color.white;
            }
        }
    }

    private static InventorySlot _activeDraggingSlot;
    private GameObject _dragGhost;
    private int _draggingPointerId = int.MinValue;

    public static bool IsAnySlotDragging =>
        _activeDraggingSlot != null && _activeDraggingSlot.isActiveAndEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticDragState()
    {
        _activeDraggingSlot = null;
    }

    private void OnDisable()
    {
        ClearDragState();
    }

    private void ClearDragState()
    {
        if (_dragGhost != null)
        {
            Destroy(_dragGhost);
            _dragGhost = null;
        }
        _draggingPointerId = int.MinValue;
        if (_activeDraggingSlot == this)
        {
            _activeDraggingSlot = null;
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (FieldItem.IsAnyItemDragging) return;
        if (_activeDraggingSlot != null && _activeDraggingSlot != this && _activeDraggingSlot.isActiveAndEnabled) return;
        if (_activeDraggingSlot == this && _draggingPointerId != int.MinValue && _draggingPointerId != eventData.pointerId) return;
        if (PlayerInventory.Instance == null || PlayerInventory.Instance.Items == null) return;
        if (SlotIndex < 0 || SlotIndex >= PlayerInventory.Instance.Items.Length) return;
        InventoryItem item = PlayerInventory.Instance.Items[SlotIndex];
        if (item == null || item.IsEmpty || iconImage.sprite == null) return;

        ClearDragState();
        _activeDraggingSlot = this;
        _draggingPointerId = eventData.pointerId;

        // 고스트 UI 생성
        _dragGhost = new GameObject("DragGhost");
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            _dragGhost.transform.SetParent(canvas.transform, false);
        }
        else
        {
            _dragGhost.transform.SetParent(transform.root, false);
        }
        
        Image ghostImage = _dragGhost.AddComponent<Image>();
        ghostImage.sprite = iconImage.sprite;
        ghostImage.raycastTarget = false; // 이벤트 블로킹 방지

        RectTransform ghostRect = _dragGhost.GetComponent<RectTransform>();
        // sizeDelta 대신 rect.size를 사용하여 늘리기(Stretch) 앵커 상태에서도 실제 크기를 가져옵니다.
        ghostRect.sizeDelta = iconImage.rectTransform.rect.size;
        ghostRect.position = eventData.position;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != _draggingPointerId) return;
        if (_dragGhost != null)
        {
            _dragGhost.transform.position = eventData.position;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != _draggingPointerId) return;
        bool hadGhost = _dragGhost != null;
        ClearDragState();

        if (hadGhost)
        {

            // UI 바깥(월드)에 드롭되었는지 확인
            // VirtualJoystick 같은 패드 UI는 무시해야 하므로 RaycastAll을 사용
            bool isOverUI = false;
            InventorySlot targetSlot = null;

            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(eventData, results);

            foreach (var result in results)
            {
                // 조이스틱 관련 UI는 무시 (터치 영역 본체이므로 GetComponent 사용)
                if (result.gameObject.GetComponent<VirtualJoystick>() != null)
                {
                    continue;
                }

                // 무시 목록을 통과한 유효한 UI 오브젝트 발견
                isOverUI = true;
                targetSlot = result.gameObject.GetComponentInParent<InventorySlot>();
                break;
            }

            if (!isOverUI) 
            {
                if (Camera.main != null && PlayerInventory.Instance != null)
                {
                    Ray ray = Camera.main.ScreenPointToRay(eventData.position);
                    if (ItemInstanceManager.TryResolveWorldDropPoint(ray, PlayerInventory.Instance.transform.position, out Vector3 dropPoint))
                    {
                        PlayerInventory.Instance.DropItem(SlotIndex, dropPoint);
                    }
                }
            }
            else
            {
                // UI 요소 위에 드롭됨 (다른 슬롯인지 확인)
                if (targetSlot != null && targetSlot.SlotIndex != this.SlotIndex)
                {
                    PlayerInventory.Instance.MoveItem(this.SlotIndex, targetSlot.SlotIndex);
                }
            }
        }
    }
}
