using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// Snow blowing off the ridges when it is windy: <see cref="RidgeSnow"/>'s crests on the GPU, each a fan of long
    /// ribbons over its lee that SnowParticles.shader streams torn snow down from the clock. On a calm day nothing is
    /// looked for and nothing is drawn.
    /// </summary>
    public sealed class Ridges : IDisposable
    {
        /// <summary>vertices a crest draws (the shader's RIBBONS of STEPS quads)</summary>
        public const int Vertices = 8 * 8 * 6;
        /// <summary>cells looked at a frame: the whole grid in about six seconds; each reads the ground a dozen times or more</summary>
        const int CellsAFrame = 6;

        readonly RidgeSnow crests;
        readonly GraphicsBuffer buffer;
        int frame = -1;

        public Ridges(Func<double, double, double> ground, Func<double, double, double> stand)
        {
            crests = new RidgeSnow(ground, stand);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, RidgeSnow.Side * RidgeSnow.Side,
                Marshal.SizeOf<RidgeSnow.Crest>());
        }

        public GraphicsBuffer Buffer => buffer;
        /// <summary>crests drawn now</summary>
        public int Count { get; private set; }
        /// <summary>xy the wind over them (Unity x, z; m/s), z how much snow it lifts, w how much the air hides a metre</summary>
        public Vector4 Wind { get; private set; }

        /// <summary>once a frame, for the camera about to draw</summary>
        /// <param name="wind">the way it blows (Unity x, z)</param>
        /// <param name="speed">m/s over the canopy</param>
        public void Look(Vector3 camera, Vector2 wind, double speed, SkyLight light, bool all = false)
        {
            if (frame == Time.frameCount && !all) return;
            frame = Time.frameCount;
            double lift = RidgeSnow.Lift(speed);
            var (x, y, z) = WorldFrame.ToPack(camera);
            var way = wind.normalized * (float)RidgeSnow.Speed(speed);
            Wind = new Vector4(way.x, way.y, (float)lift, (float)Haze(light.Atmo, z));
            if (lift <= 0)
            {
                Count = 0;
                return;
            }
            crests.Look(x, y, wind.x, wind.y, all ? RidgeSnow.Side * RidgeSnow.Side : CellsAFrame);
            buffer.SetData(crests.Live);
            Count = crests.Live.Count;
        }

        /// <summary>the haze's and the fog's extinction at this height (per metre), as SkyAtmosphere.shader's AtmoLayer has them</summary>
        static double Haze(float[] a, double z) => Layer(a, 0, z) + Layer(a, 32, z);

        static double Layer(float[] a, int at, double z) => a[at] * Math.Exp(Math.Clamp(-(z - a[at + 2]) * a[at + 1], -80, 80));

        public void Dispose() => buffer.Release();
    }
}
