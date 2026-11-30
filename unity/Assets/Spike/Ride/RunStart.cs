using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// A named run's start the way the TS time trial finds it (sim/Courses.ts buildCourses, modes/TimeTrialMode.ts): the
    /// run's segments in features.json oriented downhill, chained top to bottom where one ends within 25 m of the next's
    /// start (and no more than 5 m above it), the longest chain kept; the rider drops in 6 m back up the first leg from its first point,
    /// facing down its first leg. The time trial's length and drop thresholds are left out (one run, by name).
    /// </summary>
    public sealed class RunStart
    {
        const double JOIN = 25, BACK = 6;

        /// <summary>the chained downhill polyline, pack metres (x, y, z)</summary>
        public readonly List<double[]> points;
        public readonly double x, y, heading;
        public readonly bool groomed;

        RunStart(List<double[]> points, bool groomed)
        {
            this.points = points; this.groomed = groomed;
            double dx = points[1][0] - points[0][0], dy = points[1][1] - points[0][1], dl = Math.Sqrt(dx * dx + dy * dy);
            if (dl == 0) dl = 1;
            x = points[0][0] - dx / dl * BACK; y = points[0][1] - dy / dl * BACK;
            heading = Math.Atan2(dx / dl, dy / dl);
        }

        /// <summary>null when the pack has no run of that name</summary>
        public static RunStart Find(Features f, string name)
        {
            var segs = new List<List<double[]>>();
            bool groomed = false;
            foreach (var r in f.Runs)
            {
                if (r.Name != name || r.Area || r.Points == null || r.Points.Length < 2) continue;
                var pts = new List<double[]>(r.Points);
                if (pts[0][2] < pts[pts.Count - 1][2]) pts.Reverse();
                segs.Add(pts);
                groomed |= r.Groomed;
            }
            List<double[]> best = null;
            double bestLen = 0;
            for (int h = 0; h < segs.Count; h++)
            {
                var used = new HashSet<int> { h };
                var chain = new List<double[]>(segs[h]);
                for (;;)
                {
                    var end = chain[chain.Count - 1];
                    int pick = -1; double pd = JOIN;
                    for (int i = 0; i < segs.Count; i++)
                    {
                        if (used.Contains(i)) continue;
                        double d = Hypot(segs[i][0][0] - end[0], segs[i][0][1] - end[1]);
                        if (d < pd && segs[i][0][2] <= end[2] + 5) { pd = d; pick = i; }
                    }
                    if (pick < 0) break;
                    used.Add(pick);
                    chain.AddRange(segs[pick].GetRange(1, segs[pick].Count - 1));
                }
                double len = 0;
                for (int i = 1; i < chain.Count; i++) len += Hypot(chain[i][0] - chain[i - 1][0], chain[i][1] - chain[i - 1][1]);
                if (len > bestLen) { bestLen = len; best = chain; }
            }
            return best == null ? null : new RunStart(best, groomed);
        }

        /// <summary>horizontal distance from (px, py) to the run's polyline, and the index of the segment it is nearest</summary>
        public double DistanceTo(double px, double py, out int seg)
        {
            double bd = double.PositiveInfinity; seg = 0;
            for (int i = 1; i < points.Count; i++)
            {
                double ax = points[i - 1][0], ay = points[i - 1][1], bx = points[i][0] - ax, by = points[i][1] - ay;
                double t = Math.Max(0, Math.Min(1, ((px - ax) * bx + (py - ay) * by) / (bx * bx + by * by)));
                double d = Hypot(px - ax - t * bx, py - ay - t * by);
                if (d < bd) { bd = d; seg = i; }
            }
            return bd;
        }

        static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);
    }
}
