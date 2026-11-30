using System;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// FEAT-303 glade trim (TS world/trees/trim.ts) and FEAT-373 crown lean over a tree line (lineCanopy.ts): the per-tree
    /// numbers the near LODs' shader and the snow puffs read. The shader profiles themselves (TRIM_GLSL, LEAN_GLSL) and the
    /// puffs' inverse (trimReach, drawnRadius) are U-45's and U-47's; their constants are here.
    /// </summary>
    public static class TrimLean
    {
        // TS TRIM
        public const double H0 = 2.8, H1 = 4.2, PULL = 0.92, THIN = 0.9, BUSH = 0.5, BUSH_H = 5.0, BARE = 0.6, BARE_H = 1.5, BARE_T = 1.4;
        public const double HS_LO = 0.7, HS_HI = 1.35;
        public static readonly double[] F0 = { 0.45, 0.55 }, F1 = { 0.65, 0.75 };
        /// <summary>the stand's crown cover over which the trim fades in</summary>
        public const double StandOpen = 0.12, StandClosed = 0.3;

        // TS LEAN
        public const double HW_WIDE0 = 1.4, HW_WIDE1 = 1.9, STR_WIDE0 = 0.75, STR_WIDE1 = 0.95, WIDE_OPEN = 0.6, STR_LO = 0.1, STR_HI = 0.35;
        public const double D0 = 2.0, D1 = 3.2, OVER = 0.3, CROWN = 0.5, LEAN_MAX = 2.5, Y0 = 4.8, RISE = 3.0;

        static double Smooth(double e0, double e1, double v) => TreeLineIndex.Smooth(e0, e1, v);

        /// <summary>how closed the stand is for a crown cover 0..1 (0 open, 1 closed)</summary>
        public static double StandGate(double cover) => Smooth(StandOpen, StandClosed, cover);

        /// <summary>a tree's (t, bare, hs) from the glade level and the stand's closedness, into trim at o</summary>
        public static void TreeTrim(double level, double gate, double x, double y, float[] trim, int o)
        {
            double t0 = level * gate * (0.75 + 0.25 * TreeSpecies.Hash01(x, y, 29));
            int bare = t0 > 0.05 && TreeSpecies.Hash01(x, y, 31) < BARE ? 1 : 0;
            double hs = (HS_LO + (HS_HI - HS_LO) * TreeSpecies.Hash01(x, y, 37)) * (bare == 1 ? BARE_H : 1);
            trim[o] = (float)(bare == 1 ? Math.Min(1, t0 * BARE_T) : t0); trim[o + 1] = bare; trim[o + 2] = (float)hs;
        }

        /// <summary>
        /// Tree i at (x, y) with crown radius cr, if trimmed, against the nearest line: its lean (the direction to the line as
        /// a three.js xz angle, and the reach L m) into lean (made for n trees on the first tree that leans), returned.
        /// </summary>
        public static float[] LineCanopy(TreeLineIndex tl, double x, double y, double cr, float[] trim, int i, float[] lean, int n, double[] hit)
        {
            if (!tl.NearestLine(x, y, hit)) return lean;
            double d = hit[0], hw = hit[1], str = hit[2], ux = hit[3], uy = hit[4];
            double w = Smooth(STR_LO, STR_HI, str) * (1 - WIDE_OPEN * Smooth(HW_WIDE0, HW_WIDE1, hw) * Smooth(STR_WIDE0, STR_WIDE1, str)) * (1 - Smooth(D0, D1, d - hw));
            if (w <= 0 || trim[i * 3] <= 0) return lean;
            double L = w * Math.Min(LEAN_MAX, Math.Max(0, d + OVER - CROWN * cr));
            if (L < 0.05) return lean;
            lean ??= new float[n * 2];
            lean[i * 2] = (float)Math.Atan2(-uy, ux); lean[i * 2 + 1] = (float)L;
            return lean;
        }

        /// <summary>the height (m above the base) tree i (h m tall) starts to lean at: just under its trim line, at least Y0</summary>
        public static double LeanFrom(float[] trim, int i, double h) =>
            Math.Max(Y0, Math.Min(H1 * trim[i * 3 + 2], F1[(int)trim[i * 3 + 1]] * h) - 0.2);

        /// <summary>tree i's near-LOD aTrim into out at 4 e: (t + 2 bare, hs, the lean in the instance's frame with yaw yaw)</summary>
        public static void StageTrim(float[] trim, float[] lean, int i, double yaw, float[] outp, int e)
        {
            int o = i * 3, q = e * 4;
            double a = lean != null ? lean[i * 2] + yaw : 0, L = lean != null ? lean[i * 2 + 1] : 0;
            outp[q] = (float)(trim[o] + 2.0 * trim[o + 1]); outp[q + 1] = trim[o + 2];
            outp[q + 2] = (float)(L * Math.Cos(a)); outp[q + 3] = (float)(L * Math.Sin(a));
        }

        /// <summary>how far tree i's drawn crown can reach past its radius (m): the trim's fuller boughs and the lean</summary>
        public static double CrownGrow(float[] trim, float[] lean, int i, double cr) =>
            (trim[i * 3] > 0 ? cr * BUSH : 0) + (lean != null ? lean[i * 2 + 1] : 0);
    }
}
