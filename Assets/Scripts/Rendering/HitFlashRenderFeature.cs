using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP RenderGraph feature that overlays active HitFlashEffect silhouettes after opaques.
/// Skips rendering cleanly when no entities are currently flashing.
/// </summary>
public sealed class HitFlashRenderFeature : ScriptableRendererFeature
{
    private HitFlashPass _pass;

    public override void Create()
    {
        _pass = new HitFlashPass
        {
            renderPassEvent = RenderPassEvent.AfterRenderingOpaques + 2
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (_pass == null || HitFlashEffect.ActiveCount <= 0)
            return;

        if (renderingData.cameraData.isPreviewCamera)
            return;

        renderer.EnqueuePass(_pass);
    }

    private sealed class HitFlashPass : ScriptableRenderPass
    {
        private sealed class PassData
        {
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (HitFlashEffect.ActiveCount <= 0)
                return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.isPreviewCamera)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid())
                return;

            using (IRasterRenderGraphBuilder builder =
                   renderGraph.AddRasterRenderPass<PassData>("HitFlashOverlayPass", out _))
            {
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData _, RasterGraphContext context) =>
                {
                    HitFlashEffect.RenderActiveEffects(context.cmd);
                });
            }
        }
    }
}
