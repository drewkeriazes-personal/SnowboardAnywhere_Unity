using System;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The spires within a few metres of the rider. A bough is LOD0's from the same plan, in several arched sprays folded over
    /// their stems in place of one flat card, so none is a sheet and none is seen as a blade. Each spray carries a snow cap: a
    /// low mesh whose crests, saddles and rim say how deep its snow gets and from what load on
    /// (<see cref="KitMesh.SnowCap"/>), which the shader raises. Finer low in the tree, where the rider is.
    /// </summary>
    static partial class SpireShapes
    {
        /// <summary>under this share of the crown a bough has four side sprays, under the next two, and over it none</summary>
        const double FullTo = 0.34, SomeTo = 0.62;
        /// <summary>how far a spray's sides fall from its stem (rad), and the share of LOD0's roll a bough keeps</summary>
        const double Fold = 0.5, RollKept = 0.45;
        /// <summary>a cap's deepest snow as a share of its spray's half width, and the load past which the rim itself would hold any</summary>
        const double CapDeep = 0.4, RimStart = 1.3;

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
                spray.Cap(b, r, g.T < FullTo ? 2 : 1, g.T < FullTo);
            }
            double first = sides > 0 ? 0.3 : 0;
            double wide = g.Width * (sides > 0 ? 0.28 : 0.42);
            spray.Side = side; spray.Up = up;
            spray.At = u => Stem(Lerp(first, 1, u));
            spray.Half = u => wide * Lerp(0.6, 1, u);
            spray.Cell = CellOf(tree, g.N);
            spray.Draw(b, sides > 0 ? 2 : 1);
            spray.Cap(b, r, sides > 0 ? 2 : 1, sides == 4);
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

            /// <summary>the snow on it: lumps along the stem with a saddle between, inside the spray's outline</summary>
            public void Cap(KitBuilder b, Func<double> r, int lumps, bool fine)
            {
                double[] across = fine ? new[] { -0.84, -0.5, 0, 0.5, 0.84 } : new[] { -0.84, -0.33, 0.33, 0.84 };
                // a lump is one row of crests, or two up close, where one shows as a peak
                int cols = across.Length, of = fine ? 3 : 2, rows = lumps * of + 1;
                var p = new V3[rows, cols];
                var deep = new double[rows, cols];
                var start = new double[rows, cols];
                for (int i = 0; i < rows; i++)
                {
                    bool end = i == 0 || i == rows - 1, crest = i % of != 0;
                    double u = Lerp(0.02, 0.86, (i + (end ? 0 : 0.3 * (r() - 0.5))) / (rows - 1));
                    // the tip's lump starts later: the wind and the bend of a thin tip leave it barer
                    double begins = crest ? 0.08 + 0.25 * r() + 0.15 * u : 0.75 + 0.25 * r();
                    for (int k = 0; k < cols; k++)
                    {
                        bool rim = end || k == 0 || k == cols - 1;
                        double v = across[k] * (end ? 0.55 : crest ? 1 : 0.8) + (rim ? 0 : 0.14 * (r() - 0.5));
                        p[i, k] = Point(u, v);
                        start[i, k] = rim ? RimStart : Math.Clamp(begins + 0.35 * Math.Abs(across[k]) + 0.3 * (r() - 0.5), 0, 1);
                        deep[i, k] = Half(u) * CapDeep * (crest ? 1 : 0.7) * (rim ? 1 : 0.85 + 0.3 * r());
                    }
                }
                // the shape at a full load gives the normals
                V3 Top(int i, int k) => p[i, k] + new V3(0, deep[i, k] * Math.Max(0, CapFull(start[i, k])), 0);
                int first = b.Count;
                float kind = b.Kind;
                b.Kind = KitMesh.SnowCap;
                for (int i = 0; i < rows; i++)
                    for (int k = 0; k < cols; k++)
                    {
                        V3 du = Top(Math.Min(i + 1, rows - 1), k) + Top(Math.Max(i - 1, 0), k) * -1;
                        V3 dv = Top(i, Math.Min(k + 1, cols - 1)) + Top(i, Math.Max(k - 1, 0)) * -1;
                        V3 n = V3.Cross(du, dv).Normalized(), q = p[i, k];
                        if (n.Y < 0) n = n * -1;
                        double shade = Lerp(0.72, 1, Clamp01(Geom2D.Length(q.X, q.Z) / Reach));
                        b.Vert(q.X, q.Y, q.Z, n.X, n.Y, n.Z, deep[i, k] / b.NormR, start[i, k], new Rgb(1, 1, 1), shade);
                    }
                Quads(b, first, rows - 1, cols - 1);
                b.Kind = kind;
            }
        }

        /// <summary>
        /// a cap's snow at a vertex under a full load, as a share of its full depth (TreeKit.hlsl TreeCapFull at load 1); under 0
        /// there is none, and between two vertices its 0 is the snow's edge
        /// </summary>
        static double CapFull(double start) => (1 - start) / Math.Max(1 - start, 0.3);
    }
}
