#if UNITY_EDITOR
using Scavenger.Environment;
using UnityEditor;
using UnityEngine;

namespace Scavenger.Editor
{
    [CustomEditor(typeof(PlayerSpawnPoint))]
    public class PlayerSpawnPointEditor : UnityEditor.Editor
    {
        private static readonly Color[] SlotColors =
        {
            new Color(0.20f, 0.90f, 1.00f, 1f), // 1P
            new Color(0.25f, 0.95f, 0.45f, 1f), // 2P
            new Color(1.00f, 0.85f, 0.20f, 1f), // 3P
            new Color(1.00f, 0.48f, 0.20f, 1f), // 4P
        };

        private GUIStyle _labelStyle;

        private void OnSceneGUI()
        {
            var sp = (PlayerSpawnPoint)target;
            if (sp == null) return;

            sp.EnsureSlotCount();

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12
                };
            }

            Quaternion handleRot = Tools.pivotRotation == PivotRotation.Local
                ? sp.transform.rotation
                : Quaternion.identity;

            for (int i = 0; i < PlayerSpawnPoint.MaxSlots; i++)
            {
                Vector3 wp = sp.GetSlotWorldPosition(i);

                _labelStyle.normal.textColor = SlotColors[i];
                Handles.Label(wp + Vector3.up * 0.95f, (i + 1) + "P", _labelStyle);

                EditorGUI.BeginChangeCheck();
                Vector3 newWp = Handles.PositionHandle(wp, handleRot);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(sp, $"Move Player Spawn Slot {i + 1}P");
                    Vector3 newLocal = sp.transform.InverseTransformPoint(newWp);
                    sp.SetSlotLocalOffset(i, newLocal);
                    EditorUtility.SetDirty(sp);
                }
            }
        }
    }

    [CustomEditor(typeof(ExtractionSpawnPoint))]
    public class ExtractionSpawnPointEditor : UnityEditor.Editor
    {
        private GUIStyle _labelStyle;

        private void OnSceneGUI()
        {
            var ep = (ExtractionSpawnPoint)target;
            if (ep == null) return;

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12
                };
            }

            _labelStyle.normal.textColor = ep.alwaysActive
                ? new Color(0.20f, 1.00f, 0.55f, 1f)
                : new Color(0.85f, 1.00f, 0.30f, 1f);

            string label = ep.alwaysActive ? "EXIT (MAIN)" : "EXIT (RANDOM)";
            Handles.Label(ep.transform.position + Vector3.up * 2.2f, label, _labelStyle);
        }
    }
}
#endif
