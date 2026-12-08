using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.Environment
{
    /// <summary>
    /// Keeps active indoor lights near the camera well under URP's 32-light per-frame UBO budget
    /// so lights never flicker in and out as the player moves across the bunker.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IndoorLightProximityCuller : MonoBehaviour
    {
        [SerializeField, Min(10f)] private float activeRadius = 34f;
        [SerializeField, Range(4, 30)] private int maxActiveLights = 22;

        private struct Entry
        {
            public Light light;
            public float distSqr;
        }

        private readonly List<Light> _lights = new List<Light>();
        private readonly List<Entry> _candidates = new List<Entry>();

        private void Awake()
        {
            _lights.Clear();
            foreach (var l in GetComponentsInChildren<Light>(true))
            {
                if (l != null && l.type != LightType.Directional)
                    _lights.Add(l);
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < _lights.Count; i++)
            {
                if (_lights[i] != null)
                    _lights[i].enabled = true;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || _lights.Count == 0)
                return;

            Camera cam = Camera.main;
            if (cam == null)
                return;

            Vector3 focus = ResolveFocusPoint(cam);
            float radiusSqr = activeRadius * activeRadius;
            _candidates.Clear();

            for (int i = 0; i < _lights.Count; i++)
            {
                Light l = _lights[i];
                if (l == null) continue;

                Vector3 lp = l.transform.position;
                float dx = lp.x - focus.x;
                float dz = lp.z - focus.z;
                float dSqr = dx * dx + dz * dz;
                if (dSqr <= radiusSqr)
                {
                    _candidates.Add(new Entry { light = l, distSqr = dSqr });
                }
                else if (l.enabled)
                {
                    l.enabled = false;
                }
            }

            if (_candidates.Count > maxActiveLights)
                _candidates.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));

            int limit = Mathf.Min(_candidates.Count, maxActiveLights);
            for (int i = 0; i < _candidates.Count; i++)
            {
                bool shouldEnable = i < limit;
                if (_candidates[i].light.enabled != shouldEnable)
                    _candidates[i].light.enabled = shouldEnable;
            }
        }

        private static Vector3 ResolveFocusPoint(Camera cam)
        {
            Transform t = cam.transform;
            Vector3 fwd = t.forward;
            if (fwd.y < -0.05f)
            {
                float distToGround = -t.position.y / fwd.y;
                if (distToGround > 0f && distToGround < 60f)
                    return t.position + fwd * distToGround;
            }
            return t.position;
        }
    }
}
