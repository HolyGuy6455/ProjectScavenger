using UnityEngine;
using System.Linq;

public class FoodUsage : IItemUsage
{
    public bool IsConsumable => true;
    public bool UseImmediately => true;

    public bool CanExecute(InventoryItem item, GameObject target)
    {
        return TryResolveHealAmount(item, target, out _, out _, logWarning: false) > 0;
    }

    public bool Execute(InventoryItem item, GameObject target)
    {
        int healAmount = TryResolveHealAmount(item, target, out _, out var state, logWarning: true);
        if (healAmount <= 0) return false;

        CharacterStateManager.Instance.RestoreCurrentCharacterHealthFromFood(healAmount);
        Debug.Log($"음식을 먹고 최대 체력 및 체력을 {healAmount}만큼 회복했습니다! (현재 체력: {state.currentHealth}/{state.currentMaxHealth}/{state.maxHealth})");

        return true; // 성공적으로 사용됨
    }

    private static int TryResolveHealAmount(InventoryItem item, GameObject target, out int charId, out CharacterState state, bool logWarning)
    {
        charId = 0;
        state = null;
        if (item == null || item.Data == null || target == null) return 0;

        if (CharacterStateManager.Instance == null)
        {
            if (logWarning) Debug.LogWarning("[FoodUsage] CharacterStateManager is missing.");
            return 0;
        }

        charId = CharacterStateManager.Instance.CurrentCharId;
        state = CharacterStateManager.Instance.GetState(charId);

        if (state == null)
        {
            if (logWarning) Debug.LogWarning("[FoodUsage] CharacterState not found.");
            return 0;
        }

        if (state.currentMaxHealth >= state.maxHealth && state.currentHealth >= state.maxHealth)
        {
            if (logWarning) Debug.Log("체력과 최대 체력이 이미 가득 차 있어 음식을 먹을 수 없습니다!");
            return 0;
        }

        // item.Data.value에서 회복량 추출 (func == 2 인 인덱스 찾기)
        int healAmount = 0;
        if (item.Data.func != null && item.Data.value != null)
        {
            for (int i = 0; i < item.Data.func.Length; i++)
            {
                if (item.Data.func[i] == 2 && i < item.Data.value.Length)
                {
                    healAmount += item.Data.value[i];
                }
            }
        }

        if (healAmount <= 0 && logWarning)
        {
            Debug.LogWarning("[FoodUsage] 회복량 데이터가 없습니다.");
        }

        return healAmount;
    }
}
