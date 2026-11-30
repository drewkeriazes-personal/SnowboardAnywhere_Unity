using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// U-58: TS GoggleLens's pass (Resources/GoggleLens.shader) at the end of the frame, after U-56's AtmospherePass and U-50's
    /// snow pass (both at BeforeRenderingPostProcessing, + 0 and + 1) and before the UI. It encodes the display-linear
    /// camera colour to sRGB into a half-float target, builds its mips (TS's lens target), then draws TS's lens shader
    /// from it into a new camera colour. Enqueued per camera by <see cref="GoggleLens"/>.
    /// </summary>
    public sealed class LensPass : ScriptableRenderPass
    {
        /// <summary>the three steps' profiling scopes (their GPU time, LensCheck.Bench)</summary>
        public static readonly ProfilingSampler[] Samplers = { new ProfilingSampler("SA Lens encode"), new ProfilingSampler("SA Lens mips"), new ProfilingSampler("SA Lens") };
        public readonly Material Material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("GoggleLens"));
        static readonly int[] Ids = { Shader.PropertyToID("_SA_Lens0"), Shader.PropertyToID("_SA_Lens1"), Shader.PropertyToID("_SA_Lens2"), Shader.PropertyToID("_SA_Lens3") };
        Lenses.Uniform u;
        string lastLens;
        float lastStrength;

        class BlitData
        {
            public TextureHandle src;
            public Material mat;
            public int pass;
        }

        class MipData
        {
            public TextureHandle mips;
        }

        public LensPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 2;
            requiresIntermediateTexture = true;
        }

        /// <summary>the lens and strength to draw (TS updateLens)</summary>
        public void Set(string lens, float strength)
        {
            if (lens != null && lens == lastLens && strength == lastStrength) return; // no per-frame garbage while the lens holds
            (lastLens, lastStrength, u) = (lens, strength, Lenses.Uniforms(lens, strength));
        }

        /// <summary>the lens uniforms for a target size (TS updateLens and updateSize), also used by LensCheck</summary>
        public void SetUniforms(int w, int h)
        {
            var (lod1, lod2) = Lenses.Lods(w, h);
            float t1 = Mathf.Pow(2, (float)lod1), t2 = Mathf.Pow(2, (float)lod2);
            Material.SetVector(Ids[0], new Vector4((float)u.Tint[0], (float)u.Tint[1], (float)u.Tint[2], (float)u.Gain));
            Material.SetVector(Ids[1], new Vector4((float)u.W[0], (float)u.W[1], (float)u.W[2], (float)u.Local));
            Material.SetVector(Ids[2], new Vector4((float)lod1, (float)lod2, (float)u.Mid, 0));
            Material.SetVector(Ids[3], new Vector4(t1 / w, t1 / h, t2 / w, t2 / h));
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer) return;
            var src = res.activeColorTexture;
            var desc = graph.GetTextureDesc(src);
            SetUniforms(desc.width, desc.height);

            var mips = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
            {
                name = "_SA_LensMips", colorFormat = GraphicsFormat.R16G16B16A16_SFloat, useMipMap = true, autoGenerateMips = false,
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, msaaSamples = MSAASamples.None, clearBuffer = false,
            });
            Blit(graph, src, mips, 0);
            using (var b = graph.AddUnsafePass<MipData>(Samplers[1].name, out var data, Samplers[1]))
            {
                data.mips = mips;
                b.UseTexture(mips, AccessFlags.ReadWrite);
                b.SetRenderFunc((MipData d, UnsafeGraphContext ctx) => CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).GenerateMips(((RTHandle)d.mips).rt));
            }
            desc.name = "_SA_Lens";
            desc.clearBuffer = false;
            var dst = graph.CreateTexture(desc);
            Blit(graph, mips, dst, 1);
            res.cameraColor = dst;
        }

        void Blit(RenderGraph graph, TextureHandle src, TextureHandle dst, int pass)
        {
            var sampler = Samplers[pass == 0 ? 0 : 2];
            using (var b = graph.AddRasterRenderPass<BlitData>(sampler.name, out var data, sampler))
            {
                data.src = src;
                data.mat = Material;
                data.pass = pass;
                b.UseTexture(src);
                b.SetRenderAttachment(dst, 0);
                b.SetRenderFunc((BlitData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, d.pass));
            }
        }
    }
}
