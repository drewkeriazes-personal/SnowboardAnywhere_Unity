using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Holds the sun's shadow map still over the snow as the sun turns. Unity lines the map's texels up from the world's
    /// origin, so 4 km out one 0.005 degree step of the sun slides them 36 cm over the ground, and every shadow edge lands on
    /// new texels. The light is turned a hair (<see cref="MaxTilt"/> at most) off the sun, so the texels lie by the camera as
    /// they lay before the step.
    /// </summary>
    public static class SunShadowGrid
    {
        /// <summary>radians (0.04 degrees): under a tenth of the sun's own disc</summary>
        const double MaxTilt = 7e-4;
        /// <summary>
        /// texel sizes to try, each half the last. The URP asset splits four cascades at 1/8, 1/4 and 1/2 and two at 1/16, so
        /// every cascade's texels are one of these sizes and go evenly into the widest one's
        /// </summary>
        const int Halvings = 5;
        static readonly int WorldToShadowId = Shader.PropertyToID("_MainLightWorldToShadow");
        static readonly List<Matrix4x4> maps = new List<Matrix4x4>();

        /// <summary>
        /// The light's rotation for <paramref name="to"/>, the sun's, that keeps the texels at <paramref name="at"/> where
        /// <paramref name="was"/> had them: all the cascades' where the tilt allows, else the near ones'; with the sun square
        /// to the way from the origin no small tilt does, and it is <paramref name="to"/> itself.
        /// </summary>
        public static Quaternion Turn(Quaternion was, Quaternion to, Vector3 at)
        {
            var (texel, sizes) = Widest();
            if (texel <= 0) return to;
            Vector3 right = to * Vector3.right, up = to * Vector3.up, ahead = to * Vector3.forward;
            double r = Dot(right, at), u = Dot(up, at), f = Dot(ahead, at), across = r * r + u * u;
            if (across < 1) return to;
            double slidX = r - Dot(was * Vector3.right, at), slidY = u - Dot(was * Vector3.up, at);
            for (int k = sizes; k > 0; k--, texel /= 2)
            {
                double x = slidX - texel * Math.Round(slidX / texel), y = slidY - texel * Math.Round(slidY / texel);
                // a turn about the light's own way moves no shadow: as much of it as leaves the least tilt
                double roll = (y * r - x * u) / across, tiltX = (x + roll * u) / f, tiltY = (y - roll * r) / f;
                if (!(tiltX * tiltX + tiltY * tiltY < MaxTilt * MaxTilt)) continue;
                return Quaternion.LookRotation(ahead + (float)tiltX * right + (float)tiltY * up,
                    up - (float)roll * right - (float)tiltY * ahead);
            }
            return to;
        }

        /// <summary>m, the widest texel of the shadow map last drawn (0: none was), and how many texel sizes to try from it down</summary>
        static (double texel, int sizes) Widest()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                || !urp.supportsMainLightShadows) return (0, 0);
            maps.Clear();
            Shader.GetGlobalMatrixArray(WorldToShadowId, maps);
            int n = urp.shadowCascadeCount;
            if (maps.Count < n) return (0, 0);
            double across = ((Vector3)maps[n - 1].GetRow(0)).magnitude * urp.mainLightShadowmapResolution;
            return across > 0 ? (1 / across, n > 1 ? Halvings : 1) : (0, 0);
        }

        static double Dot(Vector3 a, Vector3 b) => (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;
    }
}
