using System.Collections.Generic;
using UnityEngine;

public class ItemUsageManager : MonoBehaviour
{
    public static ItemUsageManager Instance { get; private set; }

    // func 이름과 효과 구현체를 매핑하는 딕셔너리
    private Dictionary<int, IItemUsage> effectDictionary;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        InitializeEffects();
    }

    private void InitializeEffects()
    {
        effectDictionary = new Dictionary<int, IItemUsage>();

        // 여기에 새로운 아이템 효과(func)가 생길 때마다 추가해주면 됩니다.
        effectDictionary.Add(1, new DrinkUsage());
        effectDictionary.Add(2, new FoodUsage());
        effectDictionary.Add(3, new BuffUsage());
        effectDictionary.Add(4, new RemoveBuffUsage());
    }

    /// <summary>
    /// 아이템의 func 목록 중 하나라도 실행 가능한지 사전 확인합니다.
    /// </summary>
    public bool CanExecuteItemUsage(InventoryItem item, GameObject target)
    {
        if (item == null || item.IsEmpty || item.Data.func == null) return false;

        foreach (int func in item.Data.func)
        {
            if (func == 0) continue;
            if (effectDictionary.TryGetValue(func, out IItemUsage effect) && effect.CanExecute(item, target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 아이템의 func 값에 따라 적절한 효과를 실행합니다.
    /// </summary>
    public bool ExecuteItemUsage(InventoryItem item, GameObject target)
    {
        if (item == null || item.IsEmpty) return false;

        bool anySuccess = false;
        
        if (item.Data.func != null)
        {
            foreach (int func in item.Data.func)
            {
                if (func == 0) continue;
                
                if (effectDictionary.TryGetValue(func, out IItemUsage effect))
                {
                    if (effect.Execute(item, target))
                    {
                        anySuccess = true;
                    }
                }
                else
                {
                    Debug.LogWarning($"[ItemUsageManager] 알 수 없는 아이템 효과(func)입니다: {func}");
                }
            }
        }
        
        return anySuccess;
    }

    public IItemUsage GetUsage(int func)
    {
        if (effectDictionary.TryGetValue(func, out IItemUsage effect))
        {
            return effect;
        }
        return null;
    }
}
