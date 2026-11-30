using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// FEAT-020 / BUG-035: rock and talus where snow cannot stay, unioned with the imagery mask (TS
    /// game/src/terrain/exposure.ts). The terrain writes these weights to its vertices and the shader thresholds them
    /// against noise (RockCover); the rider reads the same weights through <see cref="ExposureSampler"/>, so rock drawn on
    /// a steep face or a scoured ridge rides as rock.
    /// </summary>
    public static class Exposure
    {
        /// <summary>the shortest distance the ridge test compares a point's height over, m</summary>
        public const double RIDGE_D = 12;

        /// <summary>three.js MathUtils.smoothstep (x first)</summary>
        static double smoothstep(double x, double min, double max)
        {
            if (x <= min) return 0;
            if (x >= max) return 1;
            x = (x - min) / (max - min);
            return x * x * (3 - 2 * x);
        }

        /// <summary>Math.log2, exact on powers of two as V8's is (.NET Standard 2.1 has no Math.Log2)</summary>
        static double log2(double v)
        {
            double r = Math.Round(Math.Log(v, 2));
            return Math.Pow(2, r) == v ? r : Math.Log(v, 2);
        }

        /// <summary>
        /// Rock and scree vertex weights at a point into o[0], o[1] (scree already cut by rock). `h` the base height there,
        /// `nxp, nyp` the unnormalised normal from central differences `res` apart, `res` the chunk's vertex spacing,
        /// `fo` the forest weight (no ridge scour under trees), `rock, scree` the mask's weights.
        /// </summary>
        public static double[] exposure(DemGround g, double x, double y, double h, double nxp, double nyp, double res, double fo, double rock, double scree, double[] o)
        {
            double resB = Math.Max(res, DemGround.MOGUL_MAX_RES * 2); // auxiliary samples without the mogul bumps
            double slope = Math.Acos(1 / Js.hypot(nxp, nyp, 1));
            double steepLo = 0.68 - 0.022 * log2(Math.Max(1, res));
            double steep = smoothstep(slope, steepLo, steepLo + 0.2);
            double d = Math.Max(RIDGE_D, res);
            double relief = h - 0.25 * (g.height(x + d, y, resB) + g.height(x - d, y, resB) + g.height(x, y + d, resB) + g.height(x, y - d, resB));
            double scour = smoothstep(relief / d, 0.06, 0.2) * smoothstep(h, 3250, 3550) * (1 - fo);
            rock = Math.Max(rock, Math.Max(steep, scour * 0.8));
            if (res <= 8 && slope > 0.2)
            {
                double du = 15, gl = Js.hypot(nxp, nyp);
                double up = g.height(x - (nxp / gl) * du, y - (nyp / gl) * du, resB);
                double talus = smoothstep((up - h) / du, 0.95, 1.4) * (1 - steep);
                scree = Math.Max(scree, talus * 0.9);
            }
            o[0] = rock; o[1] = scree * (1 - rock);
            return o;
        }

        /// <summary>vertex spacing of the finest chunk the terrain draws at a point: 1 m inside the fine set, else mid, else far</summary>
        public static double finestChunkRes(DemGround g, double x, double y)
        {
            var p = g.pack;
            if (p.Fine != null && p.Fine.Contains(x, y)) return p.Fine.Meta.Res;
            if (p.Mid != null && p.Mid.Contains(x, y)) return p.Mid.Meta.Res / 2;
            return (p.Far != null ? p.Far.Meta.Res : 128) / 2;
        }
    }

    /// <summary>
    /// The rock and scree weights the terrain shows at a point near the rider (BUG-035), as the GPU gets them: the chunk
    /// build's weights at the corners of the finest chunk's grid cell round the point, interpolated over the same triangle
    /// (each cell split along its (i, j) to (i + 1, j + 1) diagonal). Caches one cell. TS ExposureSampler.
    /// </summary>
    public sealed class ExposureSampler
    {
        readonly DemGround g;
        readonly double ox, oy;
        double kRes = double.NaN, kI, kJ; // the cached cell (NaN: none)
        readonly double[] vr = new double[4], vs = new double[4], m = new double[4], ex = new double[2];

        public ExposureSampler(DemGround g)
        {
            this.g = g;
            // the corner of the chunk quadtree's root: every chunk's vertices sit at it plus whole multiples of its spacing
            var t = g.pack.Meta;
            var root = t.Far ?? t.Mid ?? t.Fine;
            ox = root.MinX; oy = root.MinY;
        }

        /// <summary>rock and scree into o[0], o[1]</summary>
        public double[] at(double x, double y, double[] o)
        {
            double res = Exposure.finestChunkRes(g, x, y);
            double fi = (x - ox) / res, fj = (y - oy) / res, i0 = Math.Floor(fi), j0 = Math.Floor(fj), tx = fi - i0, ty = fj - j0;
            if (res != kRes || i0 != kI || j0 != kJ)
            {
                bool whole = true;
                for (int c = 0; c < 4; c++)
                    if (!vertex(ox + (i0 + (c & 1)) * res, oy + (j0 + (c >> 1)) * res, res, c)) whole = false;
                kRes = whole ? res : double.NaN; kI = i0; kJ = j0; // a vertex still waiting for its tiles: recompute next time
            }
            if (tx >= ty)
            {
                o[0] = vr[0] * (1 - tx) + vr[1] * (tx - ty) + vr[3] * ty;
                o[1] = vs[0] * (1 - tx) + vs[1] * (tx - ty) + vs[3] * ty;
            }
            else
            {
                o[0] = vr[0] * (1 - ty) + vr[2] * (ty - tx) + vr[3] * tx;
                o[1] = vs[0] * (1 - ty) + vs[2] * (ty - tx) + vs[3] * tx;
            }
            return o;
        }

        /// <summary>one vertex's weights into slot c, as the chunk build makes them; false if its heights or mask are not in yet</summary>
        bool vertex(double x, double y, double res, int c)
        {
            var mask = g.pack.Mask;
            bool ok = true;
            if (mask != null && res <= 8) { mask.SampleBilinear(x, y, m); ok = mask.Has(x, y); } else m[0] = m[1] = m[2] = m[3] = 0;
            double h = g.height(x, y, res, false);
            double nxp = -(g.height(x + res, y, res, false) - g.height(x - res, y, res, false)) / (2 * res);
            double nyp = -(g.height(x, y + res, res, false) - g.height(x, y - res, res, false)) / (2 * res);
            if (double.IsNaN(h + nxp + nyp)) { vr[c] = m[0]; vs[c] = m[1] * (1 - m[0]); return false; }
            Exposure.exposure(g, x, y, h, nxp, nyp, res, m[3], m[0], m[1], ex);
            vr[c] = ex[0]; vs[c] = ex[1];
            return ok;
        }
    }
}
