using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// Park rails as parks weld them: a deep box beam, a round pipe, two pipes side by side, or one fat pipe lying in the snow,
    /// in chipped enamel, the top ground to bare steel by boards, on splayed legs standing in packed snow. From photos of the RIT
    /// Freeze Fest 2019 rail jam and of Rabbit Hill's park (docs/research/real-structures.md), so the beam's depth and the legs
    /// are estimated. The top is the <see cref="JibShape"/>'s own line and width, the one the board grinds.
    /// </summary>
    static partial class RailKit
    {
        /// <summary>the beam's depth, the rubbed strip down its sides and the bevel at its top edges (m)</summary>
        const double Deep = 0.21, Rubbed = 0.022, Edge = 0.006;
        /// <summary>a double rail's pipes, and how thick a tube's wall is (m)</summary>
        const double PipeR = 0.03, Wall = 0.012;
        /// <summary>how far round from the top a thin pipe and a tube are ground bare (radians)</summary>
        const double ThinWorn = 0.9, TubeWorn = 0.42;
        const double LegEvery = 3.2, LegSplay = 0.24, Plate = 0.012, Sink = 0.35, SeamEvery = 3;
        /// <summary>the uphill end's bend into the ramp: back along the line and down from the top (m)</summary>
        const double NoseBack = 0.45, NoseDown = 0.32;

        static readonly Coat Steel = Coat.Of(Surface.Galvanized, "#8f9294", true), Slot = Coat.Of(Surface.Rubber, "#1b1b1c", true),
            Packed = Coat.Of(Surface.Snow, "#e9eff6");

        public static void Build(BuiltMesh m, JibFrame f, Coat paint)
        {
            double half = f.Jib.HalfTop, under;
            switch (f.Jib.Top)
            {
                case RailTop.Tube: // it lies in the snow, with no legs
                    Pipe(m, f, 0, half, paint, TubeWorn, 28);
                    return;
                case RailTop.FlatBar:
                    Beam(m, f, half, paint);
                    under = Deep;
                    break;
                case RailTop.Double:
                    double r = Math.Min(PipeR, half / 2);
                    foreach (int side in new[] { -1, 1 }) Pipe(m, f, side * (half - r), r, paint, ThinWorn, 12);
                    under = 2 * r;
                    break;
                default:
                    Pipe(m, f, 0, half, paint, ThinWorn, 12);
                    under = 2 * half;
                    break;
            }
            Legs(m, f, under, paint);
        }

        /// <summary>a flat bar: a box beam with its joints and the slots a crew's forks lift it by</summary>
        static void Beam(BuiltMesh m, JibFrame f, double half, Coat paint)
        {
            m.Keep = true;
            double end = f.End;
            var up = new Float3(0, 1, 0);
            var line = new List<(double s, double dz)> { (-NoseBack, -NoseDown) };
            // near, room for the wear's ragged edge
            foreach (double s in f.Samples(m, m.Finest > 0 ? 0.25 : 0.125)) line.Add((s, 0));
            // across the beam from the left foot up over the top: where, and how far down
            var ring = m.Finest <= 0
                ? new (double t, double z)[]
                {
                    (-half, -Deep), (-half, -Rubbed), (-half, -Edge), (-half + Edge, 0), (half - Edge, 0), (half, -Edge),
                    (half, -Rubbed), (half, -Deep), (-half, -Deep),
                }
                : new (double t, double z)[] { (-half, -Deep), (-half, 0), (half, 0), (half, -Deep), (-half, -Deep) };
            // boards rub the paint off the top edge unevenly, more in some places than others
            double Down(double d, double s) =>
                d == -Rubbed ? -Edge - Rubbed * (0.15 + 0.85 * Math.Pow(JibKit.Rough(s + f.Jib.X), 2)) : d;
            double along = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var (s0, z0) = line[i];
                var (s1, z1) = line[i + 1];
                Float3 way = f.At(s1, 0, z1) - f.At(s0, 0, z0);
                for (int k = 0; k + 1 < ring.Length; k++)
                {
                    var (t0, d0) = ring[k];
                    var (t1, d1) = ring[k + 1];
                    // no board slides on the bent end, so it keeps its paint
                    bool bare = i > 0 && (ring.Length > 5 ? k >= 1 && k <= 5 : k == 1);
                    var front = up * (float)(t1 - t0) - f.Right * (float)(d1 - d0);
                    // each welded length has its own scuffs, and each side its own
                    double u = along + 0.47 * Math.Floor(s0 / SeamEvery);
                    m.Quad(f.At(s0, t0, z0 + Down(d0, s0)), f.At(s1, t0, z1 + Down(d0, s1)), f.At(s1, t1, z1 + Down(d1, s1)),
                        f.At(s0, t1, z0 + Down(d1, s0)), front, way, bare ? Steel : paint, u, t0 < 0 ? 0 : 0.6);
                }
                along += way.Magnitude;
            }
            m.Box(f.At(end, 0, -Deep / 2) + f.Forward(end) * 0.004f, f.Right * (float)(2 * half), up * (float)Deep,
                f.Forward(end) * 0.012f, paint, 0.003);
            m.Keep = false;
            void Mark(double s, double down, double deep, double tall, double wide, Coat coat)
            {
                foreach (int side in new[] { -1, 1 })
                    m.Box(f.At(s, side * half, -down), f.Right * (float)deep, up * (float)tall, f.Forward(s) * (float)wide, coat);
            }
            for (double s = SeamEvery; s < end - 1; s += SeamEvery) Mark(s, Deep / 2 + 0.01, 0.003, Deep - 0.03, 0.006, paint.Times(0.2));
            if (end > 4) foreach (double s in new[] { 0.95, 1.4, end - 1.4, end - 0.95 }) Mark(s, Deep * 0.52, 0.004, 0.03, 0.16, Slot);
        }

        /// <summary>the heap of snow shovelled round a pair of legs: broad and low, lying on the deck however that slopes</summary>
        static void Mound(BuiltMesh m, JibFrame f, double s, double reach, double wide, double high)
        {
            if (!m.Shows(high)) return;
            int Round = m.Finest > 0 ? 10 : 28, Rings = m.Finest > 0 ? 3 : 8;
            int first = m.Pos.Count;
            Float3 Skin(double t, double a)
            {
                // lobed and lumpy, as shovelled snow is, and tucked under the deck at its rim
                double r = t * (1 + 0.07 * Math.Sin(2 * a + s) + 0.04 * Math.Sin(5 * a + 3 * s)), ds = r * reach * Math.Cos(a),
                    dt = r * wide * Math.Sin(a);
                double h = high * Math.Pow(0.5 + 0.5 * Math.Cos(Math.PI * t), 1.3) * (1 + 0.16 * Math.Sin(9 * ds + s) * Math.Sin(8 * dt));
                return f.At(s + ds, dt, h - 0.03 - f.Stand(s + ds));
            }
            for (int i = 0; i <= Rings; i++)
                for (int k = 0; k <= Round; k++)
                {
                    double t = (double)i / Rings, a = 2 * Math.PI * k / Round, near = Math.Max(0.02, t);
                    var n = BuiltMesh.Cross(Skin(near, a + 0.05) - Skin(near, a - 0.05), Skin(near + 0.02, a) - Skin(near - 0.02,
                        a)).Normalized;
                    m.Vert(Skin(t, a), n.Y < 0 ? -n : n, t * reach * Math.Cos(a), t * wide * Math.Sin(a), Packed);
                }
            for (int i = 0; i < Rings; i++)
                for (int k = 0; k < Round; k++)
                {
                    int a = first + i * (Round + 1) + k, b = a + Round + 1;
                    m.Face(a, b, b + 1);
                    m.Face(a, b + 1, a + 1);
                }
        }

        /// <summary>pairs of splayed legs, each off a cross plate `under` m below the top, down into a heap of packed snow</summary>
        static void Legs(BuiltMesh m, JibFrame f, double under, Coat paint)
        {
            double half = f.Jib.HalfTop, first = Math.Min(0.6, f.End / 2), run = f.End - 2 * first;
            int n = run < 1 ? 1 : Math.Max(2, (int)Math.Round(run / LegEvery) + 1);
            for (int i = 0; i < n; i++)
            {
                double s = n == 1 ? f.End - first : first + i * run / (n - 1), down = f.Stand(s);
                if (down < under + 0.2) continue; // the rail still lies in its ramp here
                m.Box(f.At(s, 0, -under - Plate / 2), f.Right * (float)(2 * half + 0.05), new Float3(0, (float)Plate, 0),
                    f.Forward(s) * 0.16f, paint);
                m.Keep = m.Finest < 0.3;
                foreach (int side in new[] { -1, 1 })
                {
                    double t = side * (half - 0.012), slope = Math.Min(0.7, LegSplay / (down - under));
                    m.Beam(f.At(s, t, -under - Plate), f.At(s, t + side * slope * (down + Sink - under), -down - Sink), 0.06, 0.06,
                        f.Forward(s), paint, 0.006);
                }
                m.Keep = false;
                Mound(m, f, s, 0.8, Math.Max(0.72, half + 0.5), Math.Min(0.2, 0.55 * (down - under)));
            }
        }
    }
}
