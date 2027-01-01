using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>A time-trial course (sim/Courses.ts): a downhill polyline in pack coords with its checkpoints.</summary>
    public sealed class Course
    {
        public string id, name, difficulty;
        public double[][] points;
        /// <summary>cumulative length</summary>
        public double[] cum;
        public double length, drop;
        /// <summary>distances along the course</summary>
        public double[] checkpoints;
        public double[] start, finish;
        /// <summary>unit vector down the course at the start</summary>
        public double[] dir;
    }

    /// <summary>
    /// Time-trial courses built from the real piste routes (sim/Courses.ts), those people snowboard. OSM splits a run into several ways
    /// with the same name, so segments with one name are oriented downhill and chained top to bottom where one ends within JOIN m
    /// of the next start; the longest chain per name becomes the course, with checkpoints every CHECK_SPACING m. FEAT-232:
    /// the minimum length and drop scale with the resort, by the contract's <see cref="CourseRule"/> (MapPacker
    /// pack_report.py `course_thresholds` reads the same rule).
    /// Lengths are DetMath: CourseBoundaryTests holds the courses and nearestOnCourse to TS bit for bit.
    /// </summary>
    public static class Courses
    {
        const double JOIN = 25, CHECK_SPACING = 150;
        static readonly Regex NOT_SLUG = new Regex("[^a-z0-9]+");
        /// <summary>ends the id of a course whose name a cross-country, touring or sled trail has too: bests were saved under the
        /// plain id when the course ran on over that trail. No slug has two dashes in a row</summary>
        const string RiddenPart = "--run";

        /// <summary>[min length, min drop] in m for a resort whose biggest named run drops `maxDrop` m</summary>
        public static double[] courseThresholds(double maxDrop, CourseRule rule)
        {
            double drop = Math.Min(rule.MinDrop, Math.Max(rule.MinDropFloor, maxDrop / 2));
            return new[] { drop * (rule.MinLength / rule.MinDrop), drop };
        }

        public static List<Course> buildCourses(Features features, CourseRule rule)
        {
            var names = new List<string>(); // Map insertion order
            var unridden = new HashSet<string>();
            var byName = new Dictionary<string, (string difficulty, List<double[][]> segs)>();
            foreach (var r in features.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || r.Area || r.Points.Length < 2) continue;
                if (!r.Ridden) { unridden.Add(r.Name); continue; }
                var pts = r.Points.Select(p => new[] { p[0], p[1], p[2] }).ToArray();
                if (pts[0][2] < pts[pts.Length - 1][2]) Array.Reverse(pts); // downhill
                if (!byName.TryGetValue(r.Name, out var e)) { byName[r.Name] = e = (r.Difficulty, new List<double[][]>()); names.Add(r.Name); }
                e.segs.Add(pts);
            }
            var chains = new List<(string name, string difficulty, List<double[]> best, double bestLen, double drop)>();
            foreach (var name in names)
            {
                var (difficulty, segs) = byName[name];
                // try every segment as the head of a chain; keep the longest
                List<double[]> best = null; double bestLen = 0;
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
                            var sg = segs[i];
                            double d = DetMath.hypot(sg[0][0] - end[0], sg[0][1] - end[1]);
                            if (d < pd && sg[0][2] <= end[2] + 5) { pd = d; pick = i; }
                        }
                        if (pick < 0) break;
                        used.Add(pick);
                        chain.AddRange(segs[pick].Skip(1));
                    }
                    double len = polyLength(chain);
                    if (len > bestLen) { bestLen = len; best = chain; }
                }
                if (best == null) continue;
                chains.Add((name, difficulty, best, bestLen, best[0][2] - best[best.Count - 1][2]));
            }
            var th = courseThresholds(chains.Aggregate(0.0, (m, c) => Math.Max(m, c.drop)), rule);
            var courses = new List<Course>();
            foreach (var (name, difficulty, best, bestLen, drop) in chains)
            {
                if (bestLen < th[0] || drop < th[1]) continue;
                var cum = new double[best.Count];
                for (int i = 1; i < best.Count; i++)
                    cum[i] = cum[i - 1] + DetMath.hypot(best[i][0] - best[i - 1][0], best[i][1] - best[i - 1][1]);
                var checkpoints = new List<double>();
                for (double d = CHECK_SPACING; d < bestLen - 40; d += CHECK_SPACING) checkpoints.Add(d);
                double dx = best[1][0] - best[0][0], dy = best[1][1] - best[0][1], len = DetMath.hypot(dx, dy), dl = len > 0 ? len : 1;
                courses.Add(new Course
                {
                    id = NOT_SLUG.Replace(name.ToLowerInvariant(), "-") + (unridden.Contains(name) ? RiddenPart : ""),
                    name = name, difficulty = difficulty, points = best.ToArray(), cum = cum,
                    length = bestLen, drop = drop, checkpoints = checkpoints.ToArray(), start = best[0], finish = best[best.Count - 1], dir = new[] { dx / dl, dy / dl },
                });
            }
            return courses.OrderByDescending(c => c.drop).ToList(); // stable, as Array.prototype.sort
        }

        static double polyLength(List<double[]> p)
        {
            double l = 0;
            for (int i = 1; i < p.Count; i++) l += DetMath.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]);
            return l;
        }

        /// <summary>Point at distance d along the course.</summary>
        public static double[] pointAt(Course c, double d)
        {
            var cum = c.cum;
            int lo = 0, hi = cum.Length - 1;
            if (d <= 0) return c.points[0];
            if (d >= c.length) return c.points[hi];
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (cum[m] <= d) lo = m; else hi = m; }
            double t = (d - cum[lo]) / Math.Max(1e-6, cum[hi] - cum[lo]);
            double[] a = c.points[lo], b = c.points[hi];
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        }

        /// <summary>Distance from (x, y) to the course polyline, and how far along it the closest point is.</summary>
        public static (double dist, double along) nearestOnCourse(Course c, double x, double y)
        {
            double best = double.PositiveInfinity, along = 0;
            for (int i = 1; i < c.points.Length; i++)
            {
                double[] a = c.points[i - 1], b = c.points[i];
                double ex = b[0] - a[0], ey = b[1] - a[1];
                double e2 = ex * ex + ey * ey, l2 = e2 > 0 ? e2 : 1e-6;
                double t = Math.Max(0, Math.Min(1, ((x - a[0]) * ex + (y - a[1]) * ey) / l2));
                double px = a[0] + ex * t, py = a[1] + ey * t;
                double d = DetMath.hypot(x - px, y - py);
                if (d < best) { best = d; along = c.cum[i - 1] + Math.Sqrt(l2) * t; }
            }
            return (best, along);
        }
    }
}
