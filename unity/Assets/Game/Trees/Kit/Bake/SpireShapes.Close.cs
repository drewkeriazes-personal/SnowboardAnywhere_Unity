using System;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The spires within a few metres of the rider. A bough is LOD0's from the same plan, in several arched sprays folded over
    /// their stems in place of one flat card, so none is a sheet and none is seen as a blade. Each spray carries a snow cap: low
    /// domes that say how deep their snow gets and from what load on (<see cref="KitMesh.SnowCap"/>), which the shader raises and
    /// widens. Finer low in the tree, where the rider is.
    /// </summary>
    static partial class SpireShapes
    {
        /// <summary>under this share of the crown a bough has four side sprays, under the next two, and over it none</summary>
        const double FullTo = 0.34, SomeTo = 0.62;
        /// <summary>how far a spray's sides fall from its stem (rad), and the share of LOD0's roll a bough keeps</summary>
        const double Fold = 0.5, RollKept = 0.45;
        /// <summary>a lump's height as a share of its half width, and how much longer than its share of the stem it is</summary>
        const double CapDeep = 0.45, LumpOver = 1.35;
        /// <summary>how many radii from its middle a lump's place, in its colour, can say (TreeKit.hlsl CAP_REACH)</summary>
        const double LumpReach = 1.25;

        /// <summary>the near trees' own mesh; null for a form not built here</summary>
        public static KitBuilder Close(Species sp, double R, int variant, int seed, double[] cellMean, double[] barkMean)
        {
            var tree = Make(sp, R, variant, seed);
            var r = TreeSpecies.Rng(seed + 1);
            var tints = TreeShapes.TintsOf(sp, variant, cellMean, barkMean, r);
            var b = new KitBuilder { NormR = R, NormY = TreeShapes.NormY(sp.Form) };
            TrunkOf(b, tree, tints.Bark, 9);
            Middle(b, tree, tints.Needle * 0.75);
            b.Kind = KitMesh.BranchCard;
            // the plan's draws are LOD0's; the sprays take theirs from a stream of their own
            var own = TreeSpecies.Rng(seed + 7);
            foreach (var g in PlanBoughs(tree, r)) CloseBough(b, tree, g, own, tints.Needle);
            Leader(b, tree, tints.Needle);
            return b;
        }

        static void CloseBough(KitBuilder b, Tree tree, in Bough g, Func<double> r, Rgb needle)
        {
            var side = V3.Cross(g.Dir, new V3(0, 1, 0)).Normalized().Rotate(g.Dir, g.Roll * RollKept);
            var up = V3.Cross(side, g.Dir);
            if (up.Y < 0) (up, side) = (up * -1, side * -1);
            // LOD0's card in the middle of its width: root, kink and tip, here one arch through the three
            V3 root = g.Root, kink = root + g.Dir * (g.Len / 2);
            V3 tip = kink + (g.Dir * Math.Cos(g.Bend) + up * -Math.Sin(g.Bend)) * (g.Len / 2);
            V3 Stem(double u) => root * (2 * (u - 0.5) * (u - 1)) + kink * (-4 * u * (u - 1)) + tip * (2 * u * (u - 0.5));
            int sides = g.T < FullTo ? 4 : g.T < SomeTo ? 2 : 0;
            double reach = g.Reach;
            var spray = new Spray { Side = side, Up = up, Needle = needle, Reach = reach };
            for (int k = 0; k < sides; k++)
            {
                int way = (k + g.N) % 2 == 0 ? 1 : -1;
                double from = (sides == 4 ? 0.06 + 0.17 * k : 0.14 + 0.24 * k) + 0.05 * r(), lean = 0.85 + 0.25 * (r() - 0.5);
                double len = g.Width * (sides == 4 ? 0.66 - 0.05 * k : 0.62) * (0.85 + 0.3 * r());
                V3 at = Stem(from), dir = (g.Dir * Math.Cos(lean) + side * (way * Math.Sin(lean)) + up * (0.08 - 0.16 * r())).Normalized();
                double sag = 0.18 + 0.16 * r();
                var across = V3.Cross(up, dir).Normalized();
                spray.Side = across; spray.Up = V3.Cross(dir, across);
                if (spray.Up.Y < 0) spray.Up = spray.Up * -1;
                spray.At = u => at + dir * (len * u) + new V3(0, -sag * len * u * u, 0);
                spray.Half = u => len * Lerp(0.2, 0.32, u);
                spray.Cell = CellOf(tree, g.N + k + 1);
                spray.Draw(b, sides == 4 ? 2 : 1);
                // the spray against the trunk is half hidden
                spray.Cap(b, r, 1, sides == 4 && k > 0 ? 7 : 5);
            }
            double first = sides > 0 ? 0.3 : 0;
            double wide = g.Width * (sides > 0 ? 0.28 : 0.42);
            spray.Side = side; spray.Up = up;
            spray.At = u => Stem(Lerp(first, 1, u));
            spray.Half = u => wide * Lerp(0.6, 1, u);
            spray.Cell = CellOf(tree, g.N);
            spray.Draw(b, sides > 0 ? 2 : 1);
            spray.Cap(b, r, sides == 4 ? 2 : 1, sides == 4 ? 7 : 5);
        }

        /// <summary>one spray of needles: an atlas cell bent along <see cref="At"/> and folded down either side of it</summary>
        sealed class Spray
        {
            public Func<double, V3> At;
            public Func<double, double> Half;
            public V3 Side, Up;
            public double Reach;
            public UvRect Cell;
            public Rgb Needle;

            /// <summary>the place u along the stem (0..1) and v across (-1..1)</summary>
            V3 Point(double u, double v)
            {
                double half = Half(u);
                return At(u) + Side * (half * v * Math.Cos(Fold)) + Up * (-half * Math.Abs(v) * Math.Sin(Fold));
            }

            public void Draw(KitBuilder b, int segs)
            {
                int first = b.Count;
                for (int s = 0; s <= segs; s++)
                    for (int k = 0; k < 3; k++)
                    {
                        double u = (double)s / segs, v = k - 1;
                        V3 p = Point(u, v);
                        var (nx, ny, nz) = b.Bent(p.X, p.Y, p.Z);
                        // half the soft crown normal, half the side of the fold it lies on
                        var n = (new V3(nx, ny, nz).Normalized() + (Up + Side * (0.7 * v)) * 0.6).Normalized();
                        b.Vert(p.X, p.Y, p.Z, n.X, n.Y, n.Z, Lerp(Cell.U0, Cell.U1, u), Lerp(Cell.V0, Cell.V1, k / 2.0), Needle,
                            BoughShade(p.X, p.Y, p.Z, Reach) * (0.85 + 0.15 * u), 1 - (1 - TIP_HOLD) * u * u);
                    }
                Quads(b, first, segs, 2);
            }

            static void Quads(KitBuilder b, int first, int along, int across)
            {
                for (int s = 0; s < along; s++)
                    for (int k = 0; k < across; k++)
                    {
                        int a = first + s * (across + 1) + k, c = a + across + 1;
                        b.Tri(a, a + 1, c); b.Tri(a + 1, c + 1, c);
                    }
            }

            /// <summary>
            /// the snow on it: lumps along the stem, each a dome of its own reaching over the next one's end, in rings of so many
            /// sides
            /// </summary>
            public void Cap(KitBuilder b, Func<double> r, int lumps, int sides)
            {
                float kind = b.Kind;
                b.Kind = KitMesh.SnowCap;
                for (int i = 0; i < lumps; i++)
                {
                    double along = Math.Min(0.46, 0.5 / lumps * LumpOver * (0.85 + 0.3 * r())), across = 0.8 + 0.1 * r();
                    double u = Math.Clamp((i + 0.5 + 0.3 * (r() - 0.5)) / lumps, along, 0.96 - along), v = 0.2 * (r() - 0.5);
                    // the tip's lump starts later: the wind and the bend of a thin tip leave it barer
                    Lump(b, u, v, along, across, 0.36 * r() + 0.08 * u, sides);
                }
                b.Kind = kind;
            }

            /// <summary>one lump about (u, v), of half that length and width, whose snow starts at the load start</summary>
            void Lump(KitBuilder b, double u, double v, double along, double across, double start, int sides)
            {
                V3 mid = Point(u, v);
                double wide = Half(u) * across, slope = 2 * CapDeep / wide;
                int Vert(double x, double y)
                {
                    // the snow fills the fold the spray makes under it: its top is one round back
                    double at = v + across * y, rise = Math.Max(0, 1 - x * x - y * y);
                    V3 p = Point(u + along * x, at), off = p + mid * -1;
                    double fill = rise > 0 ? 0.7 * Half(u + along * x) * Math.Sin(Fold) * Math.Max(0, Math.Abs(at) - Math.Abs(v)) : 0;
                    double shade = Lerp(0.72, 1, Clamp01(Geom2D.Length(p.X, p.Z) / Reach));
                    return b.Vert(p.X, p.Y, p.Z, off.X * slope, 1, off.Z * slope, (CapDeep * wide * rise + fill) / b.NormR, start,
                        new Rgb(shade, 0.5 + 0.5 * x / LumpReach, 0.5 + 0.5 * y / LumpReach), 1);
                }
                int first = Vert(0, 0);
                // the outer ring's flats are a radius from the middle and the snow ends inside that, so it never ends in a straight edge
                foreach (double ring in new[] { 0.55, 1 / Math.Cos(Math.PI / sides) })
                    for (int k = 0; k < sides; k++)
                    {
                        double a = 2 * Math.PI * k / sides;
                        Vert(ring * Math.Cos(a), ring * Math.Sin(a));
                    }
                for (int k = 0; k < sides; k++)
                {
                    int a = first + 1 + k, c = first + 1 + (k + 1) % sides, d = a + sides, e = c + sides;
                    b.Tri(first, a, c); b.Tri(a, d, e); b.Tri(a, e, c);
                }
            }
        }
    }
}
