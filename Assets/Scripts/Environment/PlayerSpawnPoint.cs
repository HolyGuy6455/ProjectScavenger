using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Candidate player spawn room marker with 4 editable party slot offsets (1P~4P).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSpawnPoint : MonoBehaviour
    {
        public const int MaxSlots = 4;

        private static readonly Vector3[] DefaultSlots =
        {
            new Vector3(-0.65f, 0f,  0.65f),
            new Vector3( 0.65f, 0f,  0.65f),
            new Vector3(-0.65f, 0f, -0.65f),
            new Vector3( 0.65f, 0f, -0.65f),
        };

#if UNITY_EDITOR
        private static readonly Color[] SlotColors =
        {
            new Color(0.20f, 0.90f, 1.00f, 0.90f), // 1P Cyan
            new Color(0.25f, 0.95f, 0.45f, 0.90f), // 2P Green
            new Color(1.00f, 0.85f, 0.20f, 0.90f), // 3P Yellow
            new Color(1.00f, 0.48f, 0.20f, 0.90f), // 4P Orange
        };
#endif

        [Tooltip("Local-space spawn offsets relative to this marker for 1P..4P.")]
        [SerializeField]
        private Vector3[] slotOffsets =
        {
            new Vector3(-0.65f, 0f,  0.65f),
            new Vector3( 0.65f, 0f,  0.65f),
            new Vector3(-0.65f, 0f, -0.65f),
            new Vector3( 0.65f, 0f, -0.65f),
        };

        public Vector3[] SlotOffsets => slotOffsets;

        private void OnValidate()
        {
            EnsureSlotCount();
        }

        public void EnsureSlotCount()
        {
            if (slotOffsets != null && slotOffsets.Length == MaxSlots) return;

            var resized = new Vector3[MaxSlots];
            for (int i = 0; i < MaxSlots; i++)
            {
                resized[i] = (slotOffsets != null && i < slotOffsets.Length)
                    ? slotOffsets[i]
                    : DefaultSlots[i];
            }
            slotOffsets = resized;
        }

        public Vector3 GetSlotWorldPosition(int slotIndex)
        {
            EnsureSlotCount();
            int idx = Mathf.Abs(slotIndex) % MaxSlots;
            return transform.TransformPoint(slotOffsets[idx]);
        }

        public Vector3[] GetAllSlotWorldPositions()
        {
            EnsureSlotCount();
            var result = new Vector3[MaxSlots];
            for (int i = 0; i < MaxSlots; i++)
            {
                result[i] = transform.TransformPoint(slotOffsets[i]);
            }
            return result;
        }

        public void SetSlotLocalOffset(int slotIndex, Vector3 localOffset)
        {
            EnsureSlotCount();
            if (slotIndex < 0 || slotIndex >= MaxSlots) return;
            slotOffsets[slotIndex] = localOffset;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            DrawSlotGizmos(selected: false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawSlotGizmos(selected: true);
        }

        private void DrawSlotGizmos(bool selected)
        {
            EnsureSlotCount();
            Color prev = Gizmos.color;

            Gizmos.color = new Color(0.2f, 0.9f, 1f, selected ? 0.95f : 0.65f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.05f, 0.25f);

            for (int i = 0; i < MaxSlots; i++)
            {
                Vector3 wp = transform.TransformPoint(slotOffsets[i]);
                Color c = SlotColors[i];
                c.a = selected ? 0.95f : 0.70f;
                Gizmos.color = c;
                Gizmos.DrawLine(transform.position + Vector3.up * 0.05f, wp + Vector3.up * 0.05f);
                Gizmos.DrawSphere(wp + Vector3.up * 0.35f, 0.26f);
                Gizmos.DrawWireSphere(wp + Vector3.up * 0.03f, 0.36f);
            }

            Gizmos.color = prev;
        }
#endif
    }
}
