using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scavenger.Environment
{
    /// <summary>
    /// Shared random selection and offline initialization logic for PlayerSpawnPoint and ExtractionSpawnPoint.
    /// </summary>
    public static class StageSpawnSelector
    {
        public static PlayerSpawnPoint OfflineSelectedSpawnPoint { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            OfflineSelectedSpawnPoint = null;
        }

        public static void ClearOfflineSelection()
        {
            OfflineSelectedSpawnPoint = null;
        }

        public static PlayerSpawnPoint SelectRandomSpawnPoint(IReadOnlyList<PlayerSpawnPoint> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;

            var valid = new List<PlayerSpawnPoint>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                var sp = candidates[i];
                if (sp != null && sp.gameObject.activeInHierarchy)
                {
                    valid.Add(sp);
                }
            }

            if (valid.Count == 0) return null;
            return valid[Random.Range(0, valid.Count)];
        }

        public static List<ExtractionSpawnPoint> SelectExtractionPoints(
            IReadOnlyList<ExtractionSpawnPoint> allMarkers,
            Vector3 chosenSpawnPos,
            int randomCount,
            float minDistance)
        {
            var selected = new List<ExtractionSpawnPoint>();
            if (allMarkers == null || allMarkers.Count == 0) return selected;

            var far = new List<ExtractionSpawnPoint>();
            var near = new List<ExtractionSpawnPoint>();
            float minDistSq = Mathf.Max(0f, minDistance) * Mathf.Max(0f, minDistance);

            for (int i = 0; i < allMarkers.Count; i++)
            {
                var marker = allMarkers[i];
                if (marker == null || !marker.gameObject.activeInHierarchy) continue;

                if (marker.alwaysActive)
                {
                    selected.Add(marker);
                    continue;
                }

                Vector3 delta = marker.transform.position - chosenSpawnPos;
                float xzDistSq = delta.x * delta.x + delta.z * delta.z;
                if (xzDistSq >= minDistSq)
                {
                    far.Add(marker);
                }
                else
                {
                    near.Add(marker);
                }
            }

            int targetRandom = Mathf.Max(0, randomCount);
            if (targetRandom == 0) return selected;

            for (int i = far.Count - 1; i > 0; i--)
            {
                int swapIdx = Random.Range(0, i + 1);
                var tmp = far[i];
                far[i] = far[swapIdx];
                far[swapIdx] = tmp;
            }

            int added = 0;
            for (int i = 0; i < far.Count && added < targetRandom; i++)
            {
                selected.Add(far[i]);
                added++;
            }

            if (added < targetRandom && near.Count > 0)
            {
                near.Sort((a, b) =>
                {
                    Vector3 da = a.transform.position - chosenSpawnPos;
                    Vector3 db = b.transform.position - chosenSpawnPos;
                    float distSqA = da.x * da.x + da.z * da.z;
                    float distSqB = db.x * db.x + db.z * db.z;
                    return distSqB.CompareTo(distSqA);
                });

                for (int i = 0; i < near.Count && added < targetRandom; i++)
                {
                    selected.Add(near[i]);
                    added++;
                }
            }

            return selected;
        }

        public static void InitializeOfflineStage(Scene stageScene, int randomExtractionCount, float minExtractionDistance)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;

            var spawnCandidates = FilterByScene(
                Object.FindObjectsByType<PlayerSpawnPoint>(FindObjectsSortMode.None),
                stageScene);
            OfflineSelectedSpawnPoint = SelectRandomSpawnPoint(spawnCandidates);

            var extractionMarkers = FilterByScene(
                Object.FindObjectsByType<ExtractionSpawnPoint>(FindObjectsSortMode.None),
                stageScene);
            if (extractionMarkers.Count == 0) return;

            Vector3 chosenPos = OfflineSelectedSpawnPoint != null
                ? OfflineSelectedSpawnPoint.transform.position
                : Vector3.zero;
            var chosenExtractions = SelectExtractionPoints(
                extractionMarkers,
                chosenPos,
                randomExtractionCount,
                minExtractionDistance);

            for (int i = 0; i < chosenExtractions.Count; i++)
            {
                var marker = chosenExtractions[i];
                GameObject prefab = Resources.Load<GameObject>("Prefabs/Environment/" + marker.prefabName);
                if (prefab == null)
                {
                    Debug.LogError($"[StageSpawnSelector] Could not load offline extraction prefab 'Prefabs/Environment/{marker.prefabName}'.");
                    continue;
                }

                var go = Object.Instantiate(prefab, marker.transform.position, marker.transform.rotation);
                go.transform.localScale = marker.zoneScale;

                if (stageScene.IsValid() && stageScene.isLoaded)
                {
                    SceneManager.MoveGameObjectToScene(go, stageScene);
                }

                var zone = go.GetComponent<ExtractionZone>();
                if (zone != null)
                {
                    zone.extractionTime = marker.extractionTime;
                }
            }

            for (int i = 0; i < extractionMarkers.Count; i++)
            {
                if (extractionMarkers[i] != null)
                {
                    extractionMarkers[i].gameObject.SetActive(false);
                }
            }
        }

        private static List<T> FilterByScene<T>(T[] items, Scene scene) where T : Component
        {
            var result = new List<T>(items.Length);
            bool filterScene = scene.IsValid();
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                if (filterScene && item.gameObject.scene != scene) continue;
                result.Add(item);
            }
            return result;
        }
    }
}
