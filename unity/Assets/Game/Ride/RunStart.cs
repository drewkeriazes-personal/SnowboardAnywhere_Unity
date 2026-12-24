using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>the run's name</summary>
        public string Name { get; }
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

        RunStart(string name, List<double[]> points, bool groomed)
        {
            Name = name; Points = points; Groomed = groomed;
            double dx = points[1][0] - points[0][0], dy = points[1][1] - points[0][1], dl = Geom2D.Length(dx, dy);
            if (dl == 0) dl = 1;
            X = points[0][0] - dx / dl * Back; Y = points[0][1] - dy / dl * Back;
            Heading = Math.Atan2(dx / dl, dy / dl);
            Length = PathLength(points);
        }

        /// <summary>
        /// the named runs that come inside <paramref name="bounds"/>, each cut to its longest stretch there (see
        /// <see cref="Inside"/>), the longest first
        /// </summary>
        public static List<RunStart> LongestFirst(Features f, Box bounds, double inset)
        {
            var runs = new List<RunStart>();
            var seen = new HashSet<string>();
            foreach (var r in f.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || !seen.Add(r.Name)) continue;
                var run = Find(f, r.Name)?.Inside(bounds, inset);
                if (run != null) runs.Add(run);
            }
            return runs.OrderByDescending(r => r.Length).ToList();
        }

        /// <summary>
        /// The run cut to its longest stretch at least <paramref name="inset"/> m inside <paramref name="bounds"/> (the pack's
        /// resort area, where its 1 m terrain is), ended where the line crosses that edge; its drop-in moves to the stretch's
        /// top. Null when no stretch of the line is inside. A run's line can reach well past the bounds: every synth run starts
        /// 376 m south of them, over the 16 m set the map does not show.
        /// </summary>
        public RunStart Inside(Box bounds, double inset)
        {
            bool In(double[] p) =>
                p[0] >= bounds.MinX + inset && p[0] <= bounds.MaxX - inset && p[1] >= bounds.MinY + inset && p[1] <= bounds.MaxY - inset;
            List<double[]> best = null, cur = null;
            double bestLen = 0;
            void Keep()
            {
                double len = PathLength(cur);
                if (cur.Count >= 2 && len > bestLen) { best = cur; bestLen = len; }
                cur = null;
            }
            for (int i = 0; i < Points.Count; i++)
            {
                if (In(Points[i]))
                {
                    if (cur == null) cur = i > 0 ? new List<double[]> { Edge(Points[i], Points[i - 1], In) } : new List<double[]>();
                    cur.Add(Points[i]);
                }
                else if (cur != null)
                {
                    cur.Add(Edge(Points[i - 1], Points[i], In));
                    Keep();
                }
            }
            if (cur != null) Keep();
            return best == null ? null : new RunStart(Name, best, Groomed);
        }

        /// <summary>the point where the leg from <paramref name="inside"/> to <paramref name="outside"/> leaves, within 1 mm</summary>
        static double[] Edge(double[] inside, double[] outside, Func<double[], bool> isIn)
        {
            double lo = 0, hi = 1;
            double[] At(double t) => new[]
            {
                inside[0] + (outside[0] - inside[0]) * t,
                inside[1] + (outside[1] - inside[1]) * t,
                inside[2] + (outside[2] - inside[2]) * t,
            };
            while ((hi - lo) * Geom2D.Length(outside[0] - inside[0], outside[1] - inside[1]) > 1e-3)
            {
                double mid = (lo + hi) / 2;
                if (isIn(At(mid))) lo = mid; else hi = mid;
            }
            return At(lo);
        }

        static double PathLength(IReadOnlyList<double[]> p)
        {
            double len = 0;
            for (int i = 1; i < p.Count; i++) len += Geom2D.Length(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]);
            return len;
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
                double len = PathLength(chain);
                if (len > bestLen) { bestLen = len; best = chain; }
            }
            return best == null ? null : new RunStart(name, best, groomed);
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
