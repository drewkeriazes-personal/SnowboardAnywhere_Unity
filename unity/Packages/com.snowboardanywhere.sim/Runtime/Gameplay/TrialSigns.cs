using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    public enum SignKind { Start, Finish }

    /// <summary>One time trial sign: a banner across the course at (X, Y), facing up it, listing its courses.</summary>
    public sealed class TrialSign
    {
        public SignKind Kind { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        /// <summary>unit vector down the course; the banner runs across it</summary>
        public double DirX { get; set; }
        public double DirY { get; set; }
        public List<Course> Courses { get; } = new List<Course>();
        /// <summary>the banner's width between the poles (m): a one-course sign is narrower</summary>
        public double Width => Courses.Count == 1 ? 8 : 9;

        /// <summary>the banner's ends (pack metres): across the facing, 0.3 m wider than the poles</summary>
        (double ax, double ay, double bx, double by) Banner()
        {
            double h = (Width + 0.3) / 2;
            return (X - DirY * h, Y + DirX * h, X + DirY * h, Y - DirX * h);
        }

        /// <summary>the gap between this banner and `other`'s on the ground (m), 0 where they cross</summary>
        public double Gap(TrialSign other)
        {
            var p = Banner(); var q = other.Banner();
            static double Side(double ox, double oy, double ax, double ay, double bx, double by) =>
                (ax - ox) * (by - oy) - (ay - oy) * (bx - ox);
            if (Math.Sign(Side(p.ax, p.ay, p.bx, p.by, q.ax, q.ay)) != Math.Sign(Side(p.ax, p.ay, p.bx, p.by, q.bx, q.by))
                && Math.Sign(Side(q.ax, q.ay, q.bx, q.by, p.ax, p.ay)) != Math.Sign(Side(q.ax, q.ay, q.bx, q.by, p.bx, p.by))) return 0;
            return Math.Min(
                Math.Min(Geom2D.SegDist(p.ax, p.ay, q.ax, q.ay, q.bx, q.by), Geom2D.SegDist(p.bx, p.by, q.ax, q.ay, q.bx, q.by)),
                Math.Min(Geom2D.SegDist(q.ax, q.ay, p.ax, p.ay, p.bx, p.by), Geom2D.SegDist(q.bx, q.by, p.ax, p.ay, p.bx, p.by)));
        }
    }

    /// <summary>Signs that stand and go together (a start's listing sign and its sub-gates, or one finish).</summary>
    public sealed class SignPlace
    {
        public SignKind Kind { get; set; }
        /// <summary>where the nearest places are measured from (pack metres)</summary>
        public double X { get; set; }
        public double Y { get; set; }
        public List<TrialSign> Signs { get; } = new List<TrialSign>();
    }

    /// <summary>
    /// Where the time trial signs stand: each start at its line (a shared start's listing sign at the arming spot, a
    /// sub-gate per course at its line, <see cref="TrialStarts"/>), and finishes within <see cref="FinishMerge"/> m of
    /// each other on one sign, so nearby finishes never stack. Finishing is still within 25 m of each course's own end.
    /// </summary>
    public static class TrialSigns
    {
        public const double FinishMerge = 120;
        /// <summary>signs keep this far apart (m); a finish sign steps back up its course to clear a start, at most FinishShift</summary>
        public const double MinGap = 1, FinishShift = 20;

        public static List<SignPlace> Layout(IReadOnlyList<Course> courses)
        {
            var places = new List<SignPlace>();
            foreach (var g in TrialStarts.Group(courses))
            {
                var place = new SignPlace { Kind = SignKind.Start, X = g.X, Y = g.Y };
                if (g.Shared) place.Signs.Add(Sign(SignKind.Start, g.X, g.Y, g.Dir[0], g.Dir[1], g.Courses));
                foreach (var l in g.Lines) place.Signs.Add(Sign(SignKind.Start, l.X, l.Y, l.DirX, l.DirY, new[] { l.Course }));
                places.Add(place);
            }
            var finishes = new List<TrialSign>();
            foreach (var c in courses)
            {
                var hit = finishes.FirstOrDefault(f => Geom2D.Length(f.X - c.finish[0], f.Y - c.finish[1]) < FinishMerge);
                if (hit == null)
                {
                    var (dx, dy) = EndDir(c);
                    finishes.Add(Sign(SignKind.Finish, c.finish[0], c.finish[1], dx, dy, new[] { c }));
                    continue;
                }
                hit.Courses.Add(c);
                int m = hit.Courses.Count;
                hit.X = (hit.X * (m - 1) + c.finish[0]) / m;
                hit.Y = (hit.Y * (m - 1) + c.finish[1]) / m;
            }
            var startSigns = places.SelectMany(p => p.Signs).ToList();
            foreach (var f in finishes) ClearOf(f, startSigns);
            foreach (var f in finishes) places.Add(new SignPlace { Kind = SignKind.Finish, X = f.X, Y = f.Y, Signs = { f } });
            return places;
        }

        /// <summary>
        /// A course that carries on as another finishes where that one starts: its finish sign steps back up the course,
        /// still inside the 25 m finish, until no start sign is within MinGap.
        /// </summary>
        static void ClearOf(TrialSign f, List<TrialSign> starts)
        {
            double x = f.X, y = f.Y;
            for (double back = 0; back <= FinishShift; back++)
            {
                f.X = x - f.DirX * back; f.Y = y - f.DirY * back;
                if (starts.All(s => s.Gap(f) >= MinGap)) return;
            }
            f.X = x; f.Y = y;
        }

        static TrialSign Sign(SignKind kind, double x, double y, double dx, double dy, IEnumerable<Course> courses)
        {
            var s = new TrialSign { Kind = kind, X = x, Y = y, DirX = dx, DirY = dy };
            s.Courses.AddRange(courses);
            return s;
        }

        /// <summary>the course's direction over its last segment</summary>
        static (double, double) EndDir(Course c)
        {
            int n = c.points.Length;
            double fx = c.points[n - 1][0] - c.points[n - 2][0], fy = c.points[n - 1][1] - c.points[n - 2][1];
            double fl = Geom2D.Length(fx, fy);
            if (fl == 0) fl = 1;
            return (fx / fl, fy / fl);
        }
    }
}
