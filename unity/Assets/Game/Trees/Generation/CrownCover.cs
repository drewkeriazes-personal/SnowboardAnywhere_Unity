using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The drawn crown cover round a point: every drawn tree's crown disc (pi times its drawn radius squared) within a
    /// radius, over the disc's ground. TS game/tools/compare.mjs measured it the same way from each cell's drawn radii; the
    /// forest check holds it against the lidar's canopy share (docs/dev/testing.md > Forest check).
    /// </summary>
    public static class CrownCover
    {
        /// <summary>the radii (m) the forest check reports, as TS compare.mjs did; the lidar reference has the first two</summary>
        public static readonly double[] Radii = { 250, 600, 1500 };

        /// <summary>
        /// The share of the disc of radius <paramref name="r"/> m round pack (x, y) under drawn crowns. A tree counts when
        /// its trunk is in the disc, and overlapping crowns count twice, as in TS.
        /// </summary>
        public static double Around(IEnumerable<TreeCell> cells, double x, double y, double r)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (!(r > 0) || double.IsInfinity(r)) throw new ArgumentOutOfRangeException(nameof(r), r, "a radius in metres, over 0");
            if (!IsFinite(x) || !IsFinite(y)) throw new ArgumentException($"no point at ({x}, {y})");
            const int k = PackReader.RecordFloats;
            double area = 0, r2 = r * r;
            foreach (var c in cells)
            {
                var d = c.Records;
                for (int i = 0, n = c.Count; i < n; i++)
                {
                    double dx = d[i * k] - x, dy = d[i * k + 1] - y;
                    if (dx * dx + dy * dy <= r2) area += Math.PI * c.Crown[i] * c.Crown[i];
                }
            }
            return area / (Math.PI * r2);
        }

        static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
