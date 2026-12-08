using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Scene placement marker for a dynamically network-spawned ExtractionZone candidate.
    /// </summary>
    [DisallowMultipleComponent]
    public class ExtractionSpawnPoint : MonoBehaviour
    {
        [Tooltip("NetworkPrefab / Environment prefab name for this extraction zone.")]
        public string prefabName = "ExtractionZone";

        [Tooltip("When true, this extraction zone is always spawned regardless of random auxiliary selection.")]
        public bool alwaysActive;

        [Tooltip("Countdown seconds required to complete extraction.")]
        public float extractionTime = 5.0f;

        [Tooltip("Local scale applied to the spawned ExtractionZone.")]
        public Vector3 zoneScale = Vector3.one;

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            DrawMarkerGizmo(selected: false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawMarkerGizmo(selected: true);
        }

        private void DrawMarkerGizmo(bool selected)
        {
            Matrix4x4 prevMatrix = Gizmos.matrix;
            Color prevColor = Gizmos.color;

            Gizmos.matrix = transform.localToWorldMatrix;

            Vector3 boxSize = Vector3.Scale(new Vector3(4f, 3f, 4f), zoneScale);
            Vector3 boxCenter = new Vector3(0f, boxSize.y * 0.5f, 0f);

            Color fill = alwaysActive
                ? new Color(0.15f, 0.95f, 0.45f, selected ? 0.35f : 0.22f)
                : new Color(0.75f, 0.95f, 0.20f, selected ? 0.30f : 0.16f);
            Color wire = alwaysActive
                ? new Color(0.20f, 1.00f, 0.55f, 0.95f)
                : new Color(0.85f, 1.00f, 0.30f, 0.90f);

            Gizmos.color = fill;
            Gizmos.DrawCube(boxCenter, boxSize);
            Gizmos.color = wire;
            Gizmos.DrawWireCube(boxCenter, boxSize);

            Gizmos.color = prevColor;
            Gizmos.matrix = prevMatrix;
        }
#endif
    }
}
