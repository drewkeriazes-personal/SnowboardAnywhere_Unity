using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Whether the hill stands between two points.</summary>
    public static class Sight
    {
        /// <summary>
        /// marched every 2 m: the line stays `over` m or more above the ground (less than 0: that far into it still counts as seen);
        /// ground that is not in hides nothing
        /// </summary>
        public static bool Clear(IGround ground, double x0, double y0, double z0, double x1, double y1, double z1, double over)
        {
            double n = Math.Max(1, Math.Ceiling(Geom2D.Length(x1 - x0, y1 - y0) / 2));
            for (int i = 1; i < n; i++)
            {
                double u = i / n, g = ground.groundHeight(x0 + (x1 - x0) * u, y0 + (y1 - y0) * u);
                if (!double.IsNaN(g) && g + over > z0 + (z1 - z0) * u) return false;
            }
            return true;
        }
    }
}
