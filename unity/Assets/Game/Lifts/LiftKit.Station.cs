using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>a plain flat panel on a station's outside with room for the lift's name (m, in the station's own space)</summary>
    public readonly struct NameBand
    {
        public readonly Float3 Middle, Outward;
        public readonly float Wide, High;

        public NameBand(Float3 middle, Float3 outward, double wide, double high)
        {
            Middle = middle; Outward = outward; Wide = (float)wide; High = (float)high;
        }
    }

    /// <summary>
    /// The stations, their origin on the snow under the rope's end, the line leaving along -z: a gondola's curved pod, an
    /// express chair's ribbed metal house, a fixed chair's open steel with a small cab, after the ones at Vail
    /// (docs/research/real-structures.md). They fill the boxes the plain ones had, with the same height clear under them, and
    /// leave a slot along each rope that the carriers' arms run through.
    /// </summary>
    public static partial class LiftKit
    {
        static readonly Coat Blue = Coat.Of(Surface.Enamel, "#4c6379", true), BlueRib = Coat.Of(Surface.Ribbed, "#7d8a94", true),
            RoofRib = Coat.Of(Surface.Ribbed, "#a3abb0", true), Shell = Coat.Of(Surface.Enamel, "#a8aeae", true),
            Dim = Coat.Of(Surface.Enamel, "#4b5055", true), Soffit = Coat.Of(Surface.Timber, "#8d7a62", true),
            Column = Coat.Of(Surface.Enamel, "#8b8f8f"), Boards = Coat.Of(Surface.Siding, "#6d5a4b", true),
            Brown = Coat.Of(Surface.Timber, "#4e3727"), Shakes = Coat.Of(Surface.Shingle, "#6b5a4a"),
            Deck = Coat.Of(Surface.Timber, "#7a6a58");

        /// <summary>the rope's height at a station (m, LiftRuntime.Build), and the height kept clear under one</summary>
        public const double StationRope = 7.5, StationClear = 6.4;
        /// <summary>the slot the arms run in, inside and outside of the rope, and how far past the rope's end it goes (m)</summary>
        const double SlotIn = 0.48, SlotOut = 0.52, SlotEnd = 1.3;
        /// <summary>how far each side of a station the rope runs (m), as <see cref="LiftRuntime.gauge"/></summary>
        static double RopeOf(StationKind k) => k == StationKind.Gondola ? LiftRuntime.GONDOLA_GAUGE / 2
            : k == StationKind.SixSeat ? LiftRuntime.SIX_GAUGE / 2 : Rope;

        /// <summary>
        /// a station's length along the line and width across it (m). Six-seat chairs pass 0.27 m inside the posts at their
        /// station's edges
        /// </summary>
        public static (double length, double width) StationSize(StationKind k) => k == StationKind.Gondola ? (20, 9)
            : k == StationKind.SixSeat ? (14, 10.4) : (14, 7);

        /// <summary>where a lift's name goes: both long sides, the outer end, then the end the line leaves by</summary>
        public static NameBand[] Bands(StationKind k)
        {
            if (k == StationKind.Fixed) return Round(1.45, 8.35, 1.75, 5.25, 0.6, 2.6);
            // the end the line leaves by is open, so its band is a panel between the two ropes
            return k == StationKind.Gondola ? Round(4.5, 7.45, -9.8, 10, 1.15, 4.2)
                : Round(StationSize(k).width / 2 + 0.04, 7.4, -6.8, 7.04, 0.8, 2 * RopeOf(k) - 1.1);

            static NameBand[] Round(double x, double y, double z0, double z1, double high, double lineWide)
            {
                var middle = (z0 + z1) / 2;
                return new[]
                {
                    new NameBand(V(x, y, middle), X, z1 - z0 - 0.3, high), new NameBand(V(-x, y, middle), -X, z1 - z0 - 0.3, high),
                    new NameBand(V(0, y, z1), Z, 2 * x - 0.3, high), new NameBand(V(0, y, z0), -Z, lineWide, Math.Min(high, 0.8)),
                };
            }
        }

        public static BuiltMesh Station(StationKind k, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            if (k == StationKind.Surface) { SurfaceStation(m); return m; }
            var (l, w) = StationSize(k);
            if (k == StationKind.Gondola) Pod(m, l, w); else if (k == StationKind.Fixed) OpenSteel(m); else House(m, l, w, RopeOf(k));
            foreach (var b in Bands(k))
                m.Box(b.Middle - b.Outward * 0.02f, BuiltMesh.Cross(Y, b.Outward) * b.Wide, Y * b.High, b.Outward * 0.04f, Blue);
            m.Box(V(0, 0.06, 3 - l / 2), X * (float)(w - 1.5), Y * 0.12f, Z * 6, Deck);
            Hut(m, 1.6 - w / 2, 1.5 - l / 2);
            return m;
        }

        /// <summary>a flat piece of the shell, seen from outside and from under</summary>
        static void Sheet(BuiltMesh m, Float3 a, Float3 b, Float3 c, Float3 d, Float3 front, Float3 along, Coat coat)
        {
            m.Quad(a, b, c, d, front, along, coat);
            m.Quad(a, b, c, d, -front, along, Dim);
        }

        /// <summary>the gondola's pod: a chin and a blue band under a ribbed arch, a glazed end, a timber soffit, on columns</summary>
        static void Pod(BuiltMesh m, double l, double w)
        {
            const double Wall = 8.05, Rise = 1.6, Chin = 6.85, Foot = 3.95, Sill = 8.2;
            const int Steps = 16;
            double half = w / 2 - 0.04, z0 = 0.2 - l / 2, z1 = l / 2 - 0.05;
            (double x, double y) Arch(double turn, double inset) =>
                ((half - inset) * Math.Cos(turn), Wall + (Rise - inset) * Math.Sin(turn));
            var arch = Enumerable.Range(0, Steps + 1).Select(i => Arch(Math.PI * i / Steps, 0)).ToList();
            Vault(m, m.Thinned(arch, p => V(p.x, p.y, 0)), p => V(p.x / (half * half), (p.y - Wall) / (Rise * Rise), 0).Normalized, z0,
                z1);
            foreach (int s in new[] { -1, 1 })
            {
                Sheet(m, V(s * half, Chin, z0), V(s * half, Chin, z1), V(s * half, Wall, z1), V(s * half, Wall, z0), X * s, Z, Shell);
                Sheet(m, V(s * Foot, StationClear + 0.05, z0), V(s * Foot, StationClear + 0.05, z1), V(s * half, Chin, z1), V(s * half,
                    Chin, z0), X * s - Y, Z, Shell);
            }
            foreach (double z in new[] { z0, z1 }) m.Tube(arch.Select(p => V(p.x, p.y, z)).ToList(), 0.07, 6, Shell);
            // the outer end is closed, and glazed over its band
            var face = new List<(double x, double y)>(arch) { (-half, Chin), (-Foot, StationClear + 0.05), (Foot, StationClear + 0.05),
                (half, Chin) };
            m.Extrude(V(0, 0, z1 - 0.08), Z * 0.08f, X, Y, face, Shell);
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(V(s * 1.0, (Sill + 9.32) / 2, z1), X * 1.8f, Y * (float)(9.32 - Sill), Z * 0.05f, DarkGlass);
                const double Pane = 2.1, Inset = 0.22;
                var pane = new List<(double x, double y)> { (s * Pane, Sill), (s * (half - 0.35), Sill) };
                double to = Math.Acos(Pane / (half - Inset));
                for (int i = 1; i <= 8; i++) if (Arch(to * i / 8, Inset) is var p && p.y > Sill + 0.03) pane.Add((s * p.x, p.y));
                m.Extrude(V(0, 0, z1), Z * 0.025f, X, Y, pane, DarkGlass);
            }
            Under(m, z0, z1, Foot, Soffit, RopeOf(StationKind.Gondola));
            // a row of columns down the middle, between the up line and the down line
            foreach (double z in new[] { -0.33 * l, 0.06 * l, 0.36 * l })
            {
                m.Box(V(0, 2.75, z), X * 0.6f, Y * 7.5f, Z * 0.95f, Column, 0.06);
                m.Box(V(0, 6.25, z), X * 0.8f, Y * 0.35f, Z * 1.5f, Column, 0.04);
            }
        }

        /// <summary>a ribbed roof along z over the line `arch`, smooth across it, its ribs up and over</summary>
        static void Vault(BuiltMesh m, IReadOnlyList<(double x, double y)> arch, Func<(double x, double y), Float3> outward, double z0,
            double z1)
        {
            double run = 0;
            for (int i = 0; i + 1 < arch.Count; i++)
            {
                var (p, q) = (arch[i], arch[i + 1]);
                double next = run + (V(q.x, q.y, 0) - V(p.x, p.y, 0)).Magnitude;
                foreach (int side in new[] { 1, -1 })
                {
                    int At((double x, double y) o, double z, double up) => m.Vert(V(o.x, o.y, z), outward(o) * side, z, up, side > 0
                        ? RoofRib : Dim);
                    int a = At(p, z0, run), b = At(p, z1, run), c = At(q, z1, next), d = At(q, z0, next);
                    m.Face(a, b, c);
                    m.Face(a, c, d);
                }
                run = next;
            }
        }

        /// <summary>the express chair's house: ribbed blue-gray walls under a roof hipped at its outer end</summary>
        static void House(BuiltMesh m, double l, double w, double rope)
        {
            const double Eave = 8.05, Ridge = 9.55, Chin = 6.75, Low = StationClear + 0.05;
            double half = w / 2, foot = half - 0.45, z0 = 0.2 - l / 2, z1 = l / 2, over = half + 0.12;
            Float3 top0 = V(0, Ridge, z0 - 0.5), top1 = V(0, Ridge, z1 - 2.6);
            foreach (int s in new[] { -1, 1 })
            {
                Float3 eave0 = V(s * over, Eave - 0.05, z0 - 0.5), eave1 = V(s * over, Eave - 0.05, z1 + 0.12);
                Sheet(m, V(s * half, Chin, z0), V(s * half, Chin, z1), V(s * half, Eave, z1), V(s * half, Eave, z0), X * s, Z, BlueRib);
                Sheet(m, V(s * foot, Low, z0), V(s * foot, Low, z1 - 0.45), V(s * half, Chin, z1), V(s * half, Chin, z0), X * s - Y, Z,
                    BlueRib);
                Sheet(m, eave0, eave1, top1, top0, X * s + Y * 2, Z, BlueRib);
                // the trim down the hips and round the open end
                m.Beam(eave1, top1, 0.14, 0.05, Y, Blue);
                m.Beam(eave0 - Y * 0.07f, top0 - Y * 0.07f, 0.06, 0.2, Y, Blue);
                m.Box(V(s * (half - 0.04), (Chin + Eave) / 2, z0), X * 0.14f, Y * (float)(Eave - Chin), Z * 0.14f, Blue);
            }
            m.Beam(top0, top1, 0.2, 0.05, Y, Blue);
            Sheet(m, V(-half, Chin, z1), V(half, Chin, z1), V(half, Eave, z1), V(-half, Eave, z1), Z, X, BlueRib);
            Sheet(m, V(-foot, Low, z1 - 0.45), V(foot, Low, z1 - 0.45), V(half, Chin, z1), V(-half, Chin, z1), Z - Y, X, BlueRib);
            Sheet(m, V(-over, Eave - 0.05, z1 + 0.12), V(over, Eave - 0.05, z1 + 0.12), top1, top1, Z + Y * 2, X, BlueRib);
            Under(m, z0, z1 - 0.5, foot, Dim, rope);
            // one stout column past the turn, and a slim pair at the edges, outside the widest chair
            m.Box(V(0, 2.75, 2.6), X * 0.75f, Y * 7.5f, Z * 1.1f, Column, 0.06);
            foreach (int s in new[] { -1, 1 })
                m.Tube(new[] { V(s * half, -1, -0.38 * l), V(s * half, Chin, -0.34 * l) }, 0.09, 10, Zinc);
        }

        /// <summary>the underside with its two slots, closed past the turn, and the machinery between the ropes</summary>
        static void Under(BuiltMesh m, double z0, double z1, double edge, Coat middle, double rope)
        {
            const double At = StationClear + 0.06;
            double slotIn = rope - SlotIn, slotOut = rope + SlotOut;
            double mid = (z0 + z1) / 2;
            float whole = (float)(z1 - z0);
            m.Box(V(0, At, mid), X * (float)(2 * slotIn), Y * 0.1f, Z * whole, middle);
            foreach (int s in new[] { -1, 1 })
            {
                m.Box(V(s * (slotOut + edge) / 2, At, mid), X * (float)(edge - slotOut), Y * 0.1f, Z * whole, Shell);
                m.Box(V(s * rope, At, (SlotEnd + z1) / 2), X * (float)(slotOut - slotIn), Y * 0.1f, Z * (float)(z1
                    - SlotEnd), middle);
                // the rails a carrier's grip runs on, seen in the open end
                m.Box(V(s * (slotIn - 0.06), 7.2, mid), X * 0.08f, Y * 0.18f, Z * whole, ZincDark);
            }
            m.Box(V(0, 7.25, mid + 0.1), X * (float)(2 * rope - 1.3), Y * 1.3f, Z * (whole - 0.3f), Dim);
        }

        /// <summary>a fixed chair's station: a bull wheel on a steel beam, a post at the turn, a frame over the line and a cab</summary>
        static void OpenSteel(BuiltMesh m)
        {
            m.Keep = true;
            m.Turned(V(0, -1, 3.5), Y, new[] { (0.5, 0.0), (0.5, 8.7) }, 20, Zinc);
            m.Keep = false;
            m.Box(V(0, 6.85, 0.6), X * 0.5f, Y * 0.4f, Z * 9, Zinc, 0.02);
            BullWheel(m, StationRope, Rope - RimIn);
            foreach (int s in new[] { -1, 1 })
            {
                m.Tube(new[] { V(s * 3.2, -1, -3.7), V(s * 3.05, 8.75, -3.3) }, 0.16, 12, Zinc);
                m.Tube(new[] { V(s * 0.24, 6.9, -3.3), V(s * 0.24, 8.7, -3.3) }, 0.06, 8, Zinc);
            }
            m.Tube(new[] { V(-3.2, 8.75, -3.3), V(3.2, 8.75, -3.3) }, 0.16, 12, Zinc);
            // the cab over the post, on a railed deck
            m.Box(V(0, 7.72, 3.5), X * 3.6f, Y * 0.1f, Z * 4.4f, Grate);
            m.Box(V(0, 8.45, 3.5), X * 2.82f, Y * 1.36f, Z * 3.42f, BlueRib);
            foreach (int s in new[] { -1, 1 })
            {
                m.Beam(V(s * 1.6, 9.12, 3.5), V(0, 9.5, 3.5), 3.9, 0.07, Y, BlueRib);
                m.Box(V(s * 0.7, 8.86, 5.21), X * 0.9f, Y * 0.34f, Z * 0.03f, DarkGlass);
                m.Box(V(s * 1.42, 8.86, 3.5), X * 0.03f, Y * 0.34f, Z * 1.6f, DarkGlass);
                m.Tube(BuiltMesh.Bent(new[] { V(s * 1.75, 7.72, 1.35), V(s * 1.75, 8.72, 1.35), V(s * 1.75, 8.72, 5.65), V(s * 1.75, 7.72,
                    5.65) }, 0.14, 3), 0.022, 6, Zinc);
            }
        }

        /// <summary>how far inside the rope a bull wheel's rim is, so a grip on the rope clears it (m)</summary>
        const double RimIn = 0.09;

        static void BullWheel(BuiltMesh m, double y, double r)
        {
            var at = V(0, y - 0.07, 0);
            if (!m.Shows(0.14))
            {
                m.Turned(at, Y, new[] { (0.0, 0.0), (r, 0.0), (r, 0.14), (0.0, 0.14) }, 24, Casting);
                return;
            }
            m.Turned(at, Y, new[] { (r, 0.0), (r - 0.03, 0.07), (r, 0.14), (r - 0.14, 0.14) }, 32, Casting);
            m.Turned(at, Y, new[] { (r - 0.14, 0.14), (r - 0.14, 0.0), (r, 0.0) }, 32, Casting);
            m.Turned(V(0, y - 0.35, 0), Y, new[] { (0.22, 0.0), (0.22, 0.5), (0.0, 0.5) }, 14, ZincDark);
            for (int i = 0; i < 6; i++)
            {
                var spoke = V(Math.Cos(Math.PI * i / 3), 0, Math.Sin(Math.PI * i / 3));
                m.Beam(spoke * 0.2f + Y * (float)y, spoke * (float)(r - 0.12) + Y * (float)y, 0.1, 0.08, Y, Casting);
            }
        }

        /// <summary>the operator's hut by the loading deck, brown boards under a shake roof</summary>
        static void Hut(BuiltMesh m, double x, double z)
        {
            const double Eave = 2.0, Ridge = 2.5;
            m.Box(V(x, Eave / 2 - 0.5, z), X * 2.8f, Y * (float)(Eave + 1), Z * 2.2f, Boards);
            foreach (int s in new[] { -1, 1 })
            {
                m.Beam(V(x, Ridge - 0.04, z), V(x, Eave - 0.06, z + s * 1.3), 3.0, 0.08, Y, Shakes);
                m.Extrude(V(x + s * 1.4, 0, z), X * (s * -0.02f), Z, Y, new[] { (-1.1, Eave), (1.1, Eave), (0.0, Ridge - 0.06) }, Boards);
                foreach (int t in new[] { -1, 1 }) m.Box(V(x + s * 1.4, 0.75, z + t * 1.1), X * 0.1f, Y * 2.5f, Z * 0.1f, Brown);
                m.Box(V(x + 0.1, 1.35, z + s * 1.1), X * 1.7f, Y * 0.8f, Z * 0.06f, Brown);
                m.Box(V(x + 0.1, 1.35, z + s * 1.12), X * 1.54f, Y * 0.64f, Z * 0.05f, DarkGlass);
            }
            m.Box(V(x + 1.4, 0.95, z), X * 0.06f, Y * 1.9f, Z * 0.85f, Brown);
        }
    }
}
