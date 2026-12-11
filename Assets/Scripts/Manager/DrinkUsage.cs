using UnityEngine;
using System.Linq;

public class DrinkUsage : IItemUsage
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

        CharacterStateManager.Instance.ModifyCurrentCharacterThirst(healAmount);
        Debug.Log($"음료를 마시고 목마름을 {healAmount}만큼 회복했습니다! (현재 목마름: {state.currentThirst}/{state.currentMaxThirst}/{state.maxThirst})");

        return true; // 성공적으로 사용됨
    }

    private static int TryResolveHealAmount(InventoryItem item, GameObject target, out int charId, out CharacterState state, bool logWarning)
    {
        charId = 0;
        state = null;
        if (item == null || item.Data == null || target == null) return 0;

        if (CharacterStateManager.Instance == null)
        {
            if (logWarning) Debug.LogWarning("[DrinkUsage] CharacterStateManager is missing.");
            return 0;
        }

        charId = CharacterStateManager.Instance.CurrentCharId;
        state = CharacterStateManager.Instance.GetState(charId);

        if (state == null)
        {
            if (logWarning) Debug.LogWarning("[DrinkUsage] CharacterState not found.");
            return 0;
        }

        if (state.currentMaxThirst >= state.maxThirst && state.currentThirst >= state.maxThirst)
        {
            if (logWarning) Debug.Log("목마름이 이미 가득 차 있어 마실 수 없습니다!");
            return 0;
        }

        // item.Data.value에서 목마름 회복량 추출 (func == 1 인 인덱스 찾기)
        int healAmount = 0;
        if (item.Data.func != null && item.Data.value != null)
        {
            for (int i = 0; i < item.Data.func.Length; i++)
            {
                if (item.Data.func[i] == 1 && i < item.Data.value.Length)
                {
                    healAmount += item.Data.value[i];
                }
            }
        }

        if (healAmount <= 0 && logWarning)
        {
            Debug.LogWarning("[DrinkUsage] 회복량 데이터가 없습니다.");
        }

        return healAmount;
    }
}
