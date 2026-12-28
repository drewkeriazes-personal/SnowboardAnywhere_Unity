using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// Settled snow the wind lifts, on the GPU for SnowParticles.shader to stream torn snow down: <see cref="RidgeSnow"/>'s
    /// crests, each a fan of long ribbons over its lee, and <see cref="LowSnow"/>'s wisps, a few short ones along the ground.
    /// In a lull or on a calm day nothing is looked for and nothing is drawn.
    /// </summary>
    public sealed class Ridges : IDisposable
    {
        /// <summary>vertices a crest draws (the shader's RIBBONS of STEPS quads)</summary>
        public const int Vertices = 8 * 8 * 6;
        /// <summary>cells looked at a frame: the whole grid in about six seconds; each reads the ground a dozen times or more</summary>
        const int CellsAFrame = 6;
        /// <summary>looked for this long before a gust lifts snow (s), so a sweep of the grid is done when it does</summary>
        public const double Ahead = 8;
        /// <summary>vertices a wisp draws (the shader's STRANDS of LowSnow.Steps quads)</summary>
        public const int LowVertices = 6 * LowSnow.Steps * 6;
        /// <summary>wisps looked at a frame: all of them in under a second</summary>
        const int WispsAFrame = 16;

        readonly RidgeSnow crests;
        readonly LowSnow low;
        readonly GraphicsBuffer buffer, lowBuffer;
        int frame = -1;

        public Ridges(Func<double, double, double> ground, Func<double, double, double> stand, Func<double, double, double> rock)
        {
            crests = new RidgeSnow(ground, stand);
            low = new LowSnow(ground, stand, rock);
            lowBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, LowSnow.Side * LowSnow.Side, Marshal.SizeOf<LowSnow.Wisp>());
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, RidgeSnow.Side * RidgeSnow.Side,
                Marshal.SizeOf<RidgeSnow.Crest>());
        }

        public GraphicsBuffer Buffer => buffer;
        /// <summary>crests drawn now</summary>
        public int Count { get; private set; }
        public GraphicsBuffer LowBuffer => lowBuffer;
        /// <summary>wisps drawn now</summary>
        public int LowCount { get; private set; }
        /// <summary>xy the wind over them (Unity x, z; m/s), z how much snow it lifts, w how much the air hides a metre</summary>
        public Vector4 Wind { get; private set; }

        /// <summary>once a frame, for the camera about to draw</summary>
        /// <param name="wind">the way it blows (Unity x, z)</param>
        /// <param name="speed">m/s on an open ridge</param>
        /// <param name="soon">m/s there <see cref="Ahead"/> s on</param>
        /// <param name="dry">0..1: how loose and dry the snow on the ground is</param>
        public void Look(Vector3 camera, Vector2 wind, double speed, double soon, double dry, SkyLight light, bool all = false)
        {
            if (frame == Time.frameCount && !all) return;
            frame = Time.frameCount;
            double lift = RidgeSnow.Lift(speed);
            var (x, y, z) = WorldFrame.ToPack(camera);
            var way = wind.normalized * (float)speed;
            Wind = new Vector4(way.x, way.y, (float)lift, (float)Haze(light.Atmo, z));
            Count = LowCount = 0;
            if (lift <= 0 && RidgeSnow.Lift(soon) <= 0) return;
            crests.Look(x, y, wind.x, wind.y, all ? RidgeSnow.Side * RidgeSnow.Side : CellsAFrame);
            if (dry > 0) low.Look(x, y, wind.x, wind.y, all ? LowSnow.Side * LowSnow.Side : WispsAFrame);
            if (lift <= 0) return;
            buffer.SetData(crests.Live);
            Count = crests.Live.Count;
            if (!(dry > 0)) return;
            lowBuffer.SetData(low.Live);
            LowCount = low.Live.Count;
        }

        /// <summary>the haze's and the fog's extinction at this height (per metre), as SkyAtmosphere.shader's AtmoLayer has them</summary>
        static double Haze(float[] a, double z) => Layer(a, 0, z) + Layer(a, 32, z);

        static double Layer(float[] a, int at, double z) => a[at] * Math.Exp(Math.Clamp(-(z - a[at + 2]) * a[at + 1], -80, 80));

        public void Dispose()
        {
            buffer.Release();
            lowBuffer.Release();
        }
    }
}
