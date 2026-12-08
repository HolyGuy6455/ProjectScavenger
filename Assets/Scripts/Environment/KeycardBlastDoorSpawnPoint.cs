using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Scene placement marker for a dynamically network-spawned KeycardBlastDoor.
    /// </summary>
    public class KeycardBlastDoorSpawnPoint : MonoBehaviour
    {
        [Tooltip("NetworkPrefab name in DefaultNetworkPrefabs.")]
        public string prefabName = "KeycardBlastDoor";

        [Tooltip("Dimensions in marker local space: X = width along doorway, Y = height, Z = thickness.")]
        public Vector3 doorSize = new Vector3(6f, 3.0f, 0.5f);

        [Tooltip("ItemData ID required to unlock this blast door.")]
        public int requiredItemId = 3;

        [Tooltip("Consume one keycard from the active character inventory when opening.")]
        public bool consumeKeycard = true;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Matrix4x4 prevMatrix = Gizmos.matrix;
            Color prevColor = Gizmos.color;

            Gizmos.matrix = transform.localToWorldMatrix;

            Vector3 doorCenter = new Vector3(0f, doorSize.y * 0.5f, 0f);
            Gizmos.color = new Color(0.18f, 0.72f, 0.90f, 0.40f);
            Gizmos.DrawCube(doorCenter, doorSize);
            Gizmos.color = new Color(0.25f, 0.85f, 1.0f, 0.95f);
            Gizmos.DrawWireCube(doorCenter, doorSize);

            Vector3 zoneSize = new Vector3(doorSize.x, 3.0f, Mathf.Max(4.5f, doorSize.z + 4.0f));
            Vector3 zoneCenter = new Vector3(0f, 1.5f, 0f);
            Gizmos.color = new Color(0.25f, 0.85f, 1.0f, 0.45f);
            Gizmos.DrawWireCube(zoneCenter, zoneSize);

            Gizmos.color = prevColor;
            Gizmos.matrix = prevMatrix;
        }
#endif
    }
}
