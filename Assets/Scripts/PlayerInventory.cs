using System;
using System.Collections.Generic;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;

public class PlayerInventory : NetworkBehaviour
{
    public static PlayerInventory Instance { get; private set; }

    public const int MaxSlots = 16;

    private readonly InventoryItem[] _items = new InventoryItem[MaxSlots];

    public InventoryItem[] Items => _items;

    public IEnumerable<InventoryItem> GetAllItems()
    {
        for (int i = 0; i < _items.Length; i++)
        {
            yield return _items[i];
        }
    }

    public event Action OnInventoryChanged;
    public event Action<int> OnSlotSelected;

    public int SelectedSlotIndex { get; private set; } = -1;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        // 멀티플레이어 환경에서는 내 캐릭터(IsOwner)의 인벤토리만 Instance로 등록하여 로컬 UI가 참조하도록 합니다.
        if (IsOwner)
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[PlayerInventory] 로컬 플레이어 인벤토리가 이미 존재하여 기존 Instance를 덮어씁니다.");
            }
            Instance = this;
            OnInventoryChanged?.Invoke();
            OnSlotSelected?.Invoke(SelectedSlotIndex);
        }
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool AddItemToSlot(int itemId, int totalQuantity, int targetSlotIndex)
    {
        if (Items == null || totalQuantity <= 0) return false;

        if (targetSlotIndex < 0 || targetSlotIndex >= MaxSlots) 
            return AddItem(itemId, totalQuantity);

        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        if (data == null) return false;

        int remaining = totalQuantity;
        int safeMaxQuantity = data.maxQuantity > 0 ? data.maxQuantity : 1;

        InventoryItem targetItem = Items[targetSlotIndex];

        // 타겟 슬롯이 비어있는 경우
        if (targetItem == null || targetItem.IsEmpty)
        {
            int addAmount = Mathf.Min(safeMaxQuantity, remaining);
            Items[targetSlotIndex] = new InventoryItem(data, addAmount);
            remaining -= addAmount;
        }
        // 타겟 슬롯에 같은 아이템이 있는 경우 중첩
        else if (targetItem.Data.id == itemId)
        {
            int spaceLeft = safeMaxQuantity - targetItem.Quantity;
            if (spaceLeft > 0)
            {
                int addAmount = Mathf.Min(spaceLeft, remaining);
                targetItem.Quantity += addAmount;
                remaining -= addAmount;
            }
        }
        
        // 타겟 슬롯에 우선 넣고도 수량이 남았다면, 남은 수량은 빈자리/다른 슬롯에 분배
        if (remaining > 0)
        {
            // AddItem을 호출하면 OnInventoryChanged가 거기서 호출됩니다.
            return AddItem(itemId, remaining);
        }

        OnInventoryChanged?.Invoke();
        return true;
    }

    public bool AddItem(int itemId, int totalQuantity)
    {
        if (Items == null || totalQuantity <= 0) return false;

        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        if (data == null)
        {
            Debug.LogWarning($"[PlayerInventory] Item '{itemId}' not found in DataManager.");
            return false;
        }

        int remaining = totalQuantity;

        // 1단계: 이미 존재하는 동일 아이템의 슬롯 중 빈 자리가 있는지 확인하여 보충
        for (int i = 0; i < MaxSlots; i++)
        {
            if (Items[i] != null && !Items[i].IsEmpty && Items[i].Data.id == itemId)
            {
                int safeMaxQuantity = data.maxQuantity > 0 ? data.maxQuantity : 1;
                int spaceLeft = safeMaxQuantity - Items[i].Quantity;
                if (spaceLeft > 0)
                {
                    int addAmount = Mathf.Min(spaceLeft, remaining);
                    Items[i].Quantity += addAmount;
                    remaining -= addAmount;

                    if (remaining <= 0)
                    {
                        OnInventoryChanged?.Invoke();
                        return true;
                    }
                }
            }
        }

        // 2단계: 빈 슬롯을 찾아 남은 수량(remaining)을 새 인스턴스로 분배
        if (ItemInstanceManager.Instance == null)
        {
            Debug.LogError("[PlayerInventory] ItemInstanceManager is missing in the scene!");
            return false;
        }

        var newInstances = ItemInstanceManager.Instance.CreateItemInstancesByTotalQuantity(itemId, remaining);
        int instanceIndex = 0;

        for (int i = 0; i < MaxSlots; i++)
        {
            if (Items[i] == null || Items[i].IsEmpty)
            {
                Items[i] = newInstances[instanceIndex];
                instanceIndex++;
                
                if (instanceIndex >= newInstances.Count)
                {
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }
        }

        // 3단계: 슬롯이 부족해서 다 넣지 못함
        Debug.LogWarning($"[PlayerInventory] Inventory full! Added {instanceIndex} out of {newInstances.Count} stacks. The rest are lost.");
        OnInventoryChanged?.Invoke();
        return false;
    }

    public void MoveItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= MaxSlots || toIndex < 0 || toIndex >= MaxSlots) return;
        if (fromIndex == toIndex) return;

        InventoryItem source = Items[fromIndex];
        InventoryItem target = Items[toIndex];

        // 타겟 슬롯과 소스 슬롯에 같은 종류의 아이템이 있다면 중첩(Stacking)을 시도합니다.
        if (source != null && !source.IsEmpty && target != null && !target.IsEmpty && source.Data.id == target.Data.id)
        {
            int safeMax = source.Data.maxQuantity > 0 ? source.Data.maxQuantity : 1;
            int spaceLeft = safeMax - target.Quantity;
            
            if (spaceLeft > 0)
            {
                int moveAmount = Mathf.Min(spaceLeft, source.Quantity);
                target.Quantity += moveAmount;
                source.Quantity -= moveAmount;

                if (source.Quantity <= 0)
                {
                    Items[fromIndex] = null;
                }
                OnInventoryChanged?.Invoke();
                return;
            }
        }

        // 그 외의 경우 (다른 종류의 아이템이거나 꽉 찬 경우 등) 자리를 서로 맞바꿉니다.
        Items[fromIndex] = target;
        Items[toIndex] = source;

        // 장착된 슬롯의 위치가 바뀌면 SelectedSlotIndex도 따라갑니다.
        int previousSelected = SelectedSlotIndex;
        if (SelectedSlotIndex == fromIndex) SelectedSlotIndex = toIndex;
        else if (SelectedSlotIndex == toIndex) SelectedSlotIndex = fromIndex;

        if (SelectedSlotIndex != previousSelected)
        {
            OnSlotSelected?.Invoke(SelectedSlotIndex);
        }
        OnInventoryChanged?.Invoke();
    }

    public void SelectSlot(int index)
    {
        int nextSelection;
        if (index < 0 || index >= MaxSlots || Items[index] == null || Items[index].IsEmpty || SelectedSlotIndex == index)
        {
            nextSelection = -1;
        }
        else
        {
            nextSelection = index;
        }

        if (SelectedSlotIndex == nextSelection) return;
        SelectedSlotIndex = nextSelection;
        OnSlotSelected?.Invoke(SelectedSlotIndex);
        OnInventoryChanged?.Invoke();
    }

    /// <summary>
    /// 지정된 인덱스의 아이템을 사용합니다. 애니메이션 컨트롤러가 있으면 모션 재생 후 효과를 적용합니다.
    /// </summary>
    public void UseItem(int index)
    {
        PlayerItemUseController itemUseController = GetComponent<PlayerItemUseController>();
        if (itemUseController != null)
        {
            itemUseController.TryBeginUseSlot(index);
            return;
        }

        CommitUseItem(index);
    }

    /// <summary>
    /// 실제 아이템 효과를 발동하고 수량을 차감합니다.
    /// </summary>
    public bool CommitUseItem(int index, int expectedItemId = -1)
    {
        if (index < 0 || index >= MaxSlots) return false;

        InventoryItem item = Items[index];
        if (item == null || item.IsEmpty || item.Data == null) return false;
        if (expectedItemId > 0 && item.Data.id != expectedItemId) return false;

        if (ItemUsageManager.Instance == null)
        {
            Debug.LogError("[PlayerInventory] ItemUsageManager is missing in the scene!");
            return false;
        }

        bool anySuccess = false;
        bool anyConsumable = false;
        bool hasUsages = false;

        if (item.Data.func != null)
        {
            foreach (int func in item.Data.func)
            {
                if (func == 0) continue;
                hasUsages = true;

                IItemUsage usage = ItemUsageManager.Instance.GetUsage(func);
                if (usage == null)
                {
                    Debug.LogWarning($"[PlayerInventory] 알 수 없는 아이템 효과(func)입니다: {func}");
                    continue;
                }

                if (usage.UseImmediately)
                {
                    bool success = usage.Execute(item, gameObject);
                    if (success)
                    {
                        anySuccess = true;
                        if (usage.IsConsumable) anyConsumable = true;
                    }
                }
            }
        }

        if (!hasUsages || !anySuccess)
        {
            return false;
        }

        item.Quantity--;

        bool selectionChanged = false;
        if (item.Quantity <= 0 && anyConsumable)
        {
            Items[index] = null;
            if (SelectedSlotIndex == index)
            {
                SelectedSlotIndex = -1;
                selectionChanged = true;
            }
        }

        if (!IsSpawned || IsOwner)
        {
            SoundKey consumeKey = item.Data.UseAnim switch
            {
                ItemUseAnimType.Eat => SoundKey.UseFood,
                ItemUseAnimType.Drink => SoundKey.UseDrink,
                ItemUseAnimType.Bandage => SoundKey.FirstAid,
                _ => SoundKey.UseItem
            };
            SoundManager.Play(consumeKey);
        }

        if (selectionChanged)
        {
            OnSlotSelected?.Invoke(SelectedSlotIndex);
        }
        OnInventoryChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 외부(예: Shooter)에서 수량을 소모하고 UI를 갱신할 때 호출합니다.
    /// </summary>
    public void NotifyItemChanged(int index)
    {
        if (index < 0 || index >= MaxSlots) return;

        InventoryItem item = Items[index];
        if (item != null && item.Quantity <= 0)
        {
            bool isConsumable = false;
            if (item.Data.func != null)
            {
                foreach (int func in item.Data.func)
                {
                    if (func == 0) continue;
                    IItemUsage usage = ItemUsageManager.Instance?.GetUsage(func);
                    if (usage != null && usage.IsConsumable)
                    {
                        isConsumable = true;
                        break;
                    }
                }
            }

            if (isConsumable)
            {
                Items[index] = null;
                if (SelectedSlotIndex == index) SelectedSlotIndex = -1;
            }
        }
        OnInventoryChanged?.Invoke();
    }

    /// <summary>
    /// 지정된 슬롯의 아이템을 전부 월드(바닥)로 버립니다(생성합니다).
    /// </summary>
    public void DropItem(int index, Vector3 dropPosition)
    {
        if (index < 0 || index >= MaxSlots) return;

        InventoryItem item = Items[index];
        if (item == null || item.IsEmpty) return;

        if (ItemInstanceManager.Instance != null)
        {
            ItemInstanceManager.Instance.SpawnFieldItem(item.Data.id, item.Quantity, dropPosition);
        }

        // 슬롯 비우기
        Items[index] = null;
        if (SelectedSlotIndex == index)
        {
            SelectedSlotIndex = -1;
            OnSlotSelected?.Invoke(SelectedSlotIndex);
        }

        OnInventoryChanged?.Invoke();
    }

    #region Pickup Capacity & Network Sync

    /// <summary>
    /// 현재 인벤토리에 해당 아이템을 최대 몇 개까지 추가할 수 있는지 반환합니다.
    /// </summary>
    public int GetAddableQuantity(int itemId, int maxNeeded = int.MaxValue)
    {
        if (Items == null || maxNeeded <= 0 || DataManager.Instance == null) return 0;

        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        if (data == null) return 0;

        int safeMaxQuantity = data.maxQuantity > 0 ? data.maxQuantity : 1;
        int totalSpace = 0;

        for (int i = 0; i < MaxSlots; i++)
        {
            InventoryItem slotItem = Items[i];
            if (slotItem == null || slotItem.IsEmpty)
            {
                totalSpace += safeMaxQuantity;
            }
            else if (slotItem.Data != null && slotItem.Data.id == itemId)
            {
                int spaceLeft = safeMaxQuantity - slotItem.Quantity;
                if (spaceLeft > 0)
                {
                    totalSpace += spaceLeft;
                }
            }

            if (totalSpace >= maxNeeded)
            {
                return maxNeeded;
            }
        }

        return totalSpace;
    }

    /// <summary>
    /// 인벤토리에 들어갈 수 있는 수량만큼만 추가하고, 실제로 추가된 수량을 반환합니다.
    /// </summary>
    public int TryAddItem(int itemId, int totalQuantity, int targetSlotIndex = -1)
    {
        int addable = GetAddableQuantity(itemId, totalQuantity);
        if (addable <= 0) return 0;

        bool success = targetSlotIndex >= 0
            ? AddItemToSlot(itemId, addable, targetSlotIndex)
            : AddItem(itemId, addable);

        return success ? addable : 0;
    }

    /// <summary>
    /// 통합 인벤토리에 지정 수량 이상의 아이템이 있는지 확인합니다.
    /// </summary>
    public bool HasItem(int itemId, int quantity = 1)
    {
        if (Items == null || itemId <= 0 || quantity <= 0) return false;

        int found = 0;
        for (int i = 0; i < MaxSlots; i++)
        {
            InventoryItem slotItem = Items[i];
            if (slotItem == null || slotItem.IsEmpty || slotItem.Data == null) continue;
            if (slotItem.Data.id != itemId) continue;

            found += slotItem.Quantity;
            if (found >= quantity) return true;
        }

        return false;
    }

    /// <summary>
    /// 통합 인벤토리에서 지정 수량의 아이템을 소모합니다.
    /// </summary>
    public bool TryConsumeItem(int itemId, int quantity = 1)
    {
        if (!HasItem(itemId, quantity)) return false;

        int remaining = quantity;
        for (int i = 0; i < MaxSlots && remaining > 0; i++)
        {
            InventoryItem slotItem = Items[i];
            if (slotItem == null || slotItem.IsEmpty || slotItem.Data == null) continue;
            if (slotItem.Data.id != itemId) continue;

            int take = Mathf.Min(slotItem.Quantity, remaining);
            slotItem.Quantity -= take;
            remaining -= take;

            if (slotItem.Quantity <= 0)
            {
                Items[i] = null;
                if (SelectedSlotIndex == i) SelectedSlotIndex = -1;
            }
        }

        OnInventoryChanged?.Invoke();
        return true;
    }

    #endregion
}
