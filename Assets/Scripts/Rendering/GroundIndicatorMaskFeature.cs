using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Writes Stencil Bit 1 (value 2) for actors, obstacles, walls, and excluded layers so
/// depth-projected ground indicators only render on walkable ground surfaces without
/// disturbing the existing Stencil Bit 0 (value 1) PlayerSilhouette pass.
/// </summary>
public sealed class GroundIndicatorMaskFeature : ScriptableRendererFeature
{
    public const uint ExcludeRenderingLayerBit = 1u << 7;
    private const string DefaultStencilShaderName = "Hidden/ProjectScavenger/GroundIndicatorBlockStencil";
    private const string DefaultStencilShaderResourcePath = "Shaders/GroundIndicatorBlockStencil";

    [Header("Exclusion Filtering")]
    [Tooltip("Opaque renderers on these GameObject layers will block ground indicator projection.")]
    [SerializeField] private LayerMask excludedLayers = (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 11);

    [Tooltip("When enabled, only objects on Ground Layer Mask can receive the ground indicator.")]
    [SerializeField] private bool onlyRenderOnGroundLayer = false;

    [SerializeField] private LayerMask groundLayerMask = 1 << 10;

    [Header("Shader")]
    [SerializeField] private Shader stencilShader;

    private Material _stencilMaterial;
    private MaskRenderPass _maskPass;

    private static readonly List<Renderer> s_RendererBuffer = new List<Renderer>(16);

    /// <summary>
    /// Marks all renderers in a hierarchy with ExcludeRenderingLayerBit while keeping
    /// existing rendering layer bits (such as Default light layer 0) intact.
    /// </summary>
    public static void MarkExcludedHierarchy(GameObject root)
    {
        if (root == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
        {
            return;
        }

        s_RendererBuffer.Clear();
        root.GetComponentsInChildren(true, s_RendererBuffer);
        for (int i = 0; i < s_RendererBuffer.Count; i++)
        {
            Renderer r = s_RendererBuffer[i];
            if (r == null || r.GetComponent<SectorIndicator>() != null)
            {
                continue;
            }

            r.renderingLayerMask |= ExcludeRenderingLayerBit;
        }
        s_RendererBuffer.Clear();
    }

    public override void Create()
    {
        EnsureMaterial();
        _maskPass ??= new MaskRenderPass();
        _maskPass.renderPassEvent = RenderPassEvent.AfterRenderingOpaques + 1;
        _maskPass.ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (renderingData.cameraData.isPreviewCamera)
        {
            return;
        }

        if (!EnsureMaterial())
        {
            return;
        }

        _maskPass.Setup(_stencilMaterial, excludedLayers, onlyRenderOnGroundLayer, groundLayerMask);
        renderer.EnqueuePass(_maskPass);
    }

    protected override void Dispose(bool disposing)
    {
        if (_stencilMaterial != null)
        {
            CoreUtils.Destroy(_stencilMaterial);
            _stencilMaterial = null;
        }
    }

    private bool EnsureMaterial()
    {
        if (stencilShader == null)
        {
            stencilShader = Resources.Load<Shader>(DefaultStencilShaderResourcePath);
            if (stencilShader == null)
            {
                stencilShader = Shader.Find(DefaultStencilShaderName);
            }
        }

        if (stencilShader == null)
        {
            return false;
        }

        if (_stencilMaterial == null || _stencilMaterial.shader != stencilShader)
        {
            if (_stencilMaterial != null)
            {
                CoreUtils.Destroy(_stencilMaterial);
            }

            _stencilMaterial = CoreUtils.CreateEngineMaterial(stencilShader);
        }

        return _stencilMaterial != null;
    }

    private sealed class MaskRenderPass : ScriptableRenderPass
    {
        private readonly List<ShaderTagId> _shaderTagIds = new List<ShaderTagId>(3)
        {
            new ShaderTagId("SRPDefaultUnlit"),
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly")
        };

        private Material _material;
        private LayerMask _excludedLayers;
        private bool _onlyRenderOnGroundLayer;
        private LayerMask _groundLayerMask;

        public MaskRenderPass()
        {
            profilingSampler = new ProfilingSampler("GroundIndicatorMaskPass");
        }

        public void Setup(Material material, LayerMask excludedLayers, bool onlyRenderOnGroundLayer, LayerMask groundLayerMask)
        {
            _material = material;
            _excludedLayers = excludedLayers;
            _onlyRenderOnGroundLayer = onlyRenderOnGroundLayer;
            _groundLayerMask = groundLayerMask;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null)
            {
                return;
            }

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.isPreviewCamera)
            {
                return;
            }

            UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
            UniversalLightData lightData = frameData.Get<UniversalLightData>();
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

            using (var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out PassData passData, profilingSampler))
            {
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Write);

                DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                    _shaderTagIds,
                    renderingData,
                    cameraData,
                    lightData,
                    cameraData.defaultOpaqueSortFlags);
                drawingSettings.overrideMaterial = _material;
                drawingSettings.overrideMaterialPassIndex = 0;
                drawingSettings.perObjectData = PerObjectData.None;

                int primaryLayerMask = _onlyRenderOnGroundLayer
                    ? ~_groundLayerMask.value
                    : _excludedLayers.value;

                FilteringSettings layerFilter = new FilteringSettings(RenderQueueRange.opaque, primaryLayerMask);
                FilteringSettings renderingLayerFilter = new FilteringSettings(RenderQueueRange.opaque, ~0, ExcludeRenderingLayerBit);

                passData.hasLayerList = primaryLayerMask != 0;
                if (passData.hasLayerList)
                {
                    RendererListParams layerParams = new RendererListParams(renderingData.cullResults, drawingSettings, layerFilter);
                    passData.layerRendererList = renderGraph.CreateRendererList(layerParams);
                    builder.UseRendererList(passData.layerRendererList);
                }

                RendererListParams renderingLayerParams = new RendererListParams(renderingData.cullResults, drawingSettings, renderingLayerFilter);
                passData.renderingLayerRendererList = renderGraph.CreateRendererList(renderingLayerParams);
                builder.UseRendererList(passData.renderingLayerRendererList);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext rgContext) =>
                {
                    if (data.hasLayerList)
                    {
                        rgContext.cmd.DrawRendererList(data.layerRendererList);
                    }
                    rgContext.cmd.DrawRendererList(data.renderingLayerRendererList);
                });
            }
        }

        private sealed class PassData
        {
            public bool hasLayerList;
            public RendererListHandle layerRendererList;
            public RendererListHandle renderingLayerRendererList;
        }
    }
}
