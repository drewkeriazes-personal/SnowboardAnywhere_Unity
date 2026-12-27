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

        /// <summary>every built mesh, indexed as <see cref="ShrubLook.Mesh"/>; the young firs' slots (11..14) are null: the kit's LOD1</summary>
        public static KitMesh[] Build(double[] cellMean, double[] barkMean)
        {
            var o = new KitMesh[MeshCount];
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                if (kind == YoungConifer) continue;
                for (int v = 0; v < Kinds[kind].Variants; v++)
                {
                    var b = kind == Willow ? WillowMesh(v, barkMean) : kind == Oak ? OakMesh(v, cellMean, barkMean) : MoundMesh(kind, v, cellMean);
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

        /// <summary>a stem colour in the kind's range, over the swatch's mean so texture x colour lands on it</summary>
        static Rgb Tint(ShrubKind kind, double t, double mean) => Rgb.Hex(kind.Dark).Lerp(Rgb.Hex(kind.Light), t) * (1 / Or(mean));

        /// <summary>a stem as two crossed strips along a polyline (4 triangles a segment); w is the half-width at each point</summary>
        static void Stem(KitBuilder b, V3[] pts, double[] w, double az, UvRect uv, Rgb c)
        {
            for (int k = 0; k < 2; k++)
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
        /// willow: 10 to 12 straight thin stems from one tight root, opening a little toward the top like a vase (a winter
        /// willow is a dense mass of upright red stems)
        /// </summary>
        static KitBuilder WillowMesh(int v, double[] barkMean)
        {
            var k = Kinds[Willow];
            double R = k.Radius;
            var r = TreeSpecies.Rng(4100 + v * 37);
            var b = new KitBuilder { NormR = R, NormY = 0.6 };
            var bark = TreeAtlas.BarkRect(2);
            int n = 10 + v;
            for (int i = 0; i < n; i++)
            {
                double az = (double)i / n * Math.PI * 2 + (r() - 0.5) * 0.7;
                double rb = 0.01 + 0.05 * Math.Sqrt(r()), lean = 0.04 + 0.2 * r(), top = i == 0 ? 1 : 0.55 + 0.42 * r();
                double dx = Math.Cos(az), dz = Math.Sin(az), bx = dx * rb, bz = dz * rb;
                double reach = Math.Min(R - rb, top * Math.Tan(lean));
                double roll = az + Math.PI / 4 + r();
                Stem(b, new[] { new V3(bx, 0, bz), new V3(bx + dx * reach, top, bz + dz * reach) }, new[] { 0.008, 0.003 }, roll, bark, Tint(k, r(), barkMean[2]));
            }
            return b;
        }

        /// <summary>Gambel oak: 3 or 4 crooked grey stems, each with a twig spray reaching out and up from near its top</summary>
        static KitBuilder OakMesh(int v, double[] cellMean, double[] barkMean)
        {
            var k = Kinds[Oak];
            double R = k.Radius;
            var r = TreeSpecies.Rng(4700 + v * 41);
            var b = new KitBuilder { NormR = R, NormY = 0.55 };
            var bark = TreeAtlas.BarkRect(6);
            int n = 3 + v, cell = v != 0 ? TreeSpecies.AspenB : TreeSpecies.AspenA;
            var twig = TreeAtlas.CellRect(cell);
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
                // the spray: out from two thirds of the way up, rising, rolled so it is seen from the side
                var o = mid + (tip + mid * -1) * 0.4;
                var dir = new V3(dx, 0.7 + 0.4 * r(), dz);
                double roll = Math.PI / 2 + (r() - 0.5) * 0.6;
                Card(b, o, dir, (R - Geom2D.Length(o.X, o.Z)) * 1.25, R * 0.75, roll, -0.15, twig, twigTint, (x, y, z, t) => 0.85, single: true);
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

        /// <summary>juniper (a wide low mat) and sagebrush (a round bush): one dome of the dense foliage cell</summary>
        static KitBuilder MoundMesh(int kind, int v, double[] cellMean)
        {
            var k = Kinds[kind];
            var r = TreeSpecies.Rng(5300 + kind * 101 + v * 43);
            bool juniper = kind == Juniper;
            var b = new KitBuilder { NormR = k.Radius, NormY = juniper ? 0.3 : 0.5 };
            var c = Tint(k, 0.3 + 0.5 * r(), cellMean[TreeSpecies.Dense]);
            if (juniper) Dome(b, 0.32, k.Radius, 0.68, 0.32, 9, 0.18, TreeAtlas.CellRect(TreeSpecies.Dense), c, r);
            else Dome(b, 0.48, k.Radius, 0.52, 0.48, 9, 0.12, TreeAtlas.CellRect(TreeSpecies.Dense), c, r);
            return b;
        }
    }
}
