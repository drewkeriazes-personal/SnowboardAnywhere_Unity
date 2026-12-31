using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A named run as one line from the top down (pack metres), joined from the pieces the map draws it in. A piece says how hard
    /// and how groomed the run is along it.
    /// </summary>
    public sealed class RunLine
    {
        public string Name { get; }
        /// <summary>the highest line of its name: the run's own top</summary>
        public bool Highest { get; internal set; }
        public double Length => _along[_along.Length - 1];
        public double[] Top => _points[0];
        public double[] End => _points[_points.Length - 1];

        readonly double[][] _points;
        readonly double[] _along;
        /// <summary>the piece each point but the first ends a step of</summary>
        readonly RunFeature[] _pieces;
        readonly LineBox _box;

        internal RunLine(IReadOnlyList<RunPiece> pieces)
        {
            Name = pieces[0].Run.Name;
            var points = new List<double[]> { pieces[0].Points[0] };
            var from = new List<RunFeature> { pieces[0].Run };
            foreach (var p in pieces)
                foreach (var at in p.Points.Skip(1)) { points.Add(at); from.Add(p.Run); }
            _points = points.ToArray();
            _pieces = from.ToArray();
            _box = new LineBox(points);
            _along = new double[_points.Length];
            for (int i = 1; i < _along.Length; i++)
                _along[i] = _along[i - 1] + Geom2D.Length(_points[i][0] - _points[i - 1][0], _points[i][1] - _points[i - 1][1]);
        }

        /// <summary>could any of it be within `reach` metres of `other`? By the boxes round them</summary>
        public bool Near(RunLine other, double reach) => _box.Near(other._box, reach);

        /// <summary>the point `s` metres down it, held to its ends</summary>
        public (double x, double y) At(double s)
        {
            int i = Step(s);
            double[] a = _points[i - 1], b = _points[i];
            double t = Math.Max(0, Math.Min(1, (s - _along[i - 1]) / Math.Max(1e-6, _along[i] - _along[i - 1])));
            return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t);
        }

        public RunFeature PieceAt(double s) => _pieces[Step(s)];

        /// <summary>what it is joined from, from the top</summary>
        public IEnumerable<RunFeature> Pieces => _pieces.Distinct();

        int Step(double s)
        {
            int i = 1;
            while (i < _along.Length - 1 && _along[i] <= s) i++;
            return i;
        }

        /// <summary>the way it goes over the `next` metres from `s` (radians clockwise from north)</summary>
        public double Heading(double s, double next)
        {
            s = Math.Max(0, Math.Min(s, Length - 1));
            var (ax, ay) = At(s);
            var (bx, by) = At(s + next);
            return Math.Atan2(bx - ax, by - ay);
        }

        /// <summary>how far (x, y) is from it, and how far down it the nearest point is</summary>
        public (double away, double s) Nearest(double x, double y)
        {
            double best = double.PositiveInfinity, at = 0;
            for (int i = 1; i < _points.Length; i++)
            {
                double[] a = _points[i - 1], b = _points[i];
                double ex = b[0] - a[0], ey = b[1] - a[1], l2 = Math.Max(1e-6, ex * ex + ey * ey);
                double t = Math.Max(0, Math.Min(1, ((x - a[0]) * ex + (y - a[1]) * ey) / l2));
                double d = Geom2D.Length(a[0] + ex * t - x, a[1] + ey * t - y);
                if (d < best) { best = d; at = _along[i - 1] + Math.Sqrt(l2) * t; }
            }
            return (best, at);
        }
    }

    /// <summary>one drawn piece of a run, its points turned to go down</summary>
    sealed class RunPiece
    {
        public RunFeature Run;
        public double[][] Points;
        public double[] Top => Points[0];
        public double[] End => Points[Points.Length - 1];
    }

    /// <summary>why a named run has no line down; the first of these a run's pieces give is the run's</summary>
    public enum NoLine { Flat, NoHeights, Area, Other }

    /// <summary>every named run of a pack a rider goes down, a park's too, as <see cref="RunLine"/>s</summary>
    public static class RunLines
    {
        /// <summary>a piece goes on from one of its name that ends this near (m), as the time trial's courses and SLOW signs join
        /// them</summary>
        const double Join = 25;
        /// <summary>a line that drops less than this share of its length has no sure way down</summary>
        const double Flat = 0.01;

        public static List<RunLine> Of(Features features)
        {
            var lines = new List<RunLine>();
            foreach (var kin in features.Runs.Select(Piece).Where(p => p != null).GroupBy(p => p.Run.Name))
            {
                var pieces = kin.OrderByDescending(p => p.Top[2]).ToList();
                var mine = new List<RunLine>();
                // the lines' own tops first, then what is left of a ring
                foreach (var head in pieces.Where(p => !pieces.Any(o => o != p && Near(o.End, p.Top))).Concat(pieces).ToList())
                    if (pieces.Contains(head)) mine.Add(Chain(head, pieces));
                mine.OrderByDescending(l => l.Top[2]).First().Highest = true;
                lines.AddRange(mine);
            }
            return lines;
        }

        /// <summary>a named run a sign could be for: not a cross-country, touring or sled trail</summary>
        public static bool Signs(RunFeature r) => !string.IsNullOrWhiteSpace(r.Name) && !(r.PisteType is "nordic" or "skitour" or "sled");

        /// <summary>why a run gives no line down, null when it does. A bowl drawn as an area has an outline and no way down it: its
        /// arrow is the way in (<see cref="BowlWays"/>)</summary>
        public static NoLine? Why(RunFeature r)
        {
            if (r.Area) return NoLine.Area;
            if (r.Points == null || r.Points.Length < 2) return NoLine.Other;
            if (!HasHeights(r)) return NoLine.NoHeights;
            double length = 0;
            for (int i = 1; i < r.Points.Length; i++)
                length += Geom2D.Length(r.Points[i][0] - r.Points[i - 1][0], r.Points[i][1] - r.Points[i - 1][1]);
            return length < 1 ? NoLine.Other : Math.Abs(Drop(r)) < Flat * length ? NoLine.Flat : (NoLine?)null;
        }

        internal static bool HasHeights(RunFeature r) =>
            !r.Points.Any(p => p.Length < 3 || p.Any(v => double.IsNaN(v) || double.IsInfinity(v)));

        static double Drop(RunFeature r) => r.Points[0][2] - r.Points[r.Points.Length - 1][2];

        static RunPiece Piece(RunFeature r) => !Signs(r) || Why(r) != null ? null
            : new RunPiece { Run = r, Points = Drop(r) > 0 ? r.Points : r.Points.Reverse().ToArray() };

        /// <summary>the line that starts with `head`, its pieces taken out of `left`</summary>
        static RunLine Chain(RunPiece head, List<RunPiece> left)
        {
            var chain = new List<RunPiece>();
            for (var next = head; next != null;)
            {
                chain.Add(next);
                left.Remove(next);
                var end = next.End;
                next = left.Where(o => Near(o.Top, end)).OrderBy(o => Geom2D.Length(o.Top[0] - end[0], o.Top[1] - end[1])).FirstOrDefault();
            }
            return new RunLine(chain);
        }

        static bool Near(double[] a, double[] b) => Geom2D.Length(a[0] - b[0], a[1] - b[1]) < Join;
    }
}
