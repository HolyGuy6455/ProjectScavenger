using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Stage-level configuration for random player spawn and extraction zone selection.
    /// Also triggers offline spawn/extraction setup when testing a stage directly without a server.
    /// </summary>
    [DisallowMultipleComponent]
    public class StageSpawnSettings : MonoBehaviour
    {
        [Tooltip("Number of non-alwaysActive ExtractionSpawnPoints to activate per match.")]
        [Min(0)] public int randomExtractionCount = 1;

        [Tooltip("Preferred minimum horizontal distance (meters) from the chosen spawn point for random extractions.")]
        [Min(0f)] public float minExtractionDistanceFromSpawn = 40f;

        private void Start()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                StageSpawnSelector.InitializeOfflineStage(
                    gameObject.scene,
                    randomExtractionCount,
                    minExtractionDistanceFromSpawn);
            }
        }
    }
}
