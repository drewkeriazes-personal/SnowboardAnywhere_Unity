using System;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Draws the cumulus' shade as a map round the camera, before anything reads it (Resources/CloudShade.shader), and hands
    /// it to every shader lit out of doors (Shaders/CloudShadow.hlsl). A place is looked up by where its ray of light
    /// crosses the clouds' floor, so one read serves the valley and the ridge above it.
    /// </summary>
    public sealed class CloudShadePass : ScriptableRenderPass, IDisposable
    {
        /// <summary>the pass's name, which is its profiler marker</summary>
        public const string Marker = "SA Cloud shade";
        static readonly int MapId = Shader.PropertyToID("_CloudShade"), AtId = Shader.PropertyToID("_CloudShadeAt"),
            LightId = Shader.PropertyToID("_CloudShadeLight"), MiddleId = Shader.PropertyToID("_SA_ShadeMap"),
            LookId = Shader.PropertyToID("_SA_ShadeLook"), SunDirId = Shader.PropertyToID("_SA_CloudSunDir"),
            ParamsId = Shader.PropertyToID("_SA_CloudParams");

        readonly Material _material;
        readonly RTHandle _map;

        class PassData { public Material Material; }

        public CloudShadePass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRendering;
            // half float: 8 bits step on smooth snow
            _map = RTHandles.Alloc(CloudShade.MapTexels, CloudShade.MapTexels, GraphicsFormat.R16_SFloat,
                filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "Cloud shade");
        }

        /// <summary>no cloud throws a shadow until the next <see cref="Aim"/></summary>
        public static void Off()
        {
            Shader.SetGlobalVector(AtId, Vector4.zero);
            Shader.SetGlobalTexture(MapId, Texture2D.whiteTexture); // a compute shader does not run with a texture unset
        }

        /// <summary>
        /// The map for a camera at <paramref name="eye"/> (Unity world): <paramref name="light"/> toward the sun or moon (pack
        /// axes, unit, over the horizon), the clouds' seconds of wind and coverage, and the most they take of the light.
        /// </summary>
        public void Aim(Vector3 eye, double[] light, double time, double cover, double strength)
        {
            double east = light[0] / light[2], north = light[1] / light[2], texel = CloudShade.MapSize / CloudShade.MapTexels;
            var at = WorldFrame.ToPack(eye);
            // moved by whole texels, or the soft edges would shimmer as he rides
            double x = Math.Round((at.x + east * (CloudShade.Floor - at.z)) / texel) * texel;
            double y = Math.Round((at.y + north * (CloudShade.Floor - at.z)) / texel) * texel;
            _material.SetVector(MiddleId, new Vector4((float)x, (float)y, (float)CloudShade.MapSize, CloudShade.MapTexels));
            _material.SetVector(LookId,
                new Vector4((float)strength, (float)CloudShade.Extinction, CloudShade.Steps, (float)CloudShade.MapEase));
            _material.SetVector(SunDirId, new Vector4((float)light[0], (float)light[2], (float)-light[1], 0)); // three.js world
            _material.SetVector(ParamsId, new Vector4((float)time, (float)cover, 0, 0));

            var middle = WorldFrame.ToUnity(x, y, CloudShade.Floor);
            float scale = (float)(1 / CloudShade.MapSize);
            Shader.SetGlobalTexture(MapId, _map.rt);
            Shader.SetGlobalVector(AtId, new Vector4(scale, 0.5f - middle.x * scale, 0.5f - middle.z * scale, 1));
            Shader.SetGlobalVector(LightId, new Vector4((float)east, (float)north, middle.y, 0));
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            using var b = graph.AddRasterRenderPass<PassData>(Marker, out var data);
            data.Material = _material;
            b.SetRenderAttachment(graph.ImportTexture(_map), 0, AccessFlags.WriteAll);
            b.AllowPassCulling(false); // its readers take the map as a global, which the graph does not see
            b.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, new Vector4(1, 1, 0, 0), d.Material, 0));
        }

        public void Dispose()
        {
            Off();
            _map.Release();
            CoreUtils.Destroy(_material);
        }
    }
}
