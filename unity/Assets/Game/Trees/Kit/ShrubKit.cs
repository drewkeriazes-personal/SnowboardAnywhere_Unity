using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using static SnowboardAnywhere.Game.Trees.Kit.KitParts;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>A shrub kind of the pack's shrubs/ records (their field 5).</summary>
    public sealed class ShrubKind
    {
        public string Name;
        /// <summary>meshes built (a young conifer draws the kit's spruce and fir LOD1, 4 variants each)</summary>
        public int Variants;
        /// <summary>natural crown radius / height the geometry is built at</summary>
        public double Radius;
        /// <summary>stem or foliage colour range (sRGB hex), dark to light</summary>
        public uint Dark, Light;
        /// <summary>buried, it still shows as a snow-covered hump this high (m, at most; 0: it just disappears)</summary>
        public double Hump;
        /// <summary>the share of the snow mound it takes once more than half buried (mats and saplings hold it, stems do not)</summary>
        public double Mound;
        /// <summary>how high the snow drifts up it where it leaves the snow (m)</summary>
        public double Drift;
        /// <summary>how much it slows a board riding through, 0..1 of the brush drag</summary>
        public double Brush;
    }

    /// <summary>How a shrub shows under the snow.</summary>
    public struct ShrubBurial
    {
        /// <summary>how much shows above the snow (m): the part above it, or a buried mat's or sapling's hump</summary>
        public double Visible;
        /// <summary>the share of the height under the snow as drawn (the material's drift line)</summary>
        public double SnowLine;
        /// <summary>0..1 the snow mound over a half-buried mat or sapling</summary>
        public double Mound;
    }

    /// <summary>What one shrub record draws as: fixed for the record, whatever the snow.</summary>
    public struct ShrubLook
    {
        public int Kind;
        /// <summary>which of the <see cref="ShrubKit.MeshCount"/> meshes</summary>
        public int Mesh;
        /// <summary>crown radius (m), yaw (rad, three.js about +y), brightness, and the drift's share of the snowpack</summary>
        public double Crown, Yaw, Tint, Jitter;
    }

    /// <summary>
    /// Port of game/src/world/trees/shrubs.ts and the per-record half of world/Shrubs.ts: the shrub set (willow, juniper,
    /// sagebrush, young conifers, Gambel oak) built with the tree kit's builder and atlas so it shares the trees' material
    /// and snow, each at unit height and crown radius 1; what a record draws as; and how the snowpack buries it.
    /// </summary>
    public static class ShrubKit
    {
        public const int Willow = 0, Juniper = 1, Sage = 2, YoungConifer = 3, Oak = 4;

        public static readonly ShrubKind[] Kinds =
        {
            new ShrubKind { Name = "willow", Variants = 3, Radius = 0.42, Dark = 0x8a2f1c, Light = 0xb8862e, Hump = 0, Mound = 0, Drift = 0.04, Brush = 0.8 },
            new ShrubKind { Name = "juniper", Variants = 2, Radius = 1.4, Dark = 0x2a3c2d, Light = 0x354b37, Hump = 0.3, Mound = 1, Drift = 0.25, Brush = 0.5 },
            new ShrubKind { Name = "sagebrush", Variants = 2, Radius = 0.6, Dark = 0x707a66, Light = 0x89927d, Hump = 0.25, Mound = 0.8, Drift = 0.2, Brush = 0.6 },
            new ShrubKind { Name = "young conifer", Variants = 4, Radius = 0, Hump = 0.4, Mound = 0.9, Drift = 0.2, Brush = 1 },
            new ShrubKind { Name = "gambel oak", Variants = 2, Radius = 0.5, Dark = 0x4f4339, Light = 0x6e6157, Hump = 0, Mound = 0, Drift = 0.06, Brush = 1 },
        };

        /// <summary>young conifers are spruce or fir (kit species), 60 / 40</summary>
        public static readonly int[] YoungSpecies = { 0, 3 };
        const double YoungSpruceShare = 0.6;

        /// <summary>each kind's first mesh: willow 0..2, juniper 3..4, sagebrush 5..6, young spruce 7..10 and fir 11..14, oak 15..16</summary>
        public static readonly int[] FirstMesh = { 0, 3, 5, 7, 15 };
        public const int MeshCount = 17;

        /// <summary>which young conifer a mesh is, as its <see cref="YoungSpecies"/> index * TreeShapes.Variants + variant; -1 for a shrub's own mesh</summary>
        public static int YoungMesh(int mesh)
        {
            int young = mesh - FirstMesh[YoungConifer];
            return young >= 0 && young < YoungSpecies.Length * TreeShapes.Variants ? young : -1;
        }

        /// <summary>the snow a stem or twig holds (near vertical: a little on the upper side)</summary>
        const double StemHold = 0.15;
        /// <summary>a buried hump fades out under this much more snow (m) than the shrub's height</summary>
        const double HumpFade = 2;

        // ---------------------------------------------------------------- a record

        /// <summary>What the record (x, y, height, radius, kind) draws as: hashed from its position, so the same every visit.</summary>
        public static ShrubLook Look(SpeciesRule species, double x, double y, double h, double r, double kindField)
        {
            int kind = (int)Math.Max(0, Math.Min(Kinds.Length - 1, DetMath.round(kindField)));
            var look = new ShrubLook
            {
                Kind = kind,
                Yaw = Hash.species01(x, y, 5) * Math.PI * 2,
                Tint = 0.92 + 0.16 * Hash.species01(x, y, 13),
                Jitter = 0.9 + 0.2 * Hash.species01(x, y, 23),
            };
            if (kind == YoungConifer)
            {
                int sp = Hash.species01(x, y, 7) < YoungSpruceShare ? 0 : 1, v = (int)(Hash.species01(x, y, 3) * TreeSpecies.Variants) % TreeSpecies.Variants;
                look.Mesh = FirstMesh[kind] + sp * TreeSpecies.Variants + v;
                // a young tree is bushier than a grown one of its species: 1.35 times its natural crown, nudged by the record
                look.Crown = Math.Max(species.CrownRatio[YoungSpecies[sp]] * h * 1.35, Math.Min(r, 0.32 * h));
            }
            else
            {
                int n = Kinds[kind].Variants;
                look.Mesh = FirstMesh[kind] + (int)(Hash.species01(x, y, 3) * n) % n;
                // a willow record is one bush of a clump: about a third of its height across, so the clump reads as stems close together
                look.Crown = Math.Max(0.15, kind == Willow ? Math.Min(r, 0.35 * h) : r);
            }
            return look;
        }

        /// <summary>
        /// How a shrub of this kind and height h (m) shows under depth m of snow. The terrain is the snow surface, so only
        /// what stands above the snowpack is drawn; a juniper, sagebrush or young conifer buried past its top still shows
        /// as a hump, fading out under <see cref="HumpFade"/> m more snow, while willow and oak stems just go under.
        /// </summary>
        public static ShrubBurial Bury(int kind, double h, double depth)
        {
            var k = Kinds[kind];
            double hump = k.Hump > 0 ? Math.Min(k.Hump, 0.35 * h) * Math.Max(0, 1 - Math.Max(0, depth - h) / HumpFade) : 0;
            double visible = Math.Max(h - depth, hump);
            return new ShrubBurial { Visible = visible, SnowLine = 1 - visible / h, Mound = k.Mound * Geom2D.SmoothStep(depth / h, 0.5, 1) };
        }

        // ---------------------------------------------------------------- the meshes

        /// <summary>every built mesh, indexed as <see cref="ShrubLook.Mesh"/>; the young conifers' slots (7..14) are null: the kit's LOD1</summary>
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
