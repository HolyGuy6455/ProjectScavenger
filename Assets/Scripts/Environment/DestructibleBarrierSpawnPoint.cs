using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Scene placement marker for a dynamically network-spawned DestructibleBarrier.
    /// </summary>
    public class DestructibleBarrierSpawnPoint : MonoBehaviour
    {
        [Tooltip("NetworkPrefab name in DefaultNetworkPrefabs (e.g. DestructibleDrywall or DestructibleDoor).")]
        public string prefabName = "DestructibleDrywall";

        [Tooltip("Dimensions in marker local space: X = width along wall, Y = height, Z = thickness.")]
        public Vector3 barrierSize = new Vector3(6f, 2.6f, 0.25f);

        [Tooltip("If > 0, overrides the prefab's default Health maxHealth.")]
        public float maxHealthOverride = 0f;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Matrix4x4 prevMatrix = Gizmos.matrix;
            Color prevColor = Gizmos.color;

            Gizmos.matrix = transform.localToWorldMatrix;
            bool isDoor = prefabName != null && prefabName.IndexOf("Door", System.StringComparison.OrdinalIgnoreCase) >= 0;
            Color c = isDoor ? new Color(0.85f, 0.28f, 0.18f, 0.35f) : new Color(0.95f, 0.58f, 0.12f, 0.35f);
            Vector3 center = new Vector3(0f, barrierSize.y * 0.5f, 0f);

            Gizmos.color = c;
            Gizmos.DrawCube(center, barrierSize);
            Gizmos.color = new Color(c.r, c.g, c.b, 0.95f);
            Gizmos.DrawWireCube(center, barrierSize);

            Gizmos.color = prevColor;
            Gizmos.matrix = prevMatrix;
        }
#endif
    }
}
