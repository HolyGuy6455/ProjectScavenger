using UnityEngine;

/// <summary>
/// 아이템 사용 시 대상의 활성 상태이상(출혈, 화상 등)을 해제합니다 (func = 4).
/// </summary>
public class RemoveBuffUsage : IItemUsage
{
    public bool IsConsumable => true;
    public bool UseImmediately => true;

    public bool CanExecute(InventoryItem item, GameObject target)
    {
        if (item == null || item.Data == null || target == null) return false;

        BuffController buffController = target.GetComponent<BuffController>();
        if (buffController == null || !buffController.IsSpawned) return false;

        PlayerController player = target.GetComponent<PlayerController>();
        int activeSlot = player != null ? player.ActiveSlotIndex : 0;

        if (item.Data.func == null || item.Data.value == null) return false;
        for (int i = 0; i < item.Data.func.Length; i++)
        {
            if (item.Data.func[i] != 4 || i >= item.Data.value.Length) continue;
            int buffId = item.Data.value[i];
            if (buffId > 0 && buffController.HasBuff(activeSlot, buffId))
            {
                return true;
            }
        }

        return false;
    }

    public bool Execute(InventoryItem item, GameObject target)
    {
        if (item == null || item.Data == null || target == null) return false;

        BuffController buffController = target.GetComponent<BuffController>();
        if (buffController == null || !buffController.IsSpawned) return false;

        PlayerController player = target.GetComponent<PlayerController>();
        int activeSlot = player != null ? player.ActiveSlotIndex : 0;

        bool removedAny = false;
        if (item.Data.func != null && item.Data.value != null)
        {
            for (int i = 0; i < item.Data.func.Length; i++)
            {
                if (item.Data.func[i] != 4 || i >= item.Data.value.Length) continue;
                int buffId = item.Data.value[i];
                if (buffId <= 0 || !buffController.HasBuff(activeSlot, buffId)) continue;

                buffController.RemoveBuffServerRpc(activeSlot, buffId);
                removedAny = true;
            }
        }

        return removedAny;
    }
}
