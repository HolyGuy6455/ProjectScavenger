using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Health의 OnDeath 이벤트를 수신하여, 지정된 LootTable(LootData)에 맞춰 플레이어별 개인 루팅 아이템을 분배합니다.
/// </summary>
[RequireComponent(typeof(Health))]
public class LootDropper : NetworkBehaviour
{
    private ILootTableProvider lootProvider;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            var health = GetComponent<Health>();
            health.OnDeath -= HandleDeath;
            health.OnDeath += HandleDeath;

            lootProvider = GetComponent<ILootTableProvider>();
        }
    }

    private void HandleDeath(DamageInfo info)
    {
        if (!IsServer) return;

        int tableId = lootProvider != null ? lootProvider.GetLootTableId() : 0;
        if (tableId <= 0 || ItemInstanceManager.Instance == null) return;

        ItemInstanceManager.Instance.ServerDistributeDeathLoot(tableId, transform.position + Vector3.up * 0.5f);
    }
}
