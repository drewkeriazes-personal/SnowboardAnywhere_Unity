using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// The rectangle a building's gable sits on, turned to its footprint's longest edge, with the ridge along the longer side:
    /// u runs along the ridge and v across it, in pack metres
    /// </summary>
    public readonly struct RoofBox
    {
        /// <summary>the tallest a gable stands over its eaves (m)</summary>
        const double MaxRise = 9;

        public readonly double U0, U1, V0, V1, Fill;
        readonly double _dx, _dy, _qx, _qy;

        public double Mid => (V0 + V1) / 2;
        public double Half => (V1 - V0) / 2;
        /// <summary>pack directions along the ridge and across it</summary>
        public (double x, double y) Along => (_dx, _dy);
        public (double x, double y) Across => (_qx, _qy);

        public double Rise(double pitch) => Math.Min(MaxRise, Half * pitch);
        public double[] At(double u, double v) => new[] { _dx * u + _qx * v, _dy * u + _qy * v };

        /// <param name="area">the footprint's own area (m2), for how much of the rectangle it fills</param>
        public RoofBox(IReadOnlyList<double[]> pts, double area)
        {
            int n = pts.Count;
            double best = 0, ax = 1, ay = 0;
            for (int i = 0; i < n; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % n];
                double l = Geom2D.Length(c[0] - a[0], c[1] - a[1]);
                if (l > best) { best = l; ax = (c[0] - a[0]) / l; ay = (c[1] - a[1]) / l; }
            }
            double px = -ay, py = ax;
            double a0 = double.PositiveInfinity, a1 = double.NegativeInfinity, p0 = double.PositiveInfinity, p1 = double.NegativeInfinity;
            foreach (var p in pts)
            {
                double u = p[0] * ax + p[1] * ay, v = p[0] * px + p[1] * py;
                a0 = Math.Min(a0, u); a1 = Math.Max(a1, u); p0 = Math.Min(p0, v); p1 = Math.Max(p1, v);
            }
            Fill = area / Math.Max(1e-6, (a1 - a0) * (p1 - p0));
            // the ridge along the long side, or the perpendicular with the frame kept right-handed (q = -a)
            (U0, U1, V0, V1, _dx, _dy, _qx, _qy) = a1 - a0 < p1 - p0 ? (p0, p1, -a1, -a0, px, py, -ax, -ay) : (a0, a1, p0, p1, ax, ay, px, py);
        }
    }
}
