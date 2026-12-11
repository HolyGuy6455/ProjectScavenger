using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.Environment
{
    public class ObscurableCeiling : MonoBehaviour
    {
        private static readonly Dictionary<Material, Material> SharedTransparentMaterials = new Dictionary<Material, Material>();
        private static readonly List<ObscurableCeiling> ActiveRoomCeilings = new List<ObscurableCeiling>();

        public static bool HasActiveRoomCeilings => ActiveRoomCeilings.Count > 0;
        public static int ActiveCeilingsVersion { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearSharedMaterials()
        {
            foreach (var mat in SharedTransparentMaterials.Values)
            {
                if (mat != null) Destroy(mat);
            }
            SharedTransparentMaterials.Clear();
            ActiveRoomCeilings.Clear();
            ActiveCeilingsVersion = 0;
        }

        private MeshRenderer meshRenderer;
        private Collider _collider;
        private Material[] originalMaterials;
        private Material[] transparentMaterials;
        private MaterialPropertyBlock propertyBlock;

        private bool isObscured = false;
        private float currentAlpha = 1f;
        private Color tintMultiplier = Color.white;
        public float fadeSpeed = 5f;
        public float targetAlpha = 0.0f;
        [SerializeField] public bool useWideOcclusionCheck = false;

        public float CurrentAlpha => currentAlpha;
        public bool IsOpaqueForUI => currentAlpha >= 0.5f;

        private void Awake()
        {
            meshRenderer = GetComponent<MeshRenderer>();
            _collider = GetComponent<Collider>();
            propertyBlock = new MaterialPropertyBlock();
            if (meshRenderer == null) return;

            Material[] shared = meshRenderer.sharedMaterials;
            if (shared == null || shared.Length == 0) return;

            originalMaterials = new Material[shared.Length];
            transparentMaterials = new Material[shared.Length];
            for (int i = 0; i < shared.Length; i++)
            {
                originalMaterials[i] = shared[i];
                transparentMaterials[i] = shared[i] != null ? GetOrCreateTransparentMaterial(shared[i]) : null;
            }
        }

        private static Material GetOrCreateTransparentMaterial(Material src)
        {
            if (SharedTransparentMaterials.TryGetValue(src, out Material cached) && cached != null)
            {
                return cached;
            }

            var mat = new Material(src);
            // URP Transparent setup
            mat.SetFloat("_Surface", 1);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            SharedTransparentMaterials[src] = mat;
            return mat;
        }

        private void OnEnable()
        {
            if (_collider == null) _collider = GetComponent<Collider>();
            if (!useWideOcclusionCheck && _collider != null && !ActiveRoomCeilings.Contains(this))
            {
                ActiveRoomCeilings.Add(this);
                ActiveCeilingsVersion++;
            }
        }

        private void OnDisable()
        {
            if (ActiveRoomCeilings.Remove(this))
            {
                ActiveCeilingsVersion++;
            }
        }

        public static ObscurableCeiling FindCoveringCeiling(
            Vector3 worldPos,
            Transform ignoredRoot = null,
            ObscurableCeiling preferred = null,
            float maxHeight = 10f)
        {
            if (ActiveRoomCeilings.Count == 0) return null;

            Ray upRay = new Ray(new Vector3(worldPos.x, worldPos.y + 0.5f, worldPos.z), Vector3.up);

            if (preferred != null
                && preferred.isActiveAndEnabled
                && !preferred.useWideOcclusionCheck
                && (ignoredRoot == null || !preferred.transform.IsChildOf(ignoredRoot))
                && preferred.RaycastFromBelow(upRay, maxHeight, out _))
            {
                return preferred;
            }

            ObscurableCeiling bestCeiling = null;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < ActiveRoomCeilings.Count; i++)
            {
                ObscurableCeiling c = ActiveRoomCeilings[i];
                if (c == null || !c.isActiveAndEnabled || c.useWideOcclusionCheck || ReferenceEquals(c, preferred))
                {
                    continue;
                }
                if (ignoredRoot != null && c.transform.IsChildOf(ignoredRoot))
                {
                    continue;
                }
                if (c.RaycastFromBelow(upRay, maxHeight, out float hitDist) && hitDist < bestDist)
                {
                    bestDist = hitDist;
                    bestCeiling = c;
                }
            }

            return bestCeiling;
        }

        private bool RaycastFromBelow(Ray upRay, float maxHeight, out float hitDist)
        {
            hitDist = float.PositiveInfinity;
            if (_collider == null) _collider = GetComponent<Collider>();
            if (_collider == null || !_collider.enabled) return false;

            Bounds b = _collider.bounds;
            Vector3 origin = upRay.origin;
            if (origin.x < b.min.x || origin.x > b.max.x
                || origin.z < b.min.z || origin.z > b.max.z
                || b.max.y < origin.y || b.min.y > origin.y + maxHeight)
            {
                return false;
            }

            if (_collider.Raycast(upRay, out RaycastHit hit, maxHeight))
            {
                hitDist = hit.distance;
                return true;
            }
            return false;
        }

        public void SetObscured(bool state)
        {
            isObscured = state;
        }

        public void SetObscuredImmediate(bool state)
        {
            isObscured = state;
            currentAlpha = state ? targetAlpha : 1f;
            ApplyVisualState();
        }

        public void SetTintMultiplier(Color tint)
        {
            tintMultiplier = tint;
            ApplyVisualState();
        }

        private void Update()
        {
            if (meshRenderer == null || originalMaterials == null || originalMaterials.Length == 0) return;

            float target = isObscured ? targetAlpha : 1f;
            if (Mathf.Abs(currentAlpha - target) > 0.01f)
            {
                currentAlpha = Mathf.Lerp(currentAlpha, target, Time.deltaTime * fadeSpeed);
                if (currentAlpha >= 0.99f)
                {
                    currentAlpha = 1f;
                }
                ApplyVisualState();
            }
        }

        private void ApplyVisualState()
        {
            if (meshRenderer == null || originalMaterials == null || originalMaterials.Length == 0) return;
            if (propertyBlock == null) propertyBlock = new MaterialPropertyBlock();

            bool isOpaque = currentAlpha >= 0.99f;
            bool isNeutralTint = Mathf.Approximately(tintMultiplier.r, 1f)
                && Mathf.Approximately(tintMultiplier.g, 1f)
                && Mathf.Approximately(tintMultiplier.b, 1f);

            Material[] targetMats = isOpaque ? originalMaterials : transparentMaterials;
            Material[] currentMats = meshRenderer.sharedMaterials;
            bool needsSwap = currentMats == null || currentMats.Length != targetMats.Length;
            if (!needsSwap)
            {
                for (int i = 0; i < targetMats.Length; i++)
                {
                    if (currentMats[i] != targetMats[i])
                    {
                        needsSwap = true;
                        break;
                    }
                }
            }
            if (needsSwap)
            {
                meshRenderer.sharedMaterials = targetMats;
            }

            if (isOpaque && isNeutralTint)
            {
                for (int i = 0; i < originalMaterials.Length; i++)
                {
                    meshRenderer.SetPropertyBlock(null, i);
                }
                return;
            }

            for (int i = 0; i < originalMaterials.Length; i++)
            {
                Material orig = originalMaterials[i];
                if (orig == null) continue;

                string colorProp = orig.HasProperty("_BaseColor")
                    ? "_BaseColor"
                    : (orig.HasProperty("_Color") ? "_Color" : null);
                if (colorProp == null) continue;

                Color c = orig.GetColor(colorProp);
                c.r *= tintMultiplier.r;
                c.g *= tintMultiplier.g;
                c.b *= tintMultiplier.b;
                c.a = isOpaque ? c.a : currentAlpha;
                propertyBlock.Clear();
                propertyBlock.SetColor(colorProp, c);
                meshRenderer.SetPropertyBlock(propertyBlock, i);
            }
        }
    }
}
