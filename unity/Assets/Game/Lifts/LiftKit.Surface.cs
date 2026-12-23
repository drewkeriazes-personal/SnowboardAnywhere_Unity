using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The lifts that stay on the snow: a platter's or T-bar's slim posts, station and hangers, and the magic carpet. The
    /// hanger's rod bends out round the wheels to the riders' right, as a chair's arm does.
    /// </summary>
    public static partial class LiftKit
    {
        /// <summary>half the gap between a surface lift's two ropes, and its rope's height at a station (m, LiftRuntime.Build)</summary>
        const double TowRope = 0.9, TowStationRope = 3.6;

        /// <summary>a surface lift's tower, `height` m from its ground (the origin) to the rope</summary>
        public static BuiltMesh SurfaceTower(double height, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            m.Box(V(0, 0, 0), X * 0.9f, Y * 0.5f, Z * 0.9f, Footing, 0.04);
            m.Keep = true;
            m.Turned(V(0, 0, 0), Y, new[] { (0.16, 0.0), (0.13, height - 0.3) }, 14, Zinc);
            // the arm ends short of the rope, so a rod passes outside it
            m.Box(V(0, height - 0.34, 0), X * 1.66f, Y * 0.16f, Z * 0.14f, Zinc, 0.01);
            m.Keep = false;
            Flange(m, 0.32, 0.17, 8);
            if (m.Shows(0.05)) m.Turned(V(0, 0.42, 0), Y, new[] { (0.2, 0.0), (0.22, 0.05), (0.22, 1.35), (0.16, 1.4) }, 14, Pad);
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(V(s * 0.82, height - 0.24, 0), X * 0.05f, Y * 0.12f, Z * 0.62f, Casting);
                foreach (double z in new[] { -0.22, 0.22 })
                    m.Turned(V(s * TowRope - 0.045, height - 0.15, z), X, new[] { (0.0, 0.0), (0.15, 0.0), (0.13, 0.045), (0.15, 0.09), (0.0,
                        0.09) }, 12, Tyre);
            }
            return m;
        }

        static void SurfaceStation(BuiltMesh m)
        {
            m.Keep = true;
            m.Turned(V(0, -1, 1.3), Y, new[] { (0.24, 0.0), (0.24, 5.2), (0.0, 5.2) }, 16, Zinc);
            m.Keep = false;
            m.Box(V(0, TowStationRope + 0.36, 0.55), X * 0.26f, Y * 0.26f, Z * 1.5f, Zinc, 0.02);
            BullWheel(m, TowStationRope, TowRope - RimIn);
            m.Box(V(0, 0.45, -1.2), X * 1.4f, Y * 0.9f, Z * 1.2f, BlueRib);
            m.Box(V(0, 0.94, -1.2), X * 1.5f, Y * 0.08f, Z * 1.3f, Blue);
        }

        /// <summary>a platter or T-bar on its rod, its origin at the rope</summary>
        public static BuiltMesh Tow(bool tbar, double finest = 0)
        {
            var m = new BuiltMesh(finest) { Keep = true };
            m.Box(V(0, -0.05, 0), X * 0.12f, Y * 0.16f, Z * 0.3f, Casting, 0.02);
            m.Tube(BuiltMesh.Bent(new[] { V(-0.04, -0.06, 0), V(-0.16, -0.1, 0), V(-0.16, -0.75, 0), V(0, -1.05, 0), V(0, -2.5, 0) }, 0.08,
                3), 0.02, 8, Frame);
            if (tbar) m.Box(V(0, -2.5, 0), X * 1.2f, Y * 0.07f, Z * 0.09f, Brown, 0.02);
            else m.Turned(V(0, -2.53, 0), Y, new[] { (0.0, 0.0), (0.16, 0.0), (0.2, 0.025), (0.16, 0.05), (0.0, 0.06) }, 14, Tyre);
            return m;
        }

        /// <summary>a magic carpet along `path` (the snow under its middle): a rubber belt between two low steel rails</summary>
        public static BuiltMesh Carpet(IReadOnlyList<Float3> path)
        {
            var m = new BuiltMesh();
            for (int i = 0; i + 1 < path.Count; i++)
            {
                var along = (path[i + 1] - path[i]).Normalized;
                var side = BuiltMesh.Cross(Y, along).Normalized;
                // each length runs a little into the next, so a bend shows no gap
                Float3 a = path[i], b = path[i + 1] + along * 0.05f;
                m.Beam(a + Y * 0.06f, b + Y * 0.06f, 1.6, 0.12, Y, Tyre);
                foreach (int s in new[] { -1, 1 })
                    m.Beam(a + side * (s * 0.84f) + Y * 0.25f, b + side * (s * 0.84f) + Y * 0.25f, 0.08, 0.5, Y, Zinc);
            }
            return m;
        }
    }
}
