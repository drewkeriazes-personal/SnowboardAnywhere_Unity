using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// A named run's start the way the TS time trial finds it (sim/Courses.ts buildCourses, modes/TimeTrialMode.ts): the
    /// run's segments in features.json oriented downhill, chained top to bottom where one ends within 25 m of the next's
    /// start (and no more than 5 m above it), the longest chain kept; the rider drops in 6 m back up the first leg from its
    /// first point, facing down that leg. The time trial's length and drop thresholds are left out (one run, by name).
    /// </summary>
    public sealed class RunStart
    {
        const double Join = 25, Back = 6;

        /// <summary>the chained downhill polyline, pack metres (x, y, z)</summary>
        public IReadOnlyList<double[]> Points { get; }
        /// <summary>where the rider drops in (pack metres) and its heading (radians, clockwise from north)</summary>
        public double X { get; }
        public double Y { get; }
        public double Heading { get; }
        /// <summary>the run is groomed: the snow under the rider until the first step reads the mask</summary>
        public bool Groomed { get; }
        /// <summary>the chain's horizontal length, metres</summary>
        public double Length { get; }

        RunStart(List<double[]> points, bool groomed)
        {
            Points = points; Groomed = groomed;
            double dx = points[1][0] - points[0][0], dy = points[1][1] - points[0][1], dl = Geom2D.Length(dx, dy);
            if (dl == 0) dl = 1;
            X = points[0][0] - dx / dl * Back; Y = points[0][1] - dy / dl * Back;
            Heading = Math.Atan2(dx / dl, dy / dl);
            for (int i = 1; i < points.Count; i++)
                Length += Geom2D.Length(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]);
        }

        /// <summary>the named run whose downhill chain is longest, or null when the pack has no named run</summary>
        public static RunStart Longest(Features f)
        {
            RunStart best = null;
            var seen = new HashSet<string>();
            foreach (var r in f.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || !seen.Add(r.Name)) continue;
                var run = Find(f, r.Name);
                if (run != null && (best == null || run.Length > best.Length)) best = run;
            }
            return best;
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
                    int pick = -1; double pd = Join;
                    for (int i = 0; i < segs.Count; i++)
                    {
                        if (used.Contains(i)) continue;
                        double d = Geom2D.Length(segs[i][0][0] - end[0], segs[i][0][1] - end[1]);
                        if (d < pd && segs[i][0][2] <= end[2] + 5) { pd = d; pick = i; }
                    }
                    if (pick < 0) break;
                    used.Add(pick);
                    chain.AddRange(segs[pick].GetRange(1, segs[pick].Count - 1));
                }
                double len = 0;
                for (int i = 1; i < chain.Count; i++) len += Geom2D.Length(chain[i][0] - chain[i - 1][0], chain[i][1] - chain[i - 1][1]);
                if (len > bestLen) { bestLen = len; best = chain; }
            }
            return best == null ? null : new RunStart(best, groomed);
        }

        /// <summary>horizontal distance from (px, py) to the run's polyline, and the index of the segment it is nearest</summary>
        public double DistanceTo(double px, double py, out int seg)
        {
            double bd = double.PositiveInfinity; seg = 0;
            for (int i = 1; i < Points.Count; i++)
            {
                double ax = Points[i - 1][0], ay = Points[i - 1][1], bx = Points[i][0] - ax, by = Points[i][1] - ay;
                double t = Math.Max(0, Math.Min(1, ((px - ax) * bx + (py - ay) * by) / (bx * bx + by * by)));
                double d = Geom2D.Length(px - ax - t * bx, py - ay - t * by);
                if (d < bd) { bd = d; seg = i; }
            }
            return bd;
        }
    }
}
