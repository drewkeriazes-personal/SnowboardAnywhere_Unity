using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>What TreeWells reads of the pack: the fall line (Pack.fallAt), the mask's groomed share and the stand.</summary>
    public interface IWellGround : IStandGround
    {
        /// <summary>the downhill gradient (dz/dx, dz/dy negated) into `o`</summary>
        double[] fallAt(double x, double y, double[] o);
        /// <summary>0..1 groomed share here (TS pack.mask's channel 2; 0 with no mask)</summary>
        double groomedAt(double x, double y);
    }

    /// <summary>one drawn tree: base (x, y, z), height, crown radius and species index (trees/species.ts)</summary>
    public delegate void TreeVisitor(double x, double y, double z, double h, double crown, int species);

    /// <summary>The trees loaded near the rider (TS Vegetation.forEachTree)</summary>
    public interface ITreeSource
    {
        void forEachTree(double x0, double y0, double x1, double y1, TreeVisitor fn);
    }

    /// <summary>
    /// FEAT-216: tree wells, the CPU half of world/TreeWells.ts line for line (the design notes are there): the wells near
    /// the rider stamped into a SIZE m square of RES texels, read back bilinearly by `at`, which the ground adds to its
    /// height (DemGround.wells). The renderer half is U-48's Game/Terrain/TerrainWells: it feeds the trees from the tree
    /// stream and builds a copy of `data` into the near terrain chunks' heights, in place of TS's DataTexture and WELL_GLSL.
    /// </summary>
    public sealed class TreeWells
    {
        /// <summary>the window's side (m)</summary>
        public const int SIZE = 128;
        const int RES = 512, SNAP = 16, EDGE = 8;
        const double TEXEL = (double)SIZE / RES;
        /// <summary>the deepest well (m): 255 in `data`</summary>
        public const double WELL_MAX = 1;
        const double WELL_K = 0.5;
        const double REACH_K = 0.5, REACH_MIN = 1, REACH_MAX = 2;
        const double MIN_H = 4;
        const double SPRING_K = 0.35;
        static readonly bool[] WELL_SPECIES = { true, false, false, true, false, true, false, false, false, true };
        const int RECHECK = 20;

        public readonly byte[] data = new byte[RES * RES];
        /// <summary>the window's origin (pack x, y); NaN until the first fill</summary>
        public double x0 = double.NaN, y0 = double.NaN;
        /// <summary>wells stamped in the last fill (for checks)</summary>
        public int count;
        SnowpackState snow = Snowpack.snowpackState(2, SnowDay.mid, 0);
        bool spring;
        double sig = double.NaN;
        int wait;
        readonly List<double> stamps = new List<double>();
        readonly double[] tmp = new double[4];
        readonly double[] asp = new double[2];
        readonly IWellGround pack;
        readonly ITreeSource trees;

        public TreeWells(IWellGround pack, ITreeSource trees) { this.pack = pack; this.trees = trees; }

        /// <summary>the day's snowpack and whether it is a spring day</summary>
        public void setSnow(SnowpackState st, SnowDay day) { snow = st; spring = day == SnowDay.spring; }

        /// <summary>the well's depth at a point (m, &lt;= 0; 0 outside the window), bilinear over the texels as the GPU filters them</summary>
        public double at(double x, double y)
        {
            double fx = (x - x0) / TEXEL - 0.5, fy = (y - y0) / TEXEL - 0.5;
            if (!(fx >= 0 && fy >= 0 && fx < RES - 1 && fy < RES - 1)) return 0;
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fy), k = j * RES + i;
            double tx = fx - i, ty = fy - j;
            var d = data;
            double a = d[k] + (d[k + 1] - d[k]) * tx, b = d[k + RES] + (d[k + RES + 1] - d[k + RES]) * tx;
            return -(a + (b - a) * ty) / 255 * WELL_MAX;
        }

        /// <summary>
        /// a conifer's well depth at its trunk (m): the snowpack's share, none on a groomer, less in spring, and shallower
        /// in closed timber than round a lone glade tree, as the snowpack under the stand is
        /// </summary>
        double depthAt(double x, double y, double z)
        {
            var f = pack.fallAt(x, y, tmp);
            double l = Geom2D.Length(f[0], f[1], 1);
            var a = Snowpack.aspectOf(f[0] / l, f[1] / l, asp); // the normal leans downhill
            double groomed = pack.groomedAt(x, y);
            double depth = Snowpack.snowpackDepth(snow, z, a[0], a[1], pack.StandAt(x, y));
            return Math.Min(WELL_MAX, WELL_K * depth) * (1 - groomed) * (spring ? SPRING_K : 1);
        }

        /// <summary>follow the rider (pack x, y): restamp when the window moves, or when the trees or the snow in it changed; true when it restamped</summary>
        public bool update(double x, double y)
        {
            double ox = Math.Floor((x - SIZE / 2) / SNAP) * SNAP, oy = Math.Floor((y - SIZE / 2) / SNAP) * SNAP;
            bool moved = ox != x0 || oy != y0;
            if (!moved && --wait > 0) return false;
            wait = RECHECK;
            var s = stamps;
            s.Clear();
            double sg = ox * 7 + oy * 13;
            trees.forEachTree(ox + EDGE, oy + EDGE, ox + SIZE - EDGE, oy + SIZE - EDGE, (tx, ty, tz, h, cr, sp) =>
            {
                if ((uint)sp >= (uint)WELL_SPECIES.Length || !WELL_SPECIES[sp] || h < MIN_H) return; // TS: an unknown species reads undefined and is skipped
                double dep = depthAt(tx, ty, tz);
                if (dep < 0.02) return;
                double r = Math.Min(REACH_MAX, Math.Max(REACH_MIN, REACH_K * cr));
                s.Add(tx); s.Add(ty); s.Add(r); s.Add(dep);
                sg += tx * 0.37 + ty * 0.73 + dep * 101 + r;
            });
            if (!moved && sg == sig) return false;
            sig = sg; x0 = ox; y0 = oy;
            Array.Clear(data, 0, data.Length);
            for (int k = 0; k < s.Count; k += 4) stamp(s[k] - ox, s[k + 1] - oy, s[k + 2], s[k + 3]);
            count = s.Count / 4;
            return true;
        }

        /// <summary>one well at window-local (lx, ly): (1 - (d / r)^2)^2 of `dep`, the deepest one kept where two overlap</summary>
        void stamp(double lx, double ly, double r, double dep)
        {
            var d = data;
            double v = dep / WELL_MAX * 255;
            int i0 = (int)Math.Max(0, Math.Floor((lx - r) / TEXEL)), i1 = (int)Math.Min(RES - 1, Math.Floor((lx + r) / TEXEL));
            int j0 = (int)Math.Max(0, Math.Floor((ly - r) / TEXEL)), j1 = (int)Math.Min(RES - 1, Math.Floor((ly + r) / TEXEL));
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
            {
                double dx = (i + 0.5) * TEXEL - lx, dy = (j + 0.5) * TEXEL - ly, q = 1 - (dx * dx + dy * dy) / (r * r);
                if (q <= 0) continue;
                double w = Math.Floor(v * q * q + 0.5);
                int k = j * RES + i;
                if (w > d[k]) d[k] = (byte)w;
            }
        }
    }
}
