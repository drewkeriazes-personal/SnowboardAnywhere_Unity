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
    /// from it into a new camera colour. Enqueued per camera by <see cref="GoggleLens"/>. The same draw adds the sun's glare
    /// (<see cref="LensGlare"/>), which the shader fades by how much of the sun the camera's depth leaves clear, and looks each
    /// pixel up through the lens's curve (<see cref="LensCurve"/>). With no tint a single draw curves the picture.
    /// </summary>
    public sealed class LensPass : ScriptableRenderPass
    {
        /// <summary>the three steps' profiling scopes (their GPU time, LensCheck.Bench)</summary>
        public static readonly ProfilingSampler[] Samplers = { new ProfilingSampler("SA Lens encode"), new ProfilingSampler("SA Lens mips"), new ProfilingSampler("SA Lens") };
        public readonly Material Material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("GoggleLens"));
        static readonly int[] Ids = { Shader.PropertyToID("_SA_Lens0"), Shader.PropertyToID("_SA_Lens1"), Shader.PropertyToID("_SA_Lens2"), Shader.PropertyToID("_SA_Lens3") };
        /// <summary>toward the sun, and the share of it the sky lets through to this camera (SkyRig.Shade.cs); 0 without a sky</summary>
        static readonly int SunSeenId = Shader.PropertyToID("_SA_SunSeen");
        static readonly int SunId = Shader.PropertyToID("_SA_GlareSun"), ColourId = Shader.PropertyToID("_SA_GlareColour"),
            HaloId = Shader.PropertyToID("_SA_GlareHalo"), GhostsId = Shader.PropertyToID("_SA_Ghosts"),
            DepthId = Shader.PropertyToID("_SA_Depth"), DepthMsId = Shader.PropertyToID("_SA_DepthMS"),
            BendId = Shader.PropertyToID("_SA_LensBend"), SizeId = Shader.PropertyToID("_SA_LensSize");
        /// <summary>the shader's passes: to the encoded target, the lens from it, and the curve alone</summary>
        const int Encode = 0, Lens = 1, Curve = 3;
        /// <summary>draw the sun's glare</summary>
        public bool Glare = true;
        /// <summary>the lens worn tints the view; without, only the curve is drawn</summary>
        public bool Tints = true;
        readonly LocalKeyword depthMs;
        readonly Vector4[] ghosts = new Vector4[LensGlare.Ghosts.Length];
        Color ghostColour;
        Lenses.Uniform u;
        string lastLens;
        float lastStrength;

        class BlitData
        {
            public TextureHandle src;
            public Material mat;
            public int pass;
            /// <summary>what stands in front of the sun, for the glare; not valid for the other steps</summary>
            public TextureHandle depth;
            public bool samples;
            public LocalKeyword keyword;
        }

        class MipData
        {
            public TextureHandle mips;
        }

        public LensPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 2;
            requiresIntermediateTexture = true;
            depthMs = new LocalKeyword(Material.shader, "_SA_DEPTH_MS");
        }

        /// <summary>the lens and strength to draw (TS updateLens)</summary>
        public void Set(string lens, float strength)
        {
            if (lens != null && lens == lastLens && strength == lastStrength) return; // no per-frame garbage while the lens holds
            (lastLens, lastStrength, u) = (lens, strength, Lenses.Uniforms(lens, strength));
            var c = LensGlare.Colour(lens);
            ghostColour = new Color((float)c[0], (float)c[1], (float)c[2]);
        }

        /// <summary>the curve to draw with: a flat one leaves each pixel where it is</summary>
        public void SetBend(LensCurve bend)
        {
            var (ax, ay, k, gain) = bend.Uniform;
            Material.SetVector(BendId, new Vector4((float)ax, (float)ay, (float)k, (float)gain));
        }

        /// <summary>the glare's uniforms for a camera: none without a sun in its view, or with no depth to look for it in</summary>
        void SetGlare(Camera cam, bool hasDepth)
        {
            Vector4 sun = Glare && hasDepth ? Shader.GetGlobalVector(SunSeenId) : Vector4.zero;
            var t = cam.transform;
            var v = LensGlare.Of(Vector3.Dot(sun, t.right), Vector3.Dot(sun, t.up), Vector3.Dot(sun, t.forward),
                Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), cam.aspect, sun.w * lastStrength);
            Material.SetVector(SunId, new Vector4((float)v.X, (float)v.Y, (float)v.Strength, (float)v.Reach));
            Material.SetVector(ColourId, new Vector4(ghostColour.r, ghostColour.g, ghostColour.b, cam.aspect));
            Material.SetVector(HaloId, new Vector4((float)LensGlare.HaloPeak, (float)(LensGlare.HaloSize * LensGlare.HaloSize),
                (float)LensGlare.DarkShare, (float)LensGlare.GroundHalo));
            for (int i = 0; i < ghosts.Length; i++)
            {
                var g = LensGlare.Ghosts[i];
                ghosts[i] = new Vector4((float)(v.X * g.Along), (float)(v.Y * g.Along), (float)(1 / (g.Radius * g.Radius)),
                    (float)(g.Peak * v.GhostShare));
            }
            Material.SetVectorArray(GhostsId, ghosts);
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
            Material.SetVector(SizeId, new Vector4(desc.width, desc.height));
            if (!Tints)
            {
                res.cameraColor = Drawn(graph, src, desc, Curve);
                return;
            }
            SetUniforms(desc.width, desc.height);
            var depth = res.activeDepthTexture;
            SetGlare(frame.Get<UniversalCameraData>().camera, depth.IsValid());

            var mips = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
            {
                name = "_SA_LensMips", colorFormat = GraphicsFormat.R16G16B16A16_SFloat, useMipMap = true, autoGenerateMips = false,
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, msaaSamples = MSAASamples.None, clearBuffer = false,
            });
            Blit(graph, src, mips, Encode);
            using (var b = graph.AddUnsafePass<MipData>(Samplers[1].name, out var data, Samplers[1]))
            {
                data.mips = mips;
                b.UseTexture(mips, AccessFlags.ReadWrite);
                b.SetRenderFunc((MipData d, UnsafeGraphContext ctx) => CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd).GenerateMips(((RTHandle)d.mips).rt));
            }
            res.cameraColor = Drawn(graph, mips, desc, Lens, depth);
        }

        /// <summary>a new camera colour like <paramref name="desc"/>, drawn from <paramref name="src"/></summary>
        TextureHandle Drawn(RenderGraph graph, TextureHandle src, TextureDesc desc, int pass, TextureHandle depth = default)
        {
            desc.name = "_SA_Lens";
            desc.clearBuffer = false;
            var dst = graph.CreateTexture(desc);
            Blit(graph, src, dst, pass, depth);
            return dst;
        }

        void Blit(RenderGraph graph, TextureHandle src, TextureHandle dst, int pass, TextureHandle depth = default)
        {
            var sampler = Samplers[pass == Encode ? 0 : 2];
            using (var b = graph.AddRasterRenderPass<BlitData>(sampler.name, out var data, sampler))
            {
                data.src = src;
                data.mat = Material;
                data.pass = pass;
                data.depth = depth;
                data.samples = depth.IsValid() && graph.GetTextureDesc(depth).bindTextureMS;
                data.keyword = depthMs;
                b.UseTexture(src);
                if (depth.IsValid()) b.UseTexture(depth);
                b.SetRenderAttachment(dst, 0);
                b.SetRenderFunc((BlitData d, RasterGraphContext ctx) =>
                {
                    if (d.depth.IsValid())
                    {
                        d.mat.SetKeyword(d.keyword, d.samples);
                        d.mat.SetTexture(d.samples ? DepthMsId : DepthId, d.depth);
                    }
                    Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, d.pass);
                });
            }
        }
    }
}
