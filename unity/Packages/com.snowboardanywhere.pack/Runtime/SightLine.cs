using System;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// Whether the pack's far ground hides a point from an eye, for the labels drawn over the 3D view (the horizon's
    /// peaks and towns, the mountain view's marks), and whether nearer ground hides a sign. Port of sightClear in game/src/ui/Labels.ts.
    /// </summary>
    public static class SightLine
    {
        /// <summary>ground this far (m) over the sight line blocks it, so a label on a summit is not hidden by itself</summary>
        const double Margin = 15;

        /// <summary>
        /// True when no far-set ground (the mid set without one) stands more than 15 m over the line from the eye
        /// (cx, cy, cz) to (x, y, z), in pack metres. Sampled every 1.5 km, 6 to 40 samples; a sample with no data is
        /// skipped, and a pack with neither set sees everything.
        /// </summary>
        public static bool Clear(PackReader pack, double cx, double cy, double cz, double x, double y, double z)
        {
            var far = pack.Far ?? pack.Mid;
            return far == null || Clear(far.Sample, cx, cy, cz, x, y, z);
        }

        /// <summary>the same on any height sampler (NaN: no data)</summary>
        public static bool Clear(Func<double, double, double> height, double cx, double cy, double cz, double x, double y, double z)
        {
            double dx = x - cx, dy = y - cy, d = Math.Sqrt(dx * dx + dy * dy);
            return Clear(height, cx, cy, cz, x, y, z, Margin, d / Math.Min(40, Math.Max(6, Math.Floor(d / 1500))));
        }

        /// <summary>the same for something near: a sample every `step` m, blocked by ground `margin` m over the line</summary>
        public static bool Clear(Func<double, double, double> height, double cx, double cy, double cz, double x, double y, double z,
            double margin, double step)
        {
            double dx = x - cx, dy = y - cy;
            int n = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) / step);
            for (int i = 1; i < n; i++)
            {
                double t = (double)i / n, h = height(cx + dx * t, cy + dy * t);
                if (h > cz + (z - cz) * t + margin) return false; // a NaN sample (no data) never blocks
            }
            return true;
        }
    }
}
