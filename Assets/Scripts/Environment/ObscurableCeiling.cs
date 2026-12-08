using System.Collections.Generic;
using UnityEngine;

namespace Scavenger.Environment
{
    public class ObscurableCeiling : MonoBehaviour
    {
        private static readonly Dictionary<Material, Material> SharedTransparentMaterials = new Dictionary<Material, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearSharedMaterials()
        {
            foreach (var mat in SharedTransparentMaterials.Values)
            {
                if (mat != null) Destroy(mat);
            }
            SharedTransparentMaterials.Clear();
        }

        private MeshRenderer meshRenderer;
        private Material[] originalMaterials;
        private Material[] transparentMaterials;
        private MaterialPropertyBlock propertyBlock;

        private bool isObscured = false;
        private float currentAlpha = 1f;
        private Color tintMultiplier = Color.white;
        public float fadeSpeed = 5f;
        public float targetAlpha = 0.0f;
        [SerializeField] public bool useWideOcclusionCheck = false;

        private void Awake()
        {
            meshRenderer = GetComponent<MeshRenderer>();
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
