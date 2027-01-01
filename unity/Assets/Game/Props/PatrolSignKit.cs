using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A handwritten patrol sign, after Drew's photo at Copper Mountain: a flexible plastic disc threaded on a bamboo pole through a
    /// slot near its top and bottom, so it bows and the pole shows in front of it past them, with two punched holes, cane joints, the
    /// pole's worn red paint, and the frost, rime, icicles and snow of the night. The words are <see cref="PatrolFace"/>'s.
    /// Local space: x to the reader's right, y up from the snow, faces toward -z.
    /// </summary>
    public static class PatrolSignKit
    {
        const double PoleR = 0.021, Sunk = 0.7, JointR = 1.24;
        /// <summary>the print stands off the disc, and goes where its lines would be well under a pixel wide</summary>
        const double Off = 0.003, PrintGoes = 0.1;
        /// <summary>how much of a disc is ink, for its mean colour far off</summary>
        const double InkShare = 0.12;

        static readonly Coat Bamboo = Coat.Of(Surface.WornPaint, "#b89f68"), Joint = Coat.Of(Surface.WornPaint, "#8d7446"),
            Red = Coat.Of(Surface.WornPaint, "#b03a2c"), Rime = Coat.Of(Surface.Snow, "#f1f5fa"), Ice = Coat.Of(Surface.Enamel, "#dbe8ef"),
            Ink = Coat.Of(Surface.Enamel, "#15161a"), Slot = Coat.Of(Surface.Enamel, "#2a2d30");

        public static (BuiltMesh mesh, SignPrint print) Build(PatrolSign sign, SignFont font, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            var disc = sign.Disc;
            var rng = new Rng(sign.Seed ^ 0x9e3779b9);
            Pole(m, disc, rng);
            var print = finest < PrintGoes ? new SignPrint(font) : null;
            Sheet(m, disc, print == null ? disc.Plastic.Mixed(Ink, InkShare) : disc.Plastic);
            Ices(m, disc, rng);
            Lean(m.Pos, disc);
            Heap(m, disc);
            if (print == null) return (m, null);
            Marks(print, sign);
            Lean(print.Pos, disc);
            return (m, print);
        }

        static void Lean(List<Float3> points, PatrolDisc disc)
        {
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                points[i] = new Float3((float)(p.X + p.Y * disc.LeanRight), p.Y, (float)(p.Z + p.Y * disc.LeanBack));
            }
        }

        /// <summary>a place on the disc's front, (x, y) from its middle before it is turned on the pole</summary>
        static Float3 On(PatrolDisc disc, double x, double y, double before)
        {
            double cos = Math.Cos(disc.Roll), sin = Math.Sin(disc.Roll);
            return new Float3((float)(x * cos + y * sin), (float)(disc.Middle + y * cos - x * sin), (float)(disc.Depth(y) - before));
        }

        /// <summary>the cane, a length from joint to joint at a time, each with what is left of its paint</summary>
        static void Pole(BuiltMesh m, PatrolDisc disc, Rng rng)
        {
            Float3 At(double y) => new Float3(0, (float)y, 0);
            m.Keep = true;
            for (double y = -Sunk; y < disc.PoleTop;)
            {
                double next = Math.Min(disc.PoleTop, y + 0.22 + 0.12 * rng.next()), worn = disc.Paint * (0.35 + 0.65 * rng.next());
                m.Tube(new[] { At(y), At(next) }, PoleR, 8, Bamboo.Mixed(Red, worn).Clear());
                if (next < disc.PoleTop && m.Shows(0))
                    m.Turned(At(next - 0.007), Float3.Up,
                        new[] { (PoleR, 0.0), (JointR * PoleR, 0.005), (JointR * PoleR, 0.01), (PoleR, 0.015) }, 8,
                        Joint.Mixed(Red, worn / 2).Clear());
                y = next;
            }
            m.Keep = false;
        }

        /// <summary>the disc: one sheet seen from both sides, bowed over the pole, paler where frost has come in from its rim</summary>
        static void Sheet(BuiltMesh m, PatrolDisc disc, Coat plastic)
        {
            var across = m.Finest < 0.1 ? new[] { -1, -0.93, -0.78, -0.4, 0, 0.4, 0.78, 0.93, 1 } : new double[] { -1, 0, 1 };
            int rows = m.Finest <= 0 ? 24 : m.Finest < 0.1 ? 16 : 8;
            plastic = plastic.Clear();
            foreach (int side in new[] { -1, 1 })
            {
                int from = m.Pos.Count;
                for (int j = 0; j <= rows; j++)
                {
                    double y = disc.B * Math.Sin(Math.PI * ((double)j / rows - 0.5)), half = disc.HalfWide(y);
                    double slope = 2 * disc.Bow * y / (PatrolDisc.SlotAt * disc.B * PatrolDisc.SlotAt * disc.B);
                    var normal = new Float3(0, (float)(-side * slope), side).Normalized;
                    foreach (double t in across)
                    {
                        double x = t * half, rim = Geom2D.Length(x / disc.A, y / disc.B);
                        double patchy = 0.75 + 0.25 * Math.Sin(9 * x + 5 * Math.Sin(7 * y));
                        double frost = 0.75 * patchy * Geom2D.SmoothStep(rim, 1.02 - 0.3 * disc.Frost, 1.04) * Math.Min(1, 2 * disc.Frost);
                        m.Vert(On(disc, x, y, 0), normal, x, y, plastic.Mixed(Rime, frost));
                    }
                }
                int row = across.Length;
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i + 1 < row; i++)
                    {
                        int a = from + j * row + i;
                        m.Face(a, a + 1, a + row + 1);
                        m.Face(a, a + row + 1, a + row);
                    }
            }
        }

        /// <summary>snow along the disc's top edge, rime the wind has built out from one side, and what drips off the bottom</summary>
        static void Ices(BuiltMesh m, PatrolDisc disc, Rng rng)
        {
            Float3 Rim(double angle)
            {
                double y = disc.B * Math.Cos(angle);
                return On(disc, Math.Sign(angle) * disc.HalfWide(y), y, 0);
            }
            void Edge(double from, double to, double r)
            {
                var path = new List<Float3>();
                for (int i = 0; i <= 8; i++) path.Add(Rim(from + (to - from) * i / 8));
                m.Tube(path, r, 6, Rime);
            }
            if (disc.Frost > 0.5) Edge(-0.5 * rng.next() - 0.15, 0.5 * rng.next() + 0.15, 0.013);
            if (disc.Rime != 0) Edge(disc.Rime * 0.7, disc.Rime * 2.2, 0.018);
            for (int i = 0; i < disc.Icicles; i++)
            {
                double x = 0.62 * disc.A * (2 * rng.next() - 1);
                double y = -disc.B * Math.Pow(1 - Math.Pow(Math.Abs(x) / disc.A, disc.Square), 1 / disc.Square);
                double r = 0.007 + 0.006 * rng.next(), l = 0.05 + 0.13 * rng.next();
                m.Turned(On(disc, x, y + 0.008, 0), -Float3.Up, new[] { (r, 0.0), (0.7 * r, 0.4 * l), (0, l) }, 6, Ice.Clear());
            }
        }

        /// <summary>the snow stamped and blown up round the pole's foot, reaching down past it for the slope it stands on</summary>
        static void Heap(BuiltMesh m, PatrolDisc disc)
        {
            const double Wide = 0.6, Steep = 0.17, Falls = 0.9;
            int rings = m.Finest <= 0 ? 8 : m.Finest < 0.1 ? 5 : 3, sides = m.Sides(Wide, 16), from = m.Pos.Count;
            for (int i = 0; i <= rings; i++)
                for (int k = 0; k <= sides; k++)
                {
                    double a = 2 * Math.PI * k / sides, r = Wide * i / rings, high = disc.Mound * Math.Exp(-r * r / (Steep * Steep));
                    double down = 2 * r * (high / (Steep * Steep) + Falls), x = Math.Cos(a), z = Math.Sin(a);
                    m.Vert(new Float3((float)(r * x), (float)(high - Falls * r * r), (float)(r * z)),
                        new Float3((float)(down * x), 1, (float)(down * z)).Normalized, r * x, r * z, Rime);
                }
            for (int i = 0; i < rings; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = from + i * (sides + 1) + k, b = a + sides + 1;
                    m.Face(a, a + 1, b + 1);
                    m.Face(a, b + 1, b);
                }
        }

        static void Marks(SignPrint print, PatrolSign sign)
        {
            var disc = sign.Disc;
            // the words are set flat and laid on the turned, bowed disc after
            void Lay(IReadOnlyList<(double x, double y)> line, double wide, Coat coat)
            {
                int from = print.Pos.Count;
                print.Stroke(line, 0, wide, (coat.R, coat.G, coat.B));
                for (int i = from; i < print.Pos.Count; i++) print.Pos[i] = On(disc, print.Pos[i].X, print.Pos[i].Y, Off);
            }
            double slot = PatrolDisc.SlotAt * disc.B, hole = 0.86 * disc.B;
            foreach (double y in new[] { -slot, slot }) Lay(new[] { (-0.035, y), (0.035, y) }, 0.016, Slot);
            foreach (double x in new[] { -0.075, 0.075 }) Lay(new[] { (x - 0.002, hole), (x + 0.002, hole) }, 0.017, Slot);
            foreach (var s in sign.Strokes) Lay(s.Points, s.Wide, s.Ink < 1 ? disc.Plastic.Mixed(Ink, s.Ink) : Ink);
        }
    }
}
