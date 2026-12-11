using UnityEngine;
using System.Collections.Generic;
using TMPro;

public class InventoryUI : MonoBehaviour
{
    [SerializeField] private List<InventorySlot> slots = new List<InventorySlot>();
    [SerializeField] private TMP_Text slotCountText;
    [SerializeField] private InventoryItemDetailPanel detailPanel;
    private PlayerInventory _boundInventory;
    private PlayerItemUseController _boundItemUse;

    private void Start()
    {
        InitializeSlots();
        BindInventory(PlayerInventory.Instance);
    }

    private void Update()
    {
        if (_boundInventory != PlayerInventory.Instance)
        {
            BindInventory(PlayerInventory.Instance);
        }
    }

    private void OnDestroy()
    {
        UnbindInventory();
    }

    private void UnbindInventory()
    {
        if (_boundInventory != null)
        {
            _boundInventory.OnInventoryChanged -= RefreshUI;
            _boundInventory.OnSlotSelected -= HandleSlotSelected;
            _boundInventory = null;
        }

        if (_boundItemUse != null)
        {
            _boundItemUse.OnItemUseStateChanged -= HandleItemUseStateChanged;
            _boundItemUse = null;
        }
    }

    private void BindInventory(PlayerInventory newInventory)
    {
        UnbindInventory();

        _boundInventory = newInventory;

        if (_boundInventory != null)
        {
            _boundInventory.OnInventoryChanged += RefreshUI;
            _boundInventory.OnSlotSelected += HandleSlotSelected;
            _boundItemUse = _boundInventory.GetComponent<PlayerItemUseController>();
            if (_boundItemUse != null)
            {
                _boundItemUse.OnItemUseStateChanged += HandleItemUseStateChanged;
            }
        }

        RefreshUI();
    }

    private void HandleSlotSelected(int _)
    {
        RefreshDetailPanel();
    }

    private void HandleItemUseStateChanged(bool _)
    {
        RefreshDetailPanel();
    }

    private void InitializeSlots()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null)
            {
                slots[i].Setup(i);
            }
        }
    }

    private void RefreshUI()
    {
        if (_boundInventory == null || _boundInventory.Items == null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].UpdateSlot(null, null, false);
                }
            }
            if (slotCountText != null)
            {
                slotCountText.text = $"0 / {PlayerInventory.MaxSlots}";
            }
            detailPanel?.Hide();
            return;
        }

        int usedCount = 0;
        int itemLimit = Mathf.Min(PlayerInventory.MaxSlots, _boundInventory.Items.Length);
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] == null) continue;

            if (i < itemLimit)
            {
                InventoryItem item = _boundInventory.Items[i];
                bool isSelected = (_boundInventory.SelectedSlotIndex == i);

                if (item != null && !item.IsEmpty)
                {
                    usedCount++;
                    Sprite iconSprite = SpriteManager.Instance.LoadSprite(item.Data.uiResource);
                    slots[i].UpdateSlot(item, iconSprite, isSelected);
                    continue;
                }
            }

            slots[i].UpdateSlot(null, null, false);
        }

        if (slotCountText != null)
        {
            slotCountText.text = $"{usedCount} / {PlayerInventory.MaxSlots}";
        }

        RefreshDetailPanel();
    }

    private void RefreshDetailPanel()
    {
        if (detailPanel == null) return;

        if (_boundInventory == null || _boundInventory.Items == null)
        {
            detailPanel.Hide();
            return;
        }

        int selectedIndex = _boundInventory.SelectedSlotIndex;
        if (selectedIndex < 0 || selectedIndex >= _boundInventory.Items.Length)
        {
            detailPanel.Hide();
            return;
        }

        InventoryItem selectedItem = _boundInventory.Items[selectedIndex];
        if (selectedItem == null || selectedItem.IsEmpty || selectedItem.Data == null)
        {
            detailPanel.Hide();
            return;
        }

        bool canUse = selectedItem.Data.HasInGameUsage();
        bool isBusy = _boundItemUse != null && _boundItemUse.IsUsingItem;
        detailPanel.Show(selectedItem, selectedIndex, canUse, isBusy);
    }
}
