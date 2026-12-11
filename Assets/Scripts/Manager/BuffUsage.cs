using UnityEngine;

/// <summary>
/// 아이템 사용 시 지정된 버프 ID를 대상의 활성 캐릭터 슬롯에 부여합니다 (func = 3).
/// </summary>
public class BuffUsage : IItemUsage
{
    public bool IsConsumable => true;
    public bool UseImmediately => true;

    public bool CanExecute(InventoryItem item, GameObject target)
    {
        if (item == null || item.Data == null || target == null) return false;

        BuffController buffController = target.GetComponent<BuffController>();
        if (buffController == null || !buffController.IsSpawned) return false;

        if (item.Data.func == null || item.Data.value == null) return false;
        for (int i = 0; i < item.Data.func.Length; i++)
        {
            if (item.Data.func[i] != 3 || i >= item.Data.value.Length) continue;
            int buffId = item.Data.value[i];
            if (buffId <= 0) continue;
            if (DataManager.Instance != null && DataManager.Instance.GetData<BuffData>("Buff", buffId) == null)
                continue;
            return true;
        }

        return false;
    }

    public bool Execute(InventoryItem item, GameObject target)
    {
        if (item == null || item.Data == null || target == null) return false;

        BuffController buffController = target.GetComponent<BuffController>();
        if (buffController == null)
        {
            Debug.LogWarning("[BuffUsage] BuffController is missing on target.");
            return false;
        }

        if (!buffController.IsSpawned)
        {
            Debug.LogWarning("[BuffUsage] BuffController is not spawned; cannot apply buff.");
            return false;
        }

        PlayerController player = target.GetComponent<PlayerController>();
        int activeSlot = player != null ? player.ActiveSlotIndex : 0;

        bool appliedAny = false;
        if (item.Data.func != null && item.Data.value != null)
        {
            for (int i = 0; i < item.Data.func.Length; i++)
            {
                if (item.Data.func[i] != 3 || i >= item.Data.value.Length) continue;

                int buffId = item.Data.value[i];
                if (buffId <= 0) continue;

                if (DataManager.Instance != null && DataManager.Instance.GetData<BuffData>("Buff", buffId) == null)
                {
                    Debug.LogWarning($"[BuffUsage] BuffData not found for buffId={buffId}.");
                    continue;
                }

                buffController.AddBuffServerRpc(activeSlot, buffId);
                Debug.Log($"[BuffUsage] 버프(id={buffId})를 슬롯 {activeSlot}에 부여했습니다.");
                appliedAny = true;
            }
        }

        if (!appliedAny)
        {
            Debug.LogWarning("[BuffUsage] 적용할 유효한 버프 ID 데이터가 없습니다.");
            return false;
        }

        return true;
    }
}
