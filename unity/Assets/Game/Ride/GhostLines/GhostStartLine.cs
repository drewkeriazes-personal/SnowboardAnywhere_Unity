using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The line the menu's generated riders take: the pack's start run from the start on down, a point every 4 m, at
    /// most 1.5 km. Port of startLine in TS game/tools/auto_attract.mjs.
    /// </summary>
    public static class GhostStartLine
    {
        public const double Step = 4, MaxLength = 1500;

        /// <summary>
        /// the run named <paramref name="run"/> (not an area, two points or more) that passes nearest (x, y), drawn
        /// downhill, from its vertex nearest the start; null when there is none
        /// </summary>
        public static List<(double X, double Y)> Of(Features features, double x, double y, string run)
        {
            if (string.IsNullOrEmpty(run)) return null;
            double[][] best = null;
            double bestD = double.PositiveInfinity;
            foreach (var r in features.Runs)
            {
                if (r.Name != run || r.Area || r.Points == null || r.Points.Length < 2) continue;
                double d = double.PositiveInfinity;
                for (int i = 1; i < r.Points.Length; i++)
                    d = Math.Min(d, Geom2D.SegDist(x, y, r.Points[i - 1][0], r.Points[i - 1][1], r.Points[i][0], r.Points[i][1]));
                if (d < bestD) { bestD = d; best = r.Points; }
            }
            if (best == null) return null;
            var pts = (double[][])best.Clone();
            if (pts[0][2] < pts[pts.Length - 1][2]) Array.Reverse(pts);

            int i0 = 0;
            double near = double.PositiveInfinity;
            for (int i = 0; i < pts.Length; i++)
            {
                double d = Geom2D.Length(pts[i][0] - x, pts[i][1] - y);
                if (d < near) { near = d; i0 = i; }
            }
            var line = new List<(double X, double Y)> { (x, y) };
            double carry = 0;
            for (int i = i0; i < pts.Length - 1 && carry < MaxLength; i++)
            {
                double ax = i == i0 ? x : pts[i][0], ay = i == i0 ? y : pts[i][1], bx = pts[i + 1][0], by = pts[i + 1][1];
                double l = Geom2D.Length(bx - ax, by - ay);
                for (double s = Step; s <= l; s += Step) line.Add((ax + (bx - ax) * s / l, ay + (by - ay) * s / l));
                carry += l;
            }
            return line;
        }
    }
}
