using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: draws the spray, the falling snow and the Outrun puffs (SnowParticles.shader) as procedural draws, after U-56's atmosphere
    /// pass. TS draws its points over the finished sky dome and terrain, tone mapped but not fogged; here the atmosphere
    /// pass would overwrite sky pixels (and fog the rest at the terrain's distance), so the particles come after it, test
    /// against the scene depth and do their own tone mapping. Enqueued per camera by <see cref="SnowVfx"/>.
    /// </summary>
    public sealed class SnowVfxPass : ScriptableRenderPass
    {
        /// <summary>the pass's profiling scope (its GPU time, for the cost check)</summary>
        public static readonly ProfilingSampler Sampler = new ProfilingSampler("SA Snow VFX");
        static readonly int VpId = Shader.PropertyToID("_SA_VP"), CamPosId = Shader.PropertyToID("_SA_CamPos"),
            CamFwdId = Shader.PropertyToID("_SA_CamFwd"), ViewId = Shader.PropertyToID("_SA_View"), ColorId = Shader.PropertyToID("_SA_Color"),
            WindId = Shader.PropertyToID("_SA_Wind"), SprayId = Shader.PropertyToID("_SA_Spray"), FlakesId = Shader.PropertyToID("_SA_Flakes"),
            PuffsId = Shader.PropertyToID("_SA_Puffs");

        readonly SnowVfx vfx;
        readonly MaterialPropertyBlock sprayProps = new MaterialPropertyBlock(), snowProps = new MaterialPropertyBlock(),
            puffProps = new MaterialPropertyBlock();

        class PassData
        {
            public Material mat;
            public MaterialPropertyBlock spray, snow, puffs;
            public int sprayN, snowN, puffN;
        }

        public SnowVfxPass(SnowVfx vfx)
        {
            this.vfx = vfx;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 1; // after AtmospherePass
            profilingSampler = Sampler;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var camData = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.activeDepthTexture.IsValid()) return;
            int sprayN = Spray.Max, snowN = vfx.Snow.Count, puffN = vfx.Puffs.Live ? PuffRing.Max : 0;

            var cam = camData.camera;
            var desc = graph.GetTextureDesc(res.activeColorTexture);
            var vp = GL.GetGPUProjectionMatrix(camData.GetProjectionMatrix(), true) * camData.GetViewMatrix(); // always an intermediate texture here
            var view = new Vector4(desc.width, desc.height, cam.projectionMatrix.m11, 0);
            var pos = cam.transform.position;
            Vector4 fwd = cam.transform.forward;
            Set(sprayProps, vp, new Vector4(pos.x, pos.y, pos.z, vfx.Spray.Time), fwd, view, vfx.SprayColor, vfx.Spray.Wind);
            sprayProps.SetBuffer(SprayId, vfx.Spray.Buffer);
            Set(snowProps, vp, new Vector4(pos.x, pos.y, pos.z, vfx.Snow.Time), fwd, view, vfx.SnowColor, vfx.Snow.Wind);
            snowProps.SetBuffer(FlakesId, vfx.Snow.Seeds);
            Set(puffProps, vp, new Vector4(pos.x, pos.y, pos.z, vfx.Puffs.Ring.Time), fwd, view, vfx.SprayColor, Vector2.zero);
            puffProps.SetBuffer(PuffsId, vfx.Puffs.Buffer);

            using (var b = graph.AddRasterRenderPass<PassData>("SA Snow VFX", out var data, Sampler))
            {
                data.mat = vfx.Material;
                data.spray = sprayProps; data.snow = snowProps; data.puffs = puffProps;
                data.sprayN = sprayN; data.snowN = snowN; data.puffN = puffN;
                b.SetRenderAttachment(res.activeColorTexture, 0);
                b.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 0, MeshTopology.Triangles, d.sprayN * 6, 1, d.spray);
                    if (d.snowN > 0) ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 1, MeshTopology.Triangles, d.snowN * 6, 1, d.snow);
                    if (d.puffN > 0) ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 2, MeshTopology.Triangles, d.puffN * 6, 1, d.puffs);
                });
            }
        }

        static void Set(MaterialPropertyBlock p, Matrix4x4 vp, Vector4 camPos, Vector4 fwd, Vector4 view, Vector4 color, Vector2 wind)
        {
            p.SetMatrix(VpId, vp);
            p.SetVector(CamPosId, camPos);
            p.SetVector(CamFwdId, fwd);
            p.SetVector(ViewId, view);
            p.SetVector(ColorId, color);
            p.SetVector(WindId, wind);
        }
    }
}
