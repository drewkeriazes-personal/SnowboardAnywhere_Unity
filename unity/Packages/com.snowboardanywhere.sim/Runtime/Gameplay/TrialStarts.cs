using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A time trial's start line: crossing it down the course within <see cref="TrialStarts.HalfWidth"/> of its middle
    /// starts the clock on <see cref="Course"/>.
    /// </summary>
    public sealed class StartLine
    {
        public Course Course { get; }
        /// <summary>metres along the course</summary>
        public double Along { get; }
        /// <summary>the line's middle, pack metres</summary>
        public double X { get; }
        public double Y { get; }
        /// <summary>unit vector down the course at the line; the line runs across it</summary>
        public double DirX { get; }
        public double DirY { get; }

        public StartLine(Course course, double along)
        {
            Course = course;
            Along = along;
            var p = Courses.pointAt(course, along);
            double[] a = Courses.pointAt(course, Math.Max(0, along - TrialStarts.DirSpan));
            double[] b = Courses.pointAt(course, Math.Min(course.length, along + TrialStarts.DirSpan));
            double dx = b[0] - a[0], dy = b[1] - a[1], l = Geom2D.Length(dx, dy);
            if (l == 0) { dx = course.dir[0]; dy = course.dir[1]; l = 1; }
            X = p[0]; Y = p[1]; DirX = dx / l; DirY = dy / l;
        }

        /// <summary>
        /// Did the move from (x0, y0) to (x1, y1) cross the line downhill within its half-width? `offset` is how far
        /// from its middle (m, absolute).
        /// </summary>
        public bool Crossed(double x0, double y0, double x1, double y1, out double offset)
        {
            offset = double.PositiveInfinity;
            double s0 = (x0 - X) * DirX + (y0 - Y) * DirY, s1 = (x1 - X) * DirX + (y1 - Y) * DirY;
            if (!(s0 < 0 && s1 >= 0)) return false;
            double k = s0 / (s0 - s1);
            double cx = x0 + (x1 - x0) * k - X, cy = y0 + (y1 - y0) * k - Y;
            offset = Math.Abs(cx * -DirY + cy * DirX);
            return offset <= TrialStarts.HalfWidth;
        }

        /// <summary>Is (x, y) above the line on its course, within the off-course limit?</summary>
        public bool Above(double x, double y)
        {
            var n = Courses.nearestOnCourse(Course, x, y);
            return n.along < Along && n.dist < TimeTrial.OFF_COURSE;
        }
    }

    /// <summary>Courses whose starts share one place: one sign at (X, Y), and a start line per course.</summary>
    public sealed class StartGroup
    {
        public double X { get; internal set; }
        public double Y { get; internal set; }
        /// <summary>the first course's direction at its start: the shared sign faces up it</summary>
        public double[] Dir { get; internal set; }
        public List<Course> Courses { get; } = new List<Course>();
        public List<StartLine> Lines { get; } = new List<StartLine>();
        public bool Shared => Courses.Count > 1;
    }

    /// <summary>
    /// Where the time trial starts stand. Starts within <see cref="Cluster"/> m share a place and fork: each course's line
    /// is where its route has left the others by two line half-widths, so the sub-gates never overlap.
    /// </summary>
    public static class TrialStarts
    {
        /// <summary>starts this close (m) share a place and its sign</summary>
        public const double Cluster = 30;
        /// <summary>a lone course's line (m along): just past the 14 m arming circle, so a rider arms before crossing</summary>
        public const double LineAt = 15;
        /// <summary>a crossing counts this far either side of the line's middle (m); the sign's poles stand at 4</summary>
        public const double HalfWidth = 10;
        /// <summary>a shared start's lines go no further down than this (m along)</summary>
        public const double ForkMax = 120;
        /// <summary>the line's direction is the course's from this far either side (m), so a kink doesn't skew it</summary>
        internal const double DirSpan = 5;

        /// <summary>the start places of `courses`, in the order their first course comes</summary>
        public static List<StartGroup> Group(IEnumerable<Course> courses)
        {
            var groups = new List<StartGroup>();
            foreach (var c in courses)
            {
                var hit = groups.FirstOrDefault(g => Geom2D.Length(g.X - c.start[0], g.Y - c.start[1]) < Cluster);
                if (hit == null)
                {
                    groups.Add(new StartGroup { X = c.start[0], Y = c.start[1], Dir = new[] { c.dir[0], c.dir[1] }, Courses = { c } });
                    continue;
                }
                hit.Courses.Add(c);
                int m = hit.Courses.Count;
                hit.X = (hit.X * (m - 1) + c.start[0]) / m;
                hit.Y = (hit.Y * (m - 1) + c.start[1]) / m;
            }
            foreach (var g in groups)
                foreach (var c in g.Courses) g.Lines.Add(new StartLine(c, LineAlong(c, g.Courses)));
            return groups;
        }

        /// <summary>how far down `c` its line stands among the courses sharing its start</summary>
        public static double LineAlong(Course c, IReadOnlyCollection<Course> shared)
        {
            double end = Math.Max(0, c.length - 1);
            for (double d = LineAt; d < ForkMax; d++)
            {
                if (d >= end) return end;
                var p = Courses.pointAt(c, d);
                if (shared.All(o => o == c || Courses.nearestOnCourse(o, p[0], p[1]).dist >= 2 * HalfWidth)) return d;
            }
            return Math.Min(ForkMax, end);
        }
    }
}
