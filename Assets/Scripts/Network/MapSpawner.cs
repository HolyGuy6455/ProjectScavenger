using UnityEngine;
using Unity.Netcode;
using Scavenger.Network;

namespace Scavenger.Core
{
    public static class MapSpawner
    {
        public static void SpawnMapObjects()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || !NetworkManager.Singleton.IsServer)
            {
                Debug.LogWarning("[MapSpawner] 서버가 리스닝 중이 아니므로 맵 오브젝트 스폰을 건너뜁니다.");
                return;
            }

            var spawnPoints = Object.FindObjectsOfType<NetworkSpawnPoint>();
            int spawnedCount = 0;

            foreach (var sp in spawnPoints)
            {
                // [기존 몹 소환 무시] 기존의 Enemy 스폰 포인트는 무시합니다. (새로운 MobSpawner가 담당)
                if (sp.spawnType == NetworkSpawnPoint.SpawnType.Enemy)
                {
                    continue;
                }

                GameObject prefab = FindNetworkPrefab(sp.prefabName);

                if (prefab != null)
                {
                    var go = Object.Instantiate(prefab, sp.transform.position, sp.transform.rotation);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, sp.gameObject.scene);
                    var no = go.GetComponent<NetworkObject>();
                    if (no != null)
                    {
                        no.Spawn();
                        spawnedCount++;
                    }
                }
                else
                {
                    Debug.LogError($"[MapSpawner] Could not find NetworkPrefab with name {sp.prefabName} for dynamic spawning!");
                }
            }
            Debug.Log($"[MapSpawner] Successfully dynamically spawned {spawnedCount} map objects.");

            // [신규 몹 스포너 작동]
            var mobSpawners = Object.FindObjectsByType<MobSpawner>(FindObjectsSortMode.None);
            foreach (var spawner in mobSpawners)
            {
                spawner.SpawnMobs();
            }
            Debug.Log($"[MapSpawner] Successfully triggered {mobSpawners.Length} MobSpawners.");

            // Addressables 스테이지 씬에 직접 배치된 ExtractionZone은 클라이언트와 씬 해시가 동기화되지 않으므로
            // 서버에서 동적 NetworkPrefab 스폰으로 교체합니다.
            var sceneExtractionZones = Object.FindObjectsByType<Scavenger.Environment.ExtractionZone>(FindObjectsSortMode.None);
            int spawnedExtractionCount = 0;
            foreach (var sceneZone in sceneExtractionZones)
            {
                if (sceneZone == null || sceneZone.IsSpawned)
                {
                    continue;
                }

                Vector3 pos = sceneZone.transform.position;
                Quaternion rot = sceneZone.transform.rotation;
                Vector3 scale = sceneZone.transform.localScale;
                float extTime = sceneZone.extractionTime;
                var targetScene = sceneZone.gameObject.scene;

                sceneZone.gameObject.SetActive(false);
                Object.Destroy(sceneZone.gameObject);

                GameObject extractionPrefab = FindNetworkPrefab("ExtractionZone");
                if (extractionPrefab == null)
                {
                    Debug.LogError("[MapSpawner] Could not find NetworkPrefab with name ExtractionZone for dynamic spawning!");
                    continue;
                }

                var go = Object.Instantiate(extractionPrefab, pos, rot);
                go.transform.localScale = scale;

                var spawnedZone = go.GetComponent<Scavenger.Environment.ExtractionZone>();
                if (spawnedZone != null)
                {
                    spawnedZone.extractionTime = extTime;
                }

                if (targetScene.IsValid() && targetScene.isLoaded)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, targetScene);
                }

                var no = go.GetComponent<NetworkObject>();
                if (no != null)
                {
                    no.Spawn();
                    spawnedExtractionCount++;
                }
                else
                {
                    Debug.LogError("[MapSpawner] ExtractionZone NetworkPrefab is missing a NetworkObject component!");
                }
            }
            Debug.Log($"[MapSpawner] Dynamically network-spawned {spawnedExtractionCount} scene-placed ExtractionZone(s).");

            var barrierMarkers = Object.FindObjectsByType<Scavenger.Environment.DestructibleBarrierSpawnPoint>(FindObjectsSortMode.None);
            int spawnedBarrierCount = 0;
            foreach (var marker in barrierMarkers)
            {
                if (marker == null || !marker.gameObject.activeInHierarchy)
                {
                    continue;
                }

                GameObject barrierPrefab = FindNetworkPrefab(marker.prefabName);
                if (barrierPrefab == null)
                {
                    Debug.LogError($"[MapSpawner] Could not find NetworkPrefab '{marker.prefabName}' for DestructibleBarrierSpawnPoint '{marker.name}'.");
                    continue;
                }

                var go = Object.Instantiate(barrierPrefab, marker.transform.position, marker.transform.rotation);
                if (marker.gameObject.scene.IsValid() && marker.gameObject.scene.isLoaded)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, marker.gameObject.scene);
                }

                var barrier = go.GetComponent<Scavenger.Environment.DestructibleBarrier>();
                if (barrier != null)
                {
                    barrier.ConfigureServer(marker.barrierSize, marker.maxHealthOverride);
                }

                var no = go.GetComponent<NetworkObject>();
                if (no != null)
                {
                    no.Spawn();
                    spawnedBarrierCount++;
                }
                else
                {
                    Debug.LogError($"[MapSpawner] Barrier prefab '{marker.prefabName}' is missing a NetworkObject component!");
                }

                marker.gameObject.SetActive(false);
            }
            Debug.Log($"[MapSpawner] Dynamically network-spawned {spawnedBarrierCount} DestructibleBarrier(s).");
        }

        private static GameObject FindNetworkPrefab(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName) || NetworkManager.Singleton == null)
            {
                return null;
            }

            foreach (var networkPrefab in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
            {
                if (networkPrefab.Prefab != null && networkPrefab.Prefab.name == prefabName)
                {
                    return networkPrefab.Prefab;
                }
            }
            return null;
        }
    }
}
