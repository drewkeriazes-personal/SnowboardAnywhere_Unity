using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The gondola cabin: dark glass in a silver frame with a ski rack by the doors, after Gondola One's
    /// (docs/research/real-structures.md). The line's cabins and the rider's own are the same shell, which reads from inside
    /// too. Its window band is left open for <see cref="CabinGlass"/>, dark on the line and clear round the rider; the far
    /// versions have solid glass there and nothing inside.
    /// </summary>
    public static partial class LiftKit
    {
        /// <summary>
        /// the cabin's sizes (m, origin at the grip, the line along z): width, depth, a bench seat's depth out from its end
        /// wall, the window band's sill and head, and the middle of the rider's board in the rack outside the doors (+x)
        /// </summary>
        public static class Cabin
        {
            public const float W = (float)LiftRuntime.CABIN_W, D = (float)LiftRuntime.CABIN_D, BenchD = (float)LiftRuntime.CABIN_BENCH_D;
            public const float SillY = -2.485f, HeadY = -1.45f;
            public const float FloorY = (float)LiftRuntime.CABIN_FLOOR_Y, BenchH = (float)LiftRuntime.CABIN_BENCH_H;
            public const float RackX = W / 2 + 0.09f, RackY = -2.85f, RackZ = -0.5f;
        }

        static readonly Coat Silver = Coat.Of(Surface.Galvanized, "#b4b9bc", true), Trim = Coat.Of(Surface.Rubber, "#24272a", true),
            DarkGlass = Coat.Of(Surface.Glass, "#0e1317", true), Lining = Coat.Of(Surface.Enamel, "#b9bcbf", true),
            Floor = Coat.Of(Surface.Rubber, "#6d7276", true), Seat = Coat.Of(Surface.Rubber, "#3a4250", true);

        const float CabinBottom = Cabin.FloorY - 0.05f, SkirtTop = -3.5f;

        /// <summary>the body's half width and depth at height y: widest at the sill, in a little toward the floor</summary>
        static (float x, float z) Body(float y)
        {
            float k = y >= Cabin.SillY ? 0 : (Cabin.SillY - y) / (Cabin.SillY - CabinBottom);
            return (Cabin.W / 2 + 0.01f - 0.1f * k, Cabin.D / 2 + 0.01f - 0.06f * k);
        }

        public static BuiltMesh CabinShell(double finest = 0)
        {
            var m = new BuiltMesh(finest);
            const float w = Cabin.W, d = Cabin.D, sill = Cabin.SillY, head = Cabin.HeadY, roof = -1.2f;
            Grip(m);
            m.Keep = true;
            m.Tube(BuiltMesh.Bent(new[] { V(-0.05, -0.08, 0), V(-0.3, -0.1, 0), V(-0.3, -0.72, 0), V(0, -1.0, 0), V(0, roof, 0) }, 0.16),
                0.05, 10, Zinc);
            m.Box(V(0, (head + roof) / 2 - 0.03, 0), X * (w + 0.05f), Y * (roof - head - 0.06f), Z * (d + 0.05f), Silver, 0.07);
            var (bx, bz) = Body(CabinBottom);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                    m.Tube(BuiltMesh.Bent(new[] { V(sx * w / 2, head, sz * d / 2), V(sx * w / 2, sill, sz * d / 2), V(sx * bx,
                        CabinBottom, sz * bz) }, 0.3), 0.055, 8, Silver);
            m.Keep = false;
            // its crown, stepped in
            m.Box(V(0, roof - 0.05, 0), X * (w - 0.25f), Y * 0.12f, Z * (d - 0.25f), Silver, 0.06);
            m.Box(V(0, CabinBottom - 0.04, 0), X * (w * 0.6f), Y * 0.08f, Z * (d * 0.6f), Trim);
            Panels(m, sill, SkirtTop, DarkGlass);
            Panels(m, SkirtTop, CabinBottom, Silver);
            if (finest > 0) Panels(m, head, sill, DarkGlass);
            Frames(m);
            foreach (int s in new[] { -1, 1 }) Rack(m, bx, s * 0.62);
            m.Box(V(0, Cabin.FloorY - 0.025, 0), X * (2 * bx), Y * 0.05f, Z * (2 * bz), Floor);
            if (finest <= 0) Inside(m);
            return m;
        }

        /// <summary>the four walls from y0 down to y1, lined inside in the near version</summary>
        static void Panels(BuiltMesh m, float y0, float y1, Coat outer)
        {
            Walls(1, 0, outer);
            if (m.Finest <= 0) Walls(-1, 0.045f, Lining);

            void Walls(int face, float inset, Coat coat)
            {
                var (x0, z0) = Body(y0);
                var (x1, z1) = Body(y1);
                foreach (int s in new[] { -1, 1 })
                {
                    float a = s * (x1 - inset), b = s * (x0 - inset), c = s * (z1 - inset), e = s * (z0 - inset);
                    m.Quad(V(a, y1, -z1), V(a, y1, z1), V(b, y0, z0), V(b, y0, -z0), X * (s * face), Z, coat);
                    m.Quad(V(-x1, y1, c), V(x1, y1, c), V(x0, y0, e), V(-x0, y0, e), Z * (s * face), X, coat);
                }
            }
        }

        /// <summary>the window band's rails and mullions, the bumpers at the corners and the doors on the +x side</summary>
        static void Frames(BuiltMesh m)
        {
            const float w = Cabin.W, d = Cabin.D, sill = Cabin.SillY, head = Cabin.HeadY, middle = (sill + head) / 2, high = head - sill;
            foreach (float y in new[] { sill + 0.03f, head - 0.03f })
                foreach (int s in new[] { -1, 1 })
                {
                    m.Box(V(s * w / 2, y, 0), X * 0.07f, Y * 0.06f, Z * (d + 0.04f), Trim);
                    m.Box(V(0, y, s * d / 2), X * (w + 0.04f), Y * 0.06f, Z * 0.07f, Trim);
                }
            float skirtX = Body(SkirtTop).x;
            foreach (int s in new[] { -1, 1 })
            {
                foreach (int k in new[] { -1, 1 })
                {
                    m.Box(V(s * w / 2, middle, k * d / 6), X * 0.04f, Y * high, Z * 0.04f, Trim);
                    m.Box(V(k * w / 6, middle, s * d / 2), X * 0.04f, Y * high, Z * 0.04f, Trim);
                    m.Box(V(s * (w / 2 + 0.03), sill, k * (d / 2 + 0.03)), X * 0.1f, Y * 0.24f, Z * 0.1f, Trim, 0.03);
                }
                // a silver post each side of the doors, and a handle on each door
                m.Beam(V(w / 2 + 0.03, sill, s * d / 6), V(skirtX + 0.015, SkirtTop, s * d / 6), 0.05, 0.03, X, Silver);
                m.Box(V(w / 2 + 0.03, middle, s * d / 6), X * 0.03f, Y * high, Z * 0.05f, Silver);
                m.Box(V(w / 2 + 0.03, sill - 0.2, s * 0.12), X * 0.04f, Y * 0.2f, Z * 0.03f, Silver);
            }
            m.Beam(V(w / 2 + 0.012, sill, 0), V(skirtX + 0.006, SkirtTop, 0), 0.025, 0.012, X, Trim); // the seam where they meet
        }

        /// <summary>a bucket on the wall at `wall`, outside the doors, that skis and boards stand in</summary>
        static void Rack(BuiltMesh m, double wall, double z)
        {
            m.Box(V(wall + 0.15, -3.43, z), X * 0.22f, Y * 0.44f, Z * 0.6f, Silver, 0.02);
            m.Box(V(wall + 0.15, -3.208, z), X * 0.17f, Y * 0.012f, Z * 0.55f, Trim);
        }

        /// <summary>what shows from a seat: the ceiling, two benches facing each other across the line and a grab rail</summary>
        static void Inside(BuiltMesh m)
        {
            const float w = Cabin.W, d = Cabin.D, floor = Cabin.FloorY, benchH = Cabin.BenchH, head = Cabin.HeadY;
            const float inner = d / 2 - 0.04f - Cabin.BenchD;
            float back = Body(floor + benchH).z - 0.05f;
            m.Box(V(0, head - 0.03, 0), X * (w - 0.1f), Y * 0.03f, Z * (d - 0.1f), Lining);
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(V(0, floor + benchH - 0.035, s * (inner + back) / 2), X * (w - 0.24f), Y * 0.07f, Z * (back - inner), Seat, 0.02);
                m.Box(V(0, floor + (benchH - 0.07) / 2, s * (inner + 0.05)), X * (w - 0.24f), Y * (benchH - 0.07f), Z * 0.03f, Floor);
                m.Box(V(0, floor + benchH + 0.3, s * (d / 2 - 0.1)), X * (w - 0.24f), Y * 0.5f, Z * 0.06f, Seat, 0.02);
                m.Tube(new[] { V(0, head - 0.03, s * (d / 2 - 0.4)), V(0, head - 0.2, s * (d / 2 - 0.4)) }, 0.015, 6, Silver);
            }
            m.Tube(new[] { V(0, head - 0.2, 0.3 - d / 2), V(0, head - 0.2, d / 2 - 0.3) }, 0.02, 6, Silver);
        }

        /// <summary>the glass in the window band, a pane a wall, for a see-through material (LiftGlass.shader)</summary>
        public static BuiltMesh CabinGlass()
        {
            var m = new BuiltMesh();
            const float w = Cabin.W, d = Cabin.D, high = Cabin.HeadY - Cabin.SillY - 0.06f, y = (Cabin.SillY + Cabin.HeadY) / 2;
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(V(s * w / 2, y, 0), X * 0.01f, Y * high, Z * (d - 0.04f), DarkGlass);
                m.Box(V(0, y, s * d / 2), X * (w - 0.04f), Y * high, Z * 0.01f, DarkGlass);
            }
            return m;
        }

        /// <summary>the rod from the rider's own grip up to the rope in the loading dip: 1 m about its middle, scaled to the gap</summary>
        public static BuiltMesh Hanger()
        {
            var m = new BuiltMesh();
            m.Tube(new[] { V(0, -0.5, 0), V(0, 0.5, 0) }, 0.036, 10, Frame);
            return m;
        }
    }
}
