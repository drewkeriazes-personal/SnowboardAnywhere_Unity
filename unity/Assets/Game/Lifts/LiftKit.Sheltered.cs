using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// the lowest roof the pack's own buildings hold over a box on the ground (pack z, infinite in the open), and those roofs'
    /// posts. The box is `length` along (alongX, alongY) and `width` across it, about (x, y)
    /// </summary>
    public delegate (double under, IReadOnlyList<(double x, double y)> posts) RoofOver(double x, double y, double alongX, double alongY,
        double length, double width);

    /// <summary>where a station stands (pack metres), which way is back from the line, and how low a roof over it makes it</summary>
    public readonly struct StationStand
    {
        public readonly double X, Y, Z, BackX, BackY;
        /// <summary>the tallest it may be (m), 0 for the whole station, and where its hut is along it, 0 for none</summary>
        public readonly double High, HutZ;

        public StationStand(double x, double y, double z, double backX, double backY, double high, double hutZ)
        {
            X = x; Y = y; Z = z; BackX = backX; BackY = backY; High = high; HutZ = hutZ;
        }

        public bool Sheltered => High > 0;
    }

    /// <summary>a station under a shelter the map has: its machinery alone, low enough to stay under that roof</summary>
    public static partial class LiftKit
    {
        /// <summary>low stations come in steps of height, so many lifts share a few pieces (m)</summary>
        const double HighStep = 0.5, HighLeast = 1.5, HighMost = 5;
        /// <summary>the lowest roof a bull wheel and a hut go under (m)</summary>
        const double WheelNeeds = 2.4, HutNeeds = 2.6;
        /// <summary>the hut's middle across a low station, its places along it, and half its size with a post's width (m)</summary>
        const double HutX = -1.9, HutHalfX = 1.75, HutHalfZ = 1.55;
        static readonly double[] HutPlaces = { -5.5, 5.5 };

        /// <summary>how a lift's station stands at one end; `roof` null: nothing is over it</summary>
        public static StationStand Stand(LiftRuntime l, bool atB, RoofOver roof)
        {
            var s = l.feature.Stations[atB ? l.feature.Stations.Length - 1 : 0];
            int back = atB ? 1 : -1;
            int end = atB ? l.along.Length - 1 : 0;
            double bx = back * l.along[end][0], by = back * l.along[end][1];
            var (x, y, _) = l.Beside(end, l.Middle);
            var whole = new StationStand(x, y, s[2], bx, by, 0, 0);
            if (roof == null) return whole;
            var (length, width) = LiftRuntime.StationSize(l.Station);
            var (under, posts) = roof(x, y, bx, by, length + 1, width + 0.5);
            if (double.IsInfinity(under)) return whole;
            double high = Math.Max(HighLeast, Math.Min(HighMost, Math.Floor((under - s[2]) / HighStep) * HighStep));
            return new StationStand(s[0], s[1], s[2], bx, by, high, high < HutNeeds ? 0 : HutSpot(posts, s, bx, by));
        }

        /// <summary>the first place for the hut that no post of the shelter stands in</summary>
        static double HutSpot(IReadOnlyList<(double x, double y)> posts, double[] s, double bx, double by)
        {
            foreach (double z in HutPlaces)
            {
                bool clear = true;
                foreach (var (px, py) in posts)
                {
                    double dx = px - s[0], dy = py - s[1];
                    clear &= Math.Abs(dx * by - dy * bx - HutX) > HutHalfX || Math.Abs(dx * bx + dy * by - z) > HutHalfZ;
                }
                if (clear) return z;
            }
            return 0;
        }

        /// <summary>the bull wheel under its beam on two masts, the deck and the hut, all under `high` m</summary>
        public static BuiltMesh Sheltered(double high, double hutZ, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            m.Keep = true;
            m.Box(V(0, high - 0.2, 0.6), X * 0.5f, Y * 0.3f, Z * 7.4f, Zinc, 0.02);
            foreach (var (z, r) in new[] { (3.5, 0.32), (-2.6, 0.16) })
                m.Turned(V(0, -1, z), Y, new[] { (r, 0.0), (r, high + 0.7) }, 16, Zinc);
            m.Keep = false;
            if (high >= WheelNeeds) BullWheel(m, high - 0.5, Rope - RimIn);
            m.Box(V(0, 0.06, -4), X * 5.5f, Y * 0.12f, Z * 6, Deck);
            if (hutZ != 0) Hut(m, HutX, hutZ);
            return m;
        }
    }
}
