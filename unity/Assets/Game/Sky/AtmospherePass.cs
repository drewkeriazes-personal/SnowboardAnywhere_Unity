using SnowboardAnywhere.Game.World;
using UnityEngine;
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
    /// _CameraDepthTexture: with the U-11 spike terrain the copy came back empty (not chased; see the PR).
    /// </summary>
    public sealed class AtmospherePass : ScriptableRenderPass
    {
        public readonly Material Material;
        static readonly int FrustumId = Shader.PropertyToID("_SA_Frustum"), DepthId = Shader.PropertyToID("_SA_Depth"),
            ParamsId = Shader.PropertyToID("_SA_AtmoParams");
        readonly Vector4[] frustum = new Vector4[3];

        class PassData
        {
            public TextureHandle src, depth;
            public Material mat;
        }

        public AtmospherePass(Material material)
        {
            Material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>().camera;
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

            var src = res.activeColorTexture;
            var desc = graph.GetTextureDesc(src);
            desc.name = "_SA_Atmosphere";
            desc.clearBuffer = false;
            var dst = graph.CreateTexture(desc);
            using (var b = graph.AddRasterRenderPass<PassData>("SA Atmosphere", out var data))
            {
                data.src = src;
                data.depth = res.activeDepthTexture;
                data.mat = Material;
                b.UseTexture(src);
                b.UseTexture(res.activeDepthTexture);
                b.SetRenderAttachment(dst, 0);
                b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    d.mat.SetTexture(DepthId, d.depth);
                    Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 0);
                });
            }
            res.cameraColor = dst;
        }
    }
}
