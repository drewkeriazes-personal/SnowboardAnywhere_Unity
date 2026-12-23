using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A flat-bar park rail as parks weld them: a deep box beam in chipped yellow enamel, its top edge ground to bare steel by
    /// boards, on splayed legs standing in packed snow. From photos of the RIT Freeze Fest 2019 rail jam
    /// (docs/research/real-structures.md), so the beam's depth and the legs are estimated. The top is the
    /// <see cref="JibShape"/>'s own line and width, the one the board grinds.
    /// </summary>
    public static class RailKit
    {
        /// <summary>the beam's depth, the rubbed strip down its sides and the bevel at its top edges (m)</summary>
        const double Deep = 0.21, Rubbed = 0.022, Edge = 0.006;
        const double LegEvery = 3.2, LegSplay = 0.24, Sink = 0.35, SeamEvery = 3;
        /// <summary>the uphill end's bend into the ramp: back along the line and down from the top (m)</summary>
        const double NoseBack = 0.45, NoseDown = 0.32;

        static readonly Coat Yellow = Coat.Of(Surface.WornPaint, "#d2a12a", true), Steel = Coat.Of(Surface.Galvanized, "#8f9294", true),
            Weld = Coat.Of(Surface.WornPaint, "#4d4212", true), Slot = Coat.Of(Surface.Rubber, "#1b1b1c", true),
            Packed = Coat.Of(Surface.Snow, "#e9eff6");

        /// <summary>a smooth uneven 0 to 1 along the rail, the same every run</summary>
        static double Rough(double s) => 0.5 + 0.25 * Math.Sin(7.3 * s) + 0.25 * Math.Sin(17.9 * s + 1.7);

        /// <summary>the rail about its uphill end's top, `origin` in pack metres</summary>
        public static BuiltMesh FlatBar(JibShape j, (double x, double y, double z) origin, double finest = 0)
        {
            var m = new BuiltMesh(finest) { Keep = true };
            Float3 At(double s, double t, double dz)
            {
                j.Point(s, t, out double x, out double y);
                double top = j.TopAt(Math.Max(0, Math.Min(j.PlanLength, s)), out _);
                return new Float3((float)(x - origin.x), (float)(top + dz - origin.z), (float)(y - origin.y));
            }
            double half = j.HalfTop;
            var right = (At(0, 1, 0) - At(0, 0, 0)).Normalized;
            var up = new Float3(0, 1, 0);
            var line = new List<(double s, double dz)> { (-NoseBack, -NoseDown) };
            var top = new List<double>(Samples(j));
            if (m.Shows(Rubbed)) for (double s = 0.125; s < j.PlanLength; s += 0.25) top.Add(s); // room for the wear's ragged edge
            top.Sort();
            foreach (double s in m.Thinned(top, s => At(s, 0, 0))) line.Add((s, 0));
            // across the beam from the left foot up over the top: where, how far down, and which way that strip faces
            var ring = m.Shows(Rubbed)
                ? new (double t, double z)[]
                {
                    (-half, -Deep), (-half, -Rubbed), (-half, -Edge), (-half + Edge, 0), (half - Edge, 0), (half, -Edge),
                    (half, -Rubbed), (half, -Deep), (-half, -Deep),
                }
                : new (double t, double z)[] { (-half, -Deep), (-half, 0), (half, 0), (half, -Deep), (-half, -Deep) };
            // boards rub the paint off the top edge unevenly, more in some places than others
            double Down(double d, double s) => d == -Rubbed ? -Edge - Rubbed * (0.15 + 0.85 * Math.Pow(Rough(s + j.X), 2)) : d;
            double along = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var (s0, z0) = line[i];
                var (s1, z1) = line[i + 1];
                Float3 way = At(s1, 0, z1) - At(s0, 0, z0);
                for (int k = 0; k + 1 < ring.Length; k++)
                {
                    var (t0, d0) = ring[k];
                    var (t1, d1) = ring[k + 1];
                    // no board slides on the bent end, so it keeps its paint
                    bool bare = i > 0 && (ring.Length > 5 ? k >= 1 && k <= 5 : k == 1);
                    var front = up * (float)(t1 - t0) - right * (float)(d1 - d0);
                    // each welded length has its own scuffs, and each side its own
                    double u = along + 0.47 * Math.Floor(s0 / SeamEvery);
                    m.Quad(At(s0, t0, z0 + Down(d0, s0)), At(s1, t0, z1 + Down(d0, s1)), At(s1, t1, z1 + Down(d1, s1)),
                        At(s0, t1, z0 + Down(d1, s0)), front, way, bare ? Steel : Yellow, u, t0 < 0 ? 0 : 0.6);
                }
                along += way.Magnitude;
            }
            double end = j.PlanLength;
            Float3 Fwd(double s) => (At(Math.Min(end, s + 0.05), 0, 0) - At(Math.Max(0, s - 0.05), 0, 0)).Normalized;
            m.Box(At(end, 0, -Deep / 2) + Fwd(end) * 0.004f, right * (float)(2 * half), up * (float)Deep, Fwd(end) * 0.012f, Yellow,
                0.003);
            m.Keep = false;
            for (double s = SeamEvery; s < end - 1; s += SeamEvery) Seam(m, At, Fwd, s, half, right);
            Slots(m, At, Fwd, half, right, end);
            int legs = Math.Max(2, (int)Math.Round((end - 1.2) / LegEvery) + 1);
            for (int i = 0; i < legs; i++) Legs(m, j, At, Fwd, 0.6 + i * (end - 1.2) / (legs - 1), right);
            return m;
        }

        /// <summary>the plan distances to sweep at: every kink, and every 25 cm between for the stand's rise</summary>
        internal static List<double> Samples(JibShape j)
        {
            var s = new List<double>();
            for (double d = 0; d < j.PlanLength; d += 0.25) s.Add(d);
            foreach (double b in j.Breaks) s.Add(b);
            s.Sort();
            for (int i = s.Count - 1; i > 0; i--) if (s[i] - s[i - 1] < 1e-3) s.RemoveAt(i);
            return s;
        }

        /// <summary>where two lengths of beam meet: a thin dark line down each side</summary>
        static void Seam(BuiltMesh m, Func<double, double, double, Float3> at, Func<double, Float3> fwd, double s, double half,
            Float3 right)
        {
            foreach (int side in new[] { -1, 1 })
                m.Box(at(s, side * half, -Deep / 2 - 0.01), right * 0.003f, new Float3(0, (float)(Deep - 0.03), 0), fwd(s) * 0.006f,
                    Weld);
        }

        /// <summary>the slots a crew's forks lift it by, two near each end</summary>
        static void Slots(BuiltMesh m, Func<double, double, double, Float3> at, Func<double, Float3> fwd, double half, Float3 right,
            double end)
        {
            foreach (double s in new[] { 0.95, 1.4, end - 1.4, end - 0.95 })
                foreach (int side in new[] { -1, 1 })
                    m.Box(at(s, side * half, -Deep * 0.52), right * 0.004f, new Float3(0, 0.03f, 0), fwd(s) * 0.16f, Slot);
        }

        /// <summary>the heap of snow shovelled round a pair of legs: broad and low, lying on the deck however that slopes</summary>
        static void Mound(BuiltMesh m, JibShape j, Func<double, double, double, Float3> at, double s, double reach, double wide,
            double high)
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
                return at(s + ds, dt, h - 0.03 - j.StandAt(Math.Max(0, Math.Min(j.PlanLength, s + ds))));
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

        /// <summary>a pair of splayed legs off a cross plate, down into a heap of packed snow</summary>
        static void Legs(BuiltMesh m, JibShape j, Func<double, double, double, Float3> at, Func<double, Float3> fwd, double s,
            Float3 right)
        {
            double down = j.StandAt(s);
            if (down < Deep + 0.2) return; // the beam still lies in its ramp here
            m.Box(at(s, 0, -Deep - 0.006), right * (float)(2 * j.HalfTop + 0.05), new Float3(0, 0.012f, 0), fwd(s) * 0.16f, Yellow);
            m.Keep = m.Finest < 0.3;
            foreach (int side in new[] { -1, 1 })
            {
                double t = side * (j.HalfTop - 0.012), slope = Math.Min(0.7, LegSplay / (down - Deep));
                m.Beam(at(s, t, -Deep), at(s, t + side * slope * (down + Sink - Deep), -down - Sink), 0.06, 0.06, fwd(s), Yellow, 0.006);
            }
            m.Keep = false;
            Mound(m, j, at, s, 0.8, 0.72, Math.Min(0.2, 0.55 * (down - Deep)));
        }
    }
}
