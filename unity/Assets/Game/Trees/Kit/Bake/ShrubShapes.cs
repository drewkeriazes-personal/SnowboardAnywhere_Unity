using System;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;
using static SnowboardAnywhere.Game.Trees.Kit.ShrubKit;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The shrub meshes of <see cref="ShrubKit"/> (port of game/src/world/trees/shrubs.ts), built with the tree kit's builder
    /// and atlas, each at unit height and crown radius 1. Run by the Editor's kit bake; the game loads the result.
    /// </summary>
    public static class ShrubShapes
    {
        /// <summary>the snow a stem or twig holds (near vertical: a little on the upper side)</summary>
        const double StemHold = 0.15;

        /// <summary>every built mesh, indexed as <see cref="ShrubLook.Mesh"/>; the young firs (11..14) are null: the kit's LOD1</summary>
        public static KitMesh[] Build(double[] cellMean, double[] barkMean)
        {
            var o = new KitMesh[MeshCount];
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                if (kind == YoungConifer) continue;
                for (int v = 0; v < Kinds[kind].Variants; v++)
                {
                    var b = kind == Willow ? WillowMesh(v, cellMean, barkMean)
                        : kind == Oak ? OakMesh(v, cellMean, barkMean) : MoundMesh(kind, v, cellMean);
                    o[FirstMesh[kind] + v] = b.Build(Kinds[kind].Radius);
                }
            }
            for (int v = 0; v < YoungVariants; v++)
            {
                o[YoungSpruce + v] = YoungShapes.Spruce(v, cellMean, barkMean);
                o[YoungPine + v] = YoungShapes.Pine(v, cellMean, barkMean);
            }
            return o;
        }

        static double Or(double mean) => mean != 0 ? mean : 0.5;

        /// <summary>the root half of a twig cell: small on screen, the cell's finest twigs would run together</summary>
        static UvRect Twig(int cell)
        {
            var c = TreeAtlas.CellRect(cell);
            return new UvRect { U0 = c.U0, U1 = Lerp(c.U0, c.U1, 0.62), V0 = Lerp(c.V0, c.V1, 0.2), V1 = Lerp(c.V0, c.V1, 0.8) };
        }

        /// <summary>a stem colour in the kind's range, over the swatch's mean so texture x colour lands on it</summary>
        static Rgb Tint(ShrubKind kind, double t, double mean) => Rgb.Hex(kind.Dark).Lerp(Rgb.Hex(kind.Light), t) * (1 / Or(mean));

        /// <summary>a stem as crossed strips along a polyline (2 triangles a segment each); w is the half-width at each point</summary>
        static void Stem(KitBuilder b, V3[] pts, double[] w, double az, UvRect uv, Rgb c, int strips = 2)
        {
            for (int k = 0; k < strips; k++)
            {
                double a = az + k * Math.PI / 2, sx = Math.Cos(a), sz = Math.Sin(a);
                int first = b.Count;
                for (int i = 0; i < pts.Length; i++)
                {
                    var p = pts[i];
                    double t = (double)i / (pts.Length - 1), ao = 0.72 + 0.28 * p.Y;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        double x = p.X + sx * w[i] * sgn, z = p.Z + sz * w[i] * sgn;
                        var (nx, ny, nz) = b.Bent(x, p.Y, z);
                        b.Vert(x, p.Y, z, nx, ny, nz, sgn < 0 ? uv.U0 : uv.U1, Lerp(uv.V0, uv.V1, t), c, ao, StemHold);
                    }
                }
                for (int i = 0; i < pts.Length - 1; i++) { int q = first + i * 2; b.Tri(q, q + 1, q + 2); b.Tri(q + 1, q + 3, q + 2); }
            }
        }

        /// <summary>
        /// willow: straight thin stems fanned out from one tight root, finer twigs between them (a winter willow is a dense mass of
        /// upright red stems, rounded over)
        /// </summary>
        static KitBuilder WillowMesh(int v, double[] cellMean, double[] barkMean)
        {
            const int Stems = 18, Twigs = 12;
            var k = Kinds[Willow];
            double R = k.Radius;
            var r = TreeSpecies.Rng(4100 + v * 37);
            var b = new KitBuilder { NormR = R, NormY = 0.6, HoldK = StemHold };
            var bark = TreeAtlas.BarkRect(2);
            for (int i = 0; i < Stems; i++)
            {
                // the golden angle fills the fan; the outer stems lean more and are shorter, so its top is round
                double az = i * 2.4 + 0.4 * (r() - 0.5), out01 = Math.Sqrt((double)i / Stems);
                double lean = 0.03 + 0.5 * out01 * (0.8 + 0.4 * r());
                double rb = 0.05 * out01, top = i == 0 ? 1 : (1 - 0.4 * out01 * out01) * (0.75 + 0.25 * r());
                double reach = Math.Min(R - rb, top * Math.Tan(lean));
                double dx = Math.Cos(az), dz = Math.Sin(az), bx = dx * rb, bz = dz * rb;
                Stem(b, new[] { new V3(bx, 0, bz), new V3(bx + dx * reach, top, bz + dz * reach) }, new[] { 0.009, 0.003 },
                    r() * Math.PI, bark, Tint(k, r(), barkMean[2]), 1);
            }
            Fan(b, r, k, Twigs, 0.12, 0.05, 0.62, 0.55, 0.82, 0.6, i => i % 2 == 0 ? TreeSpecies.AspenA : TreeSpecies.AspenB, cellMean);
            return b;
        }

        /// <summary>
        /// n cards of the kind's twigs fanned round the middle from height foot, leaning from near upright to lean (rad), the
        /// more upright the taller, so the bush rounds over; long and wide are the cards' lengths and widths (heights)
        /// </summary>
        static void Fan(KitBuilder b, Func<double> r, ShrubKind k, int n, double foot, double upright, double lean,
            double shortest, double longest,
            double wide, Func<int, int> cell, double[] cellMean)
        {
            for (int i = 0; i < n; i++)
            {
                double az = i * 2.4 + 0.5 * r(), out01 = Math.Sqrt((i + 0.5) / n), a = Lerp(upright, lean, out01) + 0.12 * (r() - 0.5);
                double len = Lerp(longest, shortest, out01) * (0.88 + 0.2 * r());
                len = Math.Min(len, k.Radius * 1.05 / Math.Max(0.2, Math.Sin(a)));
                len = Math.Min(len, (1 - foot) / Math.Max(0.2, Math.Cos(a)));
                var dir = new V3(Math.Cos(az) * Math.Sin(a), Math.Cos(a), Math.Sin(az) * Math.Sin(a));
                int c = cell(i);
                Card(b, new V3(0, foot, 0), dir, len, len * wide, r() * Math.PI, 0,
                    c == TreeSpecies.LimberCell ? TreeAtlas.CellRect(c) : Twig(c), Tint(k, r(), cellMean[c]),
                    (x, y, z, t) => 0.7 + 0.3 * t, true);
            }
        }

        /// <summary>Gambel oak: 3 or 4 crooked grey stems, each with three sprays of twigs reaching out and up</summary>
        static KitBuilder OakMesh(int v, double[] cellMean, double[] barkMean)
        {
            var k = Kinds[Oak];
            double R = k.Radius;
            var r = TreeSpecies.Rng(4700 + v * 41);
            var b = new KitBuilder { NormR = R, NormY = 0.55 };
            var bark = TreeAtlas.BarkRect(6);
            int n = 3 + v, cell = v != 0 ? TreeSpecies.AspenB : TreeSpecies.AspenA;
            var twig = Twig(cell);
            var twigTint = Tint(k, 0.25 + 0.3 * r(), cellMean[cell]);
            for (int i = 0; i < n; i++)
            {
                double az = (double)i / n * Math.PI * 2 + (r() - 0.5) * 0.8;
                double rb = 0.04 + 0.1 * r(), lean = 0.15 + 0.35 * r(), top = i == 0 ? 1 : 0.7 + 0.25 * r();
                double dx = Math.Cos(az), dz = Math.Sin(az), bx = dx * rb, bz = dz * rb;
                double reach = Math.Min(R * 0.6 - rb, top * Math.Tan(lean));
                // crooked: the middle point kinks sideways
                double kx = -dz * (r() - 0.5) * 0.12, kz = dx * (r() - 0.5) * 0.12;
                var mid = new V3(bx + dx * reach * 0.45 + kx, top * 0.55, bz + dz * reach * 0.45 + kz);
                var tip = new V3(bx + dx * reach, top, bz + dz * reach);
                Stem(b, new[] { new V3(bx, 0, bz), mid, tip }, new[] { 0.022, 0.014, 0.006 }, az + Math.PI / 2, bark, Tint(k, r(), barkMean[6]));
                // its twigs: sprays out from the middle up, rising, turned a third round from each other
                for (int j = 0; j < 3; j++)
                {
                    var o = mid + (tip + mid * -1) * (0.1 + 0.35 * j);
                    double turn = az + (j - 1) * 0.9 + (r() - 0.5) * 0.4;
                    var dir = new V3(Math.Cos(turn), 0.8 + 0.5 * r(), Math.Sin(turn));
                    double len = (R - Geom2D.Length(o.X, o.Z)) * 1.7;
                    Card(b, o, dir, len, len * 0.95, Math.PI / 2 * j + (r() - 0.5) * 0.6, 0, twig, twigTint,
                        (x, y, z, t) => 0.85, single: true);
                }
            }
            return b;
        }

        /// <summary>
        /// A rounded dome (juniper, sagebrush): an apex, an upper ring at 55 % of the rise pulled in to 72 %, the widest ring
        /// at cy, and a point under it; ring radii jittered by jit so the outline is irregular. 4n triangles.
        /// </summary>
        static void Dome(KitBuilder b, double cy, double r, double hUp, double hDown, int n, double jit, UvRect uv, Rgb c, Func<double> rnd)
        {
            double rot = rnd() * Math.PI * 2, uMid = (uv.U0 + uv.U1) / 2;
            int top = b.Count;
            { var (nx, ny, nz) = b.Bent(0, cy + hUp, 0); b.Vert(0, cy + hUp, 0, nx, ny, nz, uMid, uv.V1, c, 1); }
            int Ring(double y, double rr, double off, double v, double ao, double hold)
            {
                int first = b.Count;
                for (int i = 0; i < n; i++)
                {
                    double a = rot + off + (double)i / n * Math.PI * 2, k = rr * (1 - jit + 2 * jit * rnd());
                    double x = Math.Cos(a) * k, z = Math.Sin(a) * k, yy = y + (rnd() - 0.5) * 0.06;
                    var (nx, ny, nz) = b.Bent(x, yy, z);
                    b.Vert(x, yy, z, nx, ny, nz, Lerp(uv.U0, uv.U1, (double)i / n), v, c, ao, hold);
                }
                return first;
            }
            int r1 = Ring(cy + 0.55 * hUp, 0.72 * r, Math.PI / n, Lerp(uv.V0, uv.V1, 0.75), 0.95, 0.95);
            int r2 = Ring(cy, r, 0, Lerp(uv.V0, uv.V1, 0.4), 0.8, 0.7);
            int bot = b.Count;
            b.Vert(0, cy - hDown, 0, 0, -1, 0, uMid, uv.V0, c, 0.5, 0);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                b.Tri(top, r1 + j, r1 + i);
                b.Tri(r1 + i, r1 + j, r2 + j); b.Tri(r1 + i, r2 + j, r2 + i);
                b.Tri(bot, r2 + i, r2 + j);
            }
        }

        /// <summary>
        /// juniper (a wide low mat of drooping boughs, thick with snow) and sagebrush (a ragged round tuft): the boughs or
        /// twigs over a small dark dome, which keeps the middle closed and shows as the hump once snow has buried the rest
        /// </summary>
        static KitBuilder MoundMesh(int kind, int v, double[] cellMean)
        {
            const int Sides = 4, Cards = 12;
            var k = Kinds[kind];
            var r = TreeSpecies.Rng(5300 + kind * 101 + v * 43);
            bool juniper = kind == Juniper;
            var b = new KitBuilder { NormR = k.Radius, NormY = juniper ? 0.3 : 0.5 };
            var c = Tint(k, 0.3 + 0.5 * r(), cellMean[TreeSpecies.Dense]);
            var dense = TreeAtlas.CellRect(TreeSpecies.Dense);
            if (juniper)
            {
                Dome(b, 0.28, k.Radius * 0.74, 0.46, 0.28, Sides, 0.18, dense, c * 0.7, r);
                b.Kind = KitMesh.BranchCard;
                for (int i = 0; i < Cards; i++)
                {
                    bool upper = i >= 7;
                    double az = i * 2.4 + 0.5 * r(), rise = upper ? 0.5 + 0.3 * r() : 0.12 + 0.15 * r();
                    double len = k.Radius * (upper ? 0.72 : 0.98) * (0.9 + 0.2 * r());
                    int cell = i % 2 == 0 ? TreeSpecies.SpruceA : TreeSpecies.SpruceB;
                    var dir = new V3(Math.Cos(az) * Math.Cos(rise), Math.Sin(rise), Math.Sin(az) * Math.Cos(rise));
                    Card(b, new V3(0, upper ? 0.42 : 0.24, 0), dir, len, len * 1.25, (i % 2 == 1 ? 1 : -1) * (0.45 + 0.3 * r()), 0,
                        TreeAtlas.CellRect(cell), Tint(k, r(), cellMean[cell]), (x, y, z, t) => 0.65 + 0.35 * t, true);
                }
                return b;
            }
            Dome(b, 0.34, k.Radius * 0.42, 0.34, 0.34, Sides, 0.2, dense, c * 0.75, r);
            b.HoldK = 0.5;
            Fan(b, r, k, Cards, 0.06, 0.1, 1, 0.66, 0.92, 0.8, i => i % 2 == 1 ? TreeSpecies.AspenA : TreeSpecies.LimberCell, cellMean);
            return b;
        }
    }
}
