using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// A faint glow round snow brighter than flat snow in the sun (Resources/SnowGlare.shader): the picture's highlights
    /// at a quarter the size, down twice and back up, then blended straight onto the picture, so it takes no copy of the
    /// frame. Queued after <see cref="AtmospherePass"/>, whose tone mapped output it reads (URP's own bloom runs on linear
    /// light before a tone mapper this game does not use).
    /// </summary>
    public sealed class SnowGlarePass : ScriptableRenderPass
    {
        public const string Marker = "SA Glare";
        const int Bright = 0, Down = 1, Up = 2, Screen = 3, Sizes = 3;
        static readonly int TexelId = Shader.PropertyToID("_SA_GlareTexel");
        public readonly Material Material;
        readonly TextureHandle[] _sizes = new TextureHandle[Sizes];

        class PassData
        {
            public TextureHandle Source;
            public Material Material;
            public int Pass;
            public Vector4 Texel;
        }

        public SnowGlarePass(Material material)
        {
            Material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer) return;
            var picture = res.activeColorTexture;
            var full = graph.GetTextureDesc(picture);
            for (int i = 0; i < Sizes; i++)
                _sizes[i] = graph.CreateTexture(new TextureDesc(Mathf.Max(1, full.width >> (i + 2)), Mathf.Max(1, full.height >> (i + 2)))
                {
                    name = "_SA_Glare", colorFormat = GraphicsFormat.B10G11R11_UFloatPack32, filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, clearBuffer = false,
                });
            Blit(graph, picture, _sizes[0], Bright);
            for (int i = 1; i < Sizes; i++) Blit(graph, _sizes[i - 1], _sizes[i], Down);
            for (int i = Sizes - 1; i > 0; i--) Blit(graph, _sizes[i], _sizes[i - 1], Up);
            Blit(graph, _sizes[0], picture, Screen);
        }

        void Blit(RenderGraph graph, TextureHandle source, TextureHandle target, int pass)
        {
            using var b = graph.AddRasterRenderPass<PassData>(Marker, out var data);
            var size = graph.GetTextureDesc(source);
            data.Source = source;
            data.Material = Material;
            data.Pass = pass;
            data.Texel = new Vector4(1f / size.width, 1f / size.height, 0, 0);
            b.UseTexture(source);
            b.SetRenderAttachment(target, 0, pass >= Up ? AccessFlags.ReadWrite : AccessFlags.WriteAll);
            b.AllowGlobalStateModification(true);
            b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalVector(TexelId, d.Texel);
                Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1, 1, 0, 0), d.Material, d.Pass);
            });
        }
    }
}
