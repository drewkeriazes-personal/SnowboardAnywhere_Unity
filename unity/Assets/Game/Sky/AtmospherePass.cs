using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// U-56: the full-screen atmosphere pass (Resources/SkyAtmosphere.shader), after the opaques and transparents and
    /// before URP's own post-processing. Sky pixels (depth at the far plane) get TS's scattering sky and sun disc;
    /// everything else gets TS's aerial perspective (Atmosphere.ts atmoApply). Both are tone mapped the way three.js
    /// does (ACES filmic at the sky's exposure, then sRGB), so the camera must have URP post-processing off. Enqueued per
    /// camera by <see cref="SkyRig"/>, so no renderer asset carries it. It reads the camera's depth attachment, not
    /// _CameraDepthTexture: with the U-11 spike terrain the copy came back empty (not chased; see the PR). Under MSAA
    /// with a multisampled depth binding it reads every depth sample, so a pixel only partly covered by a surface keeps
    /// its blend with the sky (the shader's _SA_DEPTH_MS); URP's resolved depth keeps the farthest sample only. URP binds
    /// the samples on D3D and on macOS, where it turns its hardware depth resolve off (RenderingUtils
    /// MultisampleDepthResolveSupported); devices that resolve in hardware (Vulkan, iOS Metal) read the resolved depth.
    /// U-57: when <see cref="Clouds"/> is set, it first ray marches the cumulus at half resolution (TS Clouds.render), and
    /// the atmosphere pass composites them over the sky pixels.
    /// </summary>
    public sealed class AtmospherePass : ScriptableRenderPass
    {
        public readonly Material Material;
        /// <summary>the cumulus march (SkyClouds.shader), or null when the weather has none</summary>
        public Material Clouds;
        static readonly int FrustumId = Shader.PropertyToID("_SA_Frustum"), DepthId = Shader.PropertyToID("_SA_Depth"),
            CloudsId = Shader.PropertyToID("_SA_Clouds"), CloudCamId = Shader.PropertyToID("_SA_CloudCam"),
            ParamsId = Shader.PropertyToID("_SA_AtmoParams"), DepthMsId = Shader.PropertyToID("_SA_DepthMS"),
            ClearId = Shader.PropertyToID("_SA_Clear");
        readonly LocalKeyword depthMs;
        readonly Vector4[] frustum = new Vector4[3];
        /// <summary>the two passes' names, which are their profiler markers: the cumulus march, then the atmosphere</summary>
        public static readonly string[] Markers = { "SA Clouds", "SA Atmosphere" };
        /// <summary>whether the last recorded frame read every depth sample (_SA_DEPTH_MS); false without MSAA</summary>
        public bool ReadsDepthSamples { get; private set; }

        class PassData
        {
            public TextureHandle src, depth, clouds;
            public Material mat;
            public bool depthMs;
            /// <summary>the material's _SA_DEPTH_MS keyword, carried here so the render func stays static (no per-frame closure)</summary>
            public LocalKeyword keyword;
        }

        public AtmospherePass(Material material)
        {
            Material = material;
            depthMs = new LocalKeyword(material.shader, "_SA_DEPTH_MS");
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>().camera;
            ReadsDepthSamples = false;
            if (res.isActiveTargetBackBuffer || !res.activeDepthTexture.IsValid()) return;

            // the view ray through a pixel: forward + (2u - 1) right + (2v - 1) up, with unit forward depth
            var t = cam.transform;
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            frustum[0] = t.right * (tanV * cam.aspect);
            frustum[1] = t.up * tanV;
            frustum[2] = t.forward;
            Material.SetVectorArray(FrustumId, frustum);
            // x: pack z of Unity y 0 (the shader's heights are pack z, as TS's three.js y), per frame so an origin rebase holds
            Material.SetVector(ParamsId, new Vector4((float)WorldFrame.Origin.z, 0, 0, 0));
            Color clear = CoreUtils.ConvertSRGBToActiveColorSpace(cam.backgroundColor);
            Material.SetVector(ClearId, new Vector4(clear.r, clear.g, clear.b, cam.clearFlags == CameraClearFlags.SolidColor ? 1 : 0));

            var src = res.activeColorTexture;
            var clouds = TextureHandle.nullHandle;
            if (Clouds != null)
            {
                // TS: half the drawing buffer, half float, bilinear; the camera in three.js world (pack x, z, -y)
                var p = WorldFrame.ToPack(t.position);
                Clouds.SetVectorArray(FrustumId, frustum);
                Clouds.SetVector(CloudCamId, new Vector4((float)p.x, (float)p.z, (float)-p.y, 0));
                var full = graph.GetTextureDesc(src);
                clouds = graph.CreateTexture(new TextureDesc(Mathf.Max(1, full.width / 2), Mathf.Max(1, full.height / 2))
                {
                    name = "_SA_Clouds", colorFormat = GraphicsFormat.R16G16B16A16_SFloat, filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, clearBuffer = false,
                });
                using (var b = graph.AddRasterRenderPass<PassData>(Markers[0], out var data))
                {
                    data.src = src;
                    data.mat = Clouds;
                    b.UseTexture(src);
                    b.SetRenderAttachment(clouds, 0);
                    b.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 0));
                }
            }

            var desc = graph.GetTextureDesc(src);
            desc.name = "_SA_Atmosphere";
            desc.clearBuffer = false;
            var dst = graph.CreateTexture(desc);
            using (var b = graph.AddRasterRenderPass<PassData>(Markers[1], out var data))
            {
                data.src = src;
                data.depth = res.activeDepthTexture;
                // shortcut: where URP resolves the depth in hardware (Vulkan, iOS Metal) the samples are not bound and
                // edges against the sky stay hard (docs/port-decisions.md); MsaaTests pins the bound path on our targets
                data.depthMs = ReadsDepthSamples = graph.GetTextureDesc(res.activeDepthTexture).bindTextureMS;
                data.keyword = depthMs;
                data.mat = Material;
                data.clouds = clouds;
                b.UseTexture(src);
                b.UseTexture(res.activeDepthTexture);
                if (clouds.IsValid()) b.UseTexture(clouds);
                b.SetRenderAttachment(dst, 0);
                b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    d.mat.SetKeyword(d.keyword, d.depthMs);
                    d.mat.SetTexture(d.depthMs ? DepthMsId : DepthId, d.depth);
                    if (d.clouds.IsValid()) d.mat.SetTexture(CloudsId, d.clouds);
                    Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 0);
                });
            }
            res.cameraColor = dst;
        }
    }
}
