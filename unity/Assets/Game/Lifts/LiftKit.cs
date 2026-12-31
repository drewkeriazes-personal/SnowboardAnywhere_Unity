using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// An express chairlift's towers and chairs as the real ones are built, in Unity space with the rope along z. Read off a
    /// photo of Vail's Wildwood Express and Gondola One (docs/research/real-structures.md), so every size here is estimated:
    /// a galvanized tube in flanged sections, each lower one wider, with a red pad round its foot; a crossarm with a lifting
    /// frame over it; grated catwalks; and a row of rubber-lined wheels the rope runs on. A chair is one bent silver tube
    /// round padded seats. The rope, the seat and the chair's width stay where <see cref="LiftRuntime"/> has them.
    /// </summary>
    public static partial class LiftKit
    {
        static readonly Coat Zinc = Coat.Of(Surface.Galvanized, "#a9afb3"), ZincDark = Coat.Of(Surface.Galvanized, "#7f868b"),
            Casting = Coat.Of(Surface.Enamel, "#4a4f55"), Tyre = Coat.Of(Surface.Rubber, "#26282a", true),
            Hub = Coat.Of(Surface.Enamel, "#8f969b"), Pad = Coat.Of(Surface.Rubber, "#93332d"), Strap = Coat.Of(Surface.Rubber,
                "#3a1514"),
            Footing = Coat.Of(Surface.Concrete, "#a7a49c"), Cushion = Coat.Of(Surface.Rubber, "#2b2e33", true),
            Frame = Coat.Of(Surface.Galvanized, "#b9bec1", true), Grate = ZincDark.Times(0.6);

        /// <summary>
        /// how far each side of a chairlift's tower the rope runs (m), as <see cref="LiftRuntime.lateralOff"/>; for six seats it
        /// is half of <see cref="LiftRuntime.SIX_GAUGE"/>
        /// </summary>
        const float Rope = 1.6f;
        const float WheelR = 0.2f, WheelEvery = 0.43f;
        const int Wheels = 8;
        /// <summary>the crossarm's middle under the rope, and the tube's top under it (m)</summary>
        const float ArmY = -0.5f, TubeTop = -0.7f;
        const float SectionLong = 4.4f, TopR = 0.3f, StepR = 0.065f;

        static Float3 V(double x, double y, double z) => new Float3((float)x, (float)y, (float)z);
        static readonly Float3 X = new Float3(1, 0, 0), Y = new Float3(0, 1, 0), Z = new Float3(0, 0, 1);

        /// <summary>a tower `height` m from its ground (the origin) to its ropes, `rope` m each side of it</summary>
        public static BuiltMesh Tower(double height, double finest = 0, double rope = Rope)
        {
            var m = new BuiltMesh(finest);
            double top = height + TubeTop, foot = 0.3;
            m.Box(V(0, 0, 0), X * 1.6f, Y * 0.6f, Z * 1.6f, Footing, 0.05);
            m.Keep = true; // the tube itself
            int n = Math.Max(1, Math.Min(4, (int)Math.Round((top - foot) / SectionLong)));
            double each = (top - foot) / n;
            double Radius(int section) => TopR + StepR * (n - 1 - section);
            for (int i = 0; i < n; i++)
            {
                double y0 = foot + i * each, y1 = y0 + each, r = Radius(i);
                // each section flares out at its foot to meet the wider one below at a bolted flange
                double below = i == 0 ? r + 0.06 : Radius(i - 1);
                m.Turned(V(0, y0, 0), Y, new[] { (below, 0.0), (below, 0.06), (r, 0.42), (r, each) }, 20, Zinc);
                m.Keep = false;
                Flange(m, y0, below, 20);
                m.Box(V(0, y0 + 0.62 * each, -r - 0.012), X * 0.2f, Y * 0.09f, Z * 0.03f, ZincDark);
                m.Keep = true;
            }
            m.Keep = false;
            Flange(m, top, TopR, 16);
            double padR = Radius(0) + 0.085;
            // coarse, its rounded rims would thin away to a cone that sinks into the tube
            if (!m.Shows(0.05)) m.Turned(V(0, 0.42, 0), Y, new[] { (padR + 0.03, 0.0), (padR + 0.03, 1.55), (0, 1.55) }, 20, Pad);
            else m.Turned(V(0, 0.42, 0), Y, new[] { (padR - 0.05, 0.0), (padR, 0.05), (padR + 0.012, 0.75), (padR, 1.5), (padR - 0.05,
                1.55),
                (Radius(0), 1.55) }, 20, Pad);
            if (m.Shows(0.05)) foreach (double y in new[] { 0.7, 1.2, 1.7 })
                m.Turned(V(0, y, 0), Y, new[] { (padR, 0.0), (padR + 0.02, 0.0), (padR + 0.02, 0.05), (padR, 0.05) }, 20, Strap);
            Ladder(m, 2.2, top - 0.2, Radius(0) + 0.2);
            Head(m, height, rope - Rope);
            return m;
        }

        /// <summary>two plates bolted face to face round the tube at height y</summary>
        static void Flange(BuiltMesh m, double y, double r, int bolts)
        {
            if (!m.Shows(0.09)) return;
            double wide = r + 0.075;
            m.Turned(V(0, y - 0.045, 0), Y, new[] { (r, 0.0), (wide, 0.0), (wide, 0.04), (wide - 0.012, 0.045), (wide, 0.05), (wide,
                0.09), (r, 0.09) }, 20, ZincDark);
            for (int i = 0; i < bolts; i++)
            {
                double a = 2 * Math.PI * i / bolts;
                m.Box(V((r + 0.045) * Math.Cos(a), y, (r + 0.045) * Math.Sin(a)), X * 0.03f, Y * 0.15f, Z * 0.03f, Zinc);
            }
        }

        static void Ladder(BuiltMesh m, double y0, double y1, double z)
        {
            foreach (int s in new[] { -1, 1 }) m.Box(V(s * 0.21, (y0 + y1) / 2, z), X * 0.03f, Y * (float)(y1 - y0), Z * 0.06f, Zinc);
            for (double y = y0 + 0.15; y < y1; y += 0.3) m.Box(V(0, y, z), X * 0.42f, Y * 0.026f, Z * 0.026f, Zinc);
            for (double y = y0 + 0.4; y < y1; y += 2.2)
                foreach (int s in new[] { -1, 1 }) m.Box(V(s * 0.21, y, z / 2 + 0.1), X * 0.03f, Y * 0.05f, Z * (float)(z - 0.2),
                    ZincDark);
        }

        /// <param name="wider">how much further out each rope runs than a chairlift's (m)</param>
        static void Head(BuiltMesh m, double height, double wider)
        {
            Float3 At(double x, double y, double z) => V(x, height + y, z);
            // the arm and its frame stand against the sky, so they stay however far off
            m.Keep = true;
            // the crossarm, a welded box with a collar where it sits on the tube
            m.Box(At(0, ArmY, 0), X * (float)(2.7 + 2 * wider), Y * 0.32f, Z * 0.3f, Zinc, 0.015);
            m.Box(At(0, ArmY, 0), X * 0.62f, Y * 0.4f, Z * 0.44f, Zinc, 0.02);
            // the lifting frame over it, where a crew hangs a hoist to lift the rope off
            const double Over = 0.95;
            m.Box(At(0, Over + 0.06, 0), X * (float)(3.9 + 2 * wider), Y * 0.12f, Z * 0.1f, Zinc, 0.01);
            m.Box(At(0, (Over + ArmY) / 2 + 0.08, 0), X * 0.14f, Y * (float)(Over - ArmY - 0.16), Z * 0.14f, Zinc, 0.01);
            foreach (int s in new[] { -1, 1 })
            {
                Float3 Out(double x, double y, double z) => At(x + s * wider, y, z);
                m.Beam(Out(s * 1.0, ArmY + 0.14, 0), Out(s * 1.42, Over, 0), 0.12, 0.14, Z, Zinc, 0.01);
                m.Beam(At(s * 0.08, ArmY + 0.2, 0), Out(s * 1.22, Over - 0.04, 0), 0.07, 0.08, Z, Zinc);
                m.Keep = false;
                m.Box(Out(s * 1.93, Over - 0.06, 0), X * 0.05f, Y * 0.2f, Z * 0.06f, ZincDark);
                m.Beam(At(s * 0.06, 0.42, 0), Out(s * 1.2, 0.42, 0), 0.04, 0.04, Y, ZincDark);
                Sheaves(m, s, Out);
                Catwalk(m, s, Out);
                m.Keep = true;
            }
        }

        /// <summary>the wheels under one rope: pairs on rockers, hung from a beam at the arm's end</summary>
        static void Sheaves(BuiltMesh m, int s, Func<double, double, double, Float3> at)
        {
            const double Row = (Wheels - 1) * WheelEvery;
            double inside = s * (Rope - 0.14);
            if (!m.Shows(WheelR / 2))
            {
                // far off the wheels run together into one dark bar
                m.Keep = true;
                m.Box(at(s * Rope, -WheelR, 0), X * 0.11f, Y * (float)(1.55 * WheelR), Z * (float)(Row + 2 * WheelR), Tyre.Mixed(Zinc,
                    0.12));
                m.Keep = false;
                return;
            }
            m.Box(at(s * (Rope - 0.2), ArmY + 0.05, 0), X * 0.1f, Y * 0.3f, Z * 0.5f, ZincDark, 0.01);
            m.Box(at(inside, -0.4, 0), X * 0.08f, Y * 0.14f, Z * (float)(Row * 0.62), Casting, 0.012);
            for (int i = 0; i < Wheels; i++)
            {
                double z = -Row / 2 + i * WheelEvery;
                Wheel(m, at(s * Rope, -WheelR, z), X * s);
                if (i % 2 != 0) continue;
                double mid = z + WheelEvery / 2;
                m.Beam(at(inside, -WheelR - 0.02, z - 0.05), at(inside, -WheelR - 0.02, z + WheelEvery + 0.05), 0.05, 0.11, Y, Casting,
                    0.01);
                m.Box(at(inside, -0.3, mid), X * 0.06f, Y * 0.2f, Z * 0.1f, Casting);
            }
            // the catcher that holds the rope if it jumps
            foreach (double z in new[] { -Row / 2 - 0.27, Row / 2 + 0.27 })
                m.Box(at(s * (Rope - 0.04), -0.12, z), X * 0.26f, Y * 0.16f, Z * 0.04f, ZincDark);
        }

        /// <summary>one wheel, its axle along `axis`: a rubber tyre with a groove between two steel cheeks</summary>
        static void Wheel(BuiltMesh m, Float3 centre, Float3 axis)
        {
            const double W = 0.055, Groove = 0.018;
            var foot = centre - axis * (float)W;
            m.Turned(foot, axis, new[] { (WheelR - 0.035, 0.0), ((double)WheelR, 0.012), (WheelR - Groove, W), ((double)WheelR,
                2 * W - 0.012), (WheelR - 0.035, 2 * W) }, 14, Tyre);
            foreach (int side in new[] { -1, 1 })
                m.Turned(centre, axis * side, new[] { (WheelR - 0.03, W), (0.075, W - 0.014), (0.06, W + 0.02), (0.0, W + 0.026) }, 12,
                    Hub);
        }

        /// <summary>the grated walkway a crew stands on to work on the wheels, with a rail on its tower side</summary>
        static void Catwalk(BuiltMesh m, int s, Func<double, double, double, Float3> at)
        {
            const double Long = 3.6, Deck = -0.86, In = 0.72, Out = 1.24, Rail = 1.0;
            foreach (double x in new[] { In, Out }) m.Box(at(s * x, Deck, 0), X * 0.04f, Y * 0.1f, Z * (float)Long, Zinc);
            // seen from far off, the slats and their gaps are one thinner grey
            if (!m.Shows(0.055)) m.Box(at(s * (In + Out) / 2, Deck + 0.03, 0), X * (float)(Out - In), Y * 0.035f, Z * (float)Long, Grate);
            else for (int i = 0; i <= 22; i++)
                m.Box(at(s * (In + Out) / 2, Deck + 0.03, -Long / 2 + 0.03 + i * (Long - 0.06) / 22), X * (float)(Out - In), Y * 0.035f,
                    Z * 0.055f, ZincDark);
            foreach (double z in new[] { -0.12, 0.12 })
                m.Box(at(s * (In + Out) / 2, (Deck + ArmY) / 2, z), X * 0.06f, Y * (float)(ArmY - Deck), Z * 0.04f, Zinc);
            var tube = new List<Float3> { at(s * In, Deck, -Long / 2 + 0.04), at(s * In, Deck + Rail, -Long / 2 + 0.04), at(s * In, Deck
                + Rail, Long / 2 - 0.04), at(s * In, Deck, Long / 2 - 0.04) };
            m.Tube(BuiltMesh.Bent(tube, 0.14, 3), 0.02, 6, Zinc);
            m.Tube(new[] { at(s * In, Deck + Rail / 2, -Long / 2 + 0.04), at(s * In, Deck + Rail / 2, Long / 2 - 0.04) }, 0.016, 5, Zinc);
            foreach (double z in new[] { -0.6, 0.6 }) m.Tube(new[] { at(s * In, Deck, z), at(s * In, Deck + Rail, z) }, 0.018, 5, Zinc);
        }

        /// <summary>
        /// A chair for `seats`, its origin at the rope and its riders facing -z. The arm bends out to the riders' right (-x),
        /// clear of the wheels: a North American lift runs up on the right, so that side is always away from the tower.
        /// </summary>
        public static BuiltMesh Chair(int seats, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            double w = LiftRuntime.ChairWidth(seats), seatTop = LiftRuntime.CHAIR_SEAT_TOP, half = w / 2 - 0.04;
            Grip(m);
            m.Keep = true; // the arm and the frame are what makes it a chair
            const double Yoke = -1.22, Back = 0.24;
            m.Tube(BuiltMesh.Bent(new[] { V(-0.05, -0.08, 0), V(-0.3, -0.1, 0), V(-0.3, -0.8, 0.03), V(-0.02, Yoke + 0.1, Back), V(0,
                Yoke, Back) }, 0.18), 0.036, 10, Frame);
            m.Box(V(0, Yoke + 0.02, Back), X * 0.34f, Y * 0.12f, Z * 0.1f, Casting, 0.02);
            // one bent tube makes both sides and the top: under the seat, up behind it, across
            var side = new List<Float3>();
            foreach (int s in new[] { -1, 1 })
            {
                var run = new List<Float3>
                {
                    V(s * half, seatTop - 0.13, -0.32), V(s * half, seatTop - 0.13, Back - 0.02), V(s * half, seatTop + 0.45, Back
                        + 0.05),
                    V(s * (half - 0.12), Yoke, Back), V(0, Yoke, Back),
                };
                if (s < 0) side.AddRange(run); else { run.RemoveAt(run.Count - 1); run.Reverse(); side.AddRange(run); }
            }
            m.Tube(BuiltMesh.Bent(side, 0.2, 5), 0.027, 10, Frame);
            m.Keep = false;
            foreach (double z in new[] { -0.26, 0.14 })
                m.Tube(new[] { V(-half, seatTop - 0.13, z), V(half, seatTop - 0.13, z) }, 0.022, 8, Frame);
            foreach (double y in new[] { 0.16, 0.52 })
                m.Tube(new[] { V(-half + 0.01, seatTop + y, Back + 0.035), V(half - 0.01, seatTop + y, Back + 0.035) }, 0.018, 8, Frame);
            Seats(m, seats, w - 0.16, seatTop, Back);
            Bar(m, half, seatTop, Back);
            return m;
        }

        /// <summary>the detachable grip: a cast body clamped on the rope, its lever wheel and its two running wheels</summary>
        static void Grip(BuiltMesh m)
        {
            m.Box(V(-0.03, -0.09, 0), X * 0.13f, Y * 0.17f, Z * 0.42f, Casting, 0.03);
            m.Box(V(0.02, 0.02, 0), X * 0.09f, Y * 0.08f, Z * 0.26f, Zinc, 0.02);
            m.Turned(V(-0.144, -0.05, 0), X, new[] { (0.0, 0.0), (0.07, 0.0), (0.075, 0.02), (0.07, 0.05), (0.0, 0.05) }, 12, Tyre);
            foreach (double z in new[] { -0.19, 0.19 })
                m.Turned(V(-0.134, -0.02, z), X, new[] { (0.0, 0.0), (0.055, 0.0), (0.055, 0.04), (0.0, 0.04) }, 10, Hub);
        }

        static void Seats(BuiltMesh m, int seats, double wide, double top, double back)
        {
            if (!m.Shows(0.1)) seats = 1; // far off, one long pad
            double each = wide / seats;
            for (int i = 0; i < seats; i++)
            {
                double x = -wide / 2 + i * each + 0.012;
                var length = X * (float)(each - 0.024);
                // the pad: low at the back, its front edge rolled down behind the knees
                m.Extrude(V(x, top - 0.045, -0.06), length, Z, Y, BuiltMesh.Rounded(0, 0, 0.5, 0.09, 0.045), Cushion);
                var lean = (Y + Z * 0.13f).Normalized;
                m.Extrude(V(x, top + 0.33, back - 0.03), length, BuiltMesh.Cross(X, lean), lean, BuiltMesh.Rounded(0, 0, 0.07, 0.44,
                    0.035), Cushion);
            }
        }

        /// <summary>the safety bar, swung up as a lift line carries it empty</summary>
        static void Bar(BuiltMesh m, double half, double seatTop, double back)
        {
            double w = half - 0.1, y = seatTop + 0.92;
            m.Keep = m.Finest < 0.1;
            m.Tube(BuiltMesh.Bent(new[] { V(-w, seatTop + 0.62, back + 0.02), V(-w, y, -0.3), V(w, y, -0.3), V(w, seatTop + 0.62, back
                + 0.02) }, 0.14), 0.02, 8, Frame);
            m.Tube(new[] { V(-w + 0.25, y, -0.3), V(w - 0.25, y, -0.3) }, 0.034, 8, Cushion);
            m.Keep = false;
        }
    }
}
