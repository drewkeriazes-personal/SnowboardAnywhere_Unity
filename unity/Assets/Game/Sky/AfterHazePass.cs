using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Draws the shader passes tagged <see cref="LightMode"/> over the finished picture, behind what stands nearer. For thin
    /// see-through things: they write no depth, so drawn before <see cref="AtmospherePass"/> they would go under the sky and take
    /// the haze of whatever is behind them. Such a pass tone maps and hazes itself (Shaders/Atmosphere.hlsl).
    /// </summary>
    public sealed class AfterHazePass : ScriptableRenderPass
    {
        public const string LightMode = "SnowboardAfterHaze", Marker = "SA After haze";
        static readonly ShaderTagId Tag = new ShaderTagId(LightMode);

        class PassData
        {
            public RendererListHandle Things;
        }

        public AfterHazePass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer || !res.activeDepthTexture.IsValid()) return;
            var rendering = frame.Get<UniversalRenderingData>();
            var draw = RenderingUtils.CreateDrawingSettings(Tag, rendering, frame.Get<UniversalCameraData>(),
                frame.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
            using var b = graph.AddRasterRenderPass<PassData>(Marker, out var data);
            data.Things = graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw,
                new FilteringSettings(RenderQueueRange.all)));
            b.UseRendererList(data.Things);
            b.SetRenderAttachment(res.activeColorTexture, 0);
            b.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
            if (res.mainShadowsTexture.IsValid()) b.UseTexture(res.mainShadowsTexture);
            if (res.additionalShadowsTexture.IsValid()) b.UseTexture(res.additionalShadowsTexture);
            b.SetRenderFunc((PassData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.Things));
        }
    }
}
