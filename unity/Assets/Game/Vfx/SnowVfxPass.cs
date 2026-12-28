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
            PuffsId = Shader.PropertyToID("_SA_Puffs"), CamUpId = Shader.PropertyToID("_SA_CamUp"), SunId = Shader.PropertyToID("_SA_Sun"),
            SunDirId = Shader.PropertyToID("_SA_SunDir"), SkyId = Shader.PropertyToID("_SA_Sky"), LineId = Shader.PropertyToID("_SA_Line"),
            RiderId = Shader.PropertyToID("_SA_Rider"),
            RingId = Shader.PropertyToID("_SA_Ring"), MotionId = Shader.PropertyToID("_SA_Motion"),
            DriftId = Shader.PropertyToID("_SA_Drift"), CrestsId = Shader.PropertyToID("_SA_Crests"),
            RidgeId = Shader.PropertyToID("_SA_Ridge"), FlakeId = Shader.PropertyToID("_SA_Flake"),
            BlownId = Shader.PropertyToID("_SA_Blown"), WispsId = Shader.PropertyToID("_SA_Wisps"), LowId = Shader.PropertyToID("_SA_Low"),
            LowReachId = Shader.PropertyToID("_SA_LowReach"), LowPaceId = Shader.PropertyToID("_SA_LowPace");

        readonly SnowVfx vfx;
        readonly MaterialPropertyBlock sprayProps = new MaterialPropertyBlock(), snowProps = new MaterialPropertyBlock(),
            puffProps = new MaterialPropertyBlock(), ridgeProps = new MaterialPropertyBlock(),
            lowProps = new MaterialPropertyBlock();

        class PassData
        {
            public Material mat;
            public MaterialPropertyBlock spray, snow, puffs, ridges, low;
            public int sprayN, snowN, puffN, ridgeN, lowN;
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
            SetSpray(fwd);
            Set(snowProps, vp, new Vector4(pos.x, pos.y, pos.z, vfx.Snow.Time), fwd, view, vfx.SnowColor, vfx.Snow.Wind);
            snowProps.SetBuffer(FlakesId, vfx.Snow.Seeds);
            var flake = vfx.Snow.Look;
            snowProps.SetVector(DriftId, new Vector4(vfx.Snow.Drifted.x, vfx.Snow.Drifted.y, (float)flake.Box, 0));
            snowProps.SetVector(FlakeId, new Vector4((float)flake.Least, (float)flake.Spread, (float)flake.Fall, (float)flake.FallSpread));
            SetLight(snowProps, vfx.FlakeSun);
            Vector4 motion = vfx.Motion.Of(cam);
            motion.w = vfx.ReduceMotion ? 0 : 1;
            SetMotion(sprayProps, cam, motion);
            SetMotion(snowProps, cam, motion);
            Set(puffProps, vp, new Vector4(pos.x, pos.y, pos.z, vfx.Puffs.Ring.Time), fwd, view, vfx.SprayColor, Vector2.zero);
            puffProps.SetBuffer(PuffsId, vfx.Puffs.Buffer);

            int ridgeN = vfx.Ridges.Count * Ridges.Vertices;
            int lowN = vfx.Ridges.LowCount * Ridges.LowVertices;
            var eye = new Vector4(pos.x, pos.y, pos.z, vfx.Clock);
            if (ridgeN > 0)
            {
                Set(ridgeProps, vp, eye, fwd, view, vfx.SprayColor, Vector2.zero);
                SetBlown(ridgeProps);
                ridgeProps.SetBuffer(CrestsId, vfx.Ridges.Buffer);
            }
            if (lowN > 0)
            {
                Set(lowProps, vp, eye, fwd, view, vfx.SprayColor, Vector2.zero);
                SetBlown(lowProps);
                lowProps.SetBuffer(WispsId, vfx.Ridges.LowBuffer);
                lowProps.SetVector(LowId, new Vector4(LowSnow.Opacity * (float)vfx.Dry, LowSnow.Height, LowSnow.Width, LowSnow.Sway));
                lowProps.SetVector(LowReachId, new Vector4(LowSnow.NearFrom, LowSnow.NearFull, LowSnow.FarFrom, LowSnow.FarGone));
                lowProps.SetVector(LowPaceId, new Vector4(LowSnow.Pace, (float)LowSnow.Length, 0, 0));
            }

            using (var b = graph.AddRasterRenderPass<PassData>("SA Snow VFX", out var data, Sampler))
            {
                data.mat = vfx.Material;
                data.spray = sprayProps; data.snow = snowProps; data.puffs = puffProps; data.ridges = ridgeProps; data.low = lowProps;
                data.sprayN = sprayN; data.snowN = snowN; data.puffN = puffN; data.ridgeN = ridgeN; data.lowN = lowN;
                b.SetRenderAttachment(res.activeColorTexture, 0);
                b.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                // the spray and the sunlit flakes stand in the sun's shadows
                if (res.mainShadowsTexture.IsValid()) b.UseTexture(res.mainShadowsTexture);
                b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    if (d.ridgeN > 0) // the farthest, so first
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 3, MeshTopology.Triangles, d.ridgeN, 1, d.ridges);
                    if (d.lowN > 0) ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 4, MeshTopology.Triangles, d.lowN, 1, d.low);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 0, MeshTopology.Triangles, d.sprayN * 6, 1, d.spray);
                    if (d.snowN > 0) ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 1, MeshTopology.Triangles, d.snowN * 6, 1, d.snow);
                    if (d.puffN > 0) ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 2, MeshTopology.Triangles, d.puffN * 6, 1, d.puffs);
                });
            }
        }

        /// <summary>what the spray alone reads: its light, the line it keeps clear and its draw order</summary>
        void SetSpray(Vector4 fwd)
        {
            SetLight(sprayProps, vfx.SpraySun);
            float along = Vector3.Dot(fwd, vfx.Travel);
            // only for a camera that looks the way he goes: from the side the spray is what there is to see
            var line = vfx.LineAhead;
            line.w *= Mathf.InverseLerp(0.3f, 0.7f, along);
            sprayProps.SetVector(LineId, line);
            sprayProps.SetVector(RiderId, vfx.Chest);
            // the old spray trails the rider: a camera looking his way has it nearest, so it is drawn last
            bool newestFirst = along > 0;
            sprayProps.SetVector(RingId, new Vector4(vfx.Spray.Head, Spray.Max, newestFirst ? 1 : 0, 0));
        }

        /// <summary>the light and the wind of the settled snow it lifts</summary>
        void SetBlown(MaterialPropertyBlock p)
        {
            SetLight(p, vfx.OpenSun);
            p.SetVector(RidgeId, vfx.Ridges.Wind);
            p.SetVector(BlownId, new Vector4((float)vfx.Blown.East, (float)vfx.Blown.North, (float)vfx.Blown.Length, 0));
        }

        /// <summary>what the lit sprites are lit by</summary>
        void SetLight(MaterialPropertyBlock p, Vector4 sun)
        {
            p.SetVector(SunId, sun);
            p.SetVector(SunDirId, vfx.SunDir);
            p.SetVector(SkyId, vfx.SpraySky);
        }

        /// <summary>what smears along its motion across the eye needs</summary>
        static void SetMotion(MaterialPropertyBlock p, Camera cam, Vector4 motion)
        {
            p.SetVector(CamUpId, cam.transform.up);
            p.SetVector(MotionId, motion);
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
