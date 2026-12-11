using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Network
{
    public class ItemSpawnArea : MonoBehaviour
    {
        private static readonly List<ItemSpawnArea> _activeAreas = new List<ItemSpawnArea>();
        public static IReadOnlyList<ItemSpawnArea> ActiveAreas => _activeAreas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            _activeAreas.Clear();
        }

        [Header("Spawn Settings")]
        [Tooltip("Loot.tsv에 정의된 루트 테이블 ID를 입력하세요.")]
        public int lootTableId;

        [Header("Direct Spawn Fallback (lootTableId == 0 일 때 사용)")]
        [Tooltip("Loot.tsv 없이 특정 아이템을 확정 스폰할 때 사용합니다. lootTableId > 0 이면 무시됩니다.")]
        public int directItemId;
        [Min(0)]
        public int directSpawnCount;

        private List<ItemSpawnPoint> _spawnPoints;
        private readonly List<ItemSpawnPoint> _shuffledPoints = new List<ItemSpawnPoint>(16);
        private readonly List<int> _rolledItemIds = new List<int>(8);

        private void OnEnable()
        {
            if (!_activeAreas.Contains(this))
            {
                _activeAreas.Add(this);
            }
        }

        private void OnDisable()
        {
            _activeAreas.Remove(this);
        }

        private void Start()
        {
            EnsureSpawnPointsCached();

            bool isOffline = NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening;
            bool isClient = !isOffline && NetworkManager.Singleton.IsClient;
            if ((isOffline || isClient) && ItemInstanceManager.Instance != null)
            {
                ItemInstanceManager.Instance.RequestInitialMapLootForScene(gameObject.scene.handle);
            }
        }

        public void RollSpawnsForClient(List<PersonalLootSpawnEntry> output)
        {
            if (output == null) return;

            EnsureSpawnPointsCached();
            if (_spawnPoints.Count == 0) return;

            _shuffledPoints.Clear();
            _shuffledPoints.AddRange(_spawnPoints);
            ShuffleList(_shuffledPoints);

            if (lootTableId <= 0)
            {
                if (directItemId > 0 && directSpawnCount > 0)
                {
                    int count = Mathf.Min(directSpawnCount, _shuffledPoints.Count);
                    for (int i = 0; i < count; i++)
                    {
                        output.Add(new PersonalLootSpawnEntry
                        {
                            ItemId = directItemId,
                            Quantity = 1,
                            Position = _shuffledPoints[i].transform.position
                        });
                    }
                }
                return;
            }

            LootResolver.RollLootTable(lootTableId, _rolledItemIds, _shuffledPoints.Count);
            for (int i = 0; i < _rolledItemIds.Count; i++)
            {
                output.Add(new PersonalLootSpawnEntry
                {
                    ItemId = _rolledItemIds[i],
                    Quantity = 1,
                    Position = _shuffledPoints[i].transform.position
                });
            }
        }

        private void EnsureSpawnPointsCached()
        {
            if (_spawnPoints == null)
            {
                _spawnPoints = GetComponentsInChildren<ItemSpawnPoint>().ToList();
            }
        }

        private void ShuffleList<T>(List<T> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                T temp = list[i];
                int randomIndex = Random.Range(i, list.Count);
                list[i] = list[randomIndex];
                list[randomIndex] = temp;
            }
        }
    }
}
