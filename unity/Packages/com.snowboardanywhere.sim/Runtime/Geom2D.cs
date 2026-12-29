using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The easing and 2D geometry helpers the sim and the game share, in double precision so a fix lands once.
    /// </summary>
    public static class Geom2D
    {
        /// <summary>
        /// three.js MathUtils.smoothstep: 0 at lo, 1 at hi, Hermite between (lo &gt; hi runs it backwards, as GLSL's
        /// does). Equal edges are a step at lo rather than NaN. Not Mathf.SmoothStep, which eases between its first two
        /// arguments instead.
        /// </summary>
        public static double SmoothStep(double x, double lo, double hi)
        {
            if (lo == hi) return x < lo ? 0 : 1;
            double t = Math.Min(1, Math.Max(0, (x - lo) / (hi - lo)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>
        /// -1, 0 or 1 like Math.Sign, but NaN gives 0 where Math.Sign throws: a NaN in rider state must not throw every
        /// frame. DetMath.sign instead where the NaN must carry through as in TS.
        /// </summary>
        public static int Sign(double x) => x > 0 ? 1 : x < 0 ? -1 : 0;

        /// <summary>length of the vector (x, y); DetMath.hypot instead where a result must match TS bit for bit</summary>
        public static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

        /// <summary>length of the vector (x, y, z)</summary>
        public static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        /// <summary>
        /// distance from (px, py) to the segment a-b; a zero-length segment is the point a. DetMath, as people placement
        /// compares it with a clearance and must keep TS's seeded spots.
        /// </summary>
        public static double SegDist(double px, double py, double ax, double ay, double bx, double by)
        {
            double ex = bx - ax, ey = by - ay, l2 = ex * ex + ey * ey;
            double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * ex + (py - ay) * ey) / l2)) : 0;
            return DetMath.hypot(px - ax - ex * t, py - ay - ey * t);
        }

        /// <summary>
        /// the point halfway along a line by its length in plan, with the coordinates its points have (x, y, and a height
        /// where they carry one); the first point when the line has no length
        /// </summary>
        public static double[] Halfway(double[][] line)
        {
            double total = 0;
            for (int i = 1; i < line.Length; i++) total += Length(line[i][0] - line[i - 1][0], line[i][1] - line[i - 1][1]);
            double left = total / 2;
            for (int i = 1; i < line.Length; i++)
            {
                double[] a = line[i - 1], b = line[i];
                double leg = Length(b[0] - a[0], b[1] - a[1]);
                if (leg >= left && leg > 0)
                {
                    var at = new double[Math.Min(a.Length, b.Length)];
                    for (int k = 0; k < at.Length; k++) at[k] = a[k] + (b[k] - a[k]) * (left / leg);
                    return at;
                }
                left -= leg;
            }
            return line[0];
        }

        /// <summary>
        /// even-odd test of (x, y) against a ring of [x, y] points (closed implicitly). A point exactly on the ring is
        /// half-open: on an axis-aligned box, the low-x and low-y edges count as inside and the high ones as outside.
        /// </summary>
        public static bool PointInPolygon(double[][] pts, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                double xi = pts[i][0], yi = pts[i][1], xj = pts[j][0], yj = pts[j][1];
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }
    }
}
