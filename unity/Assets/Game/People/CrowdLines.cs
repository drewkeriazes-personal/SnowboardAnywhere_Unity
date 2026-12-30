using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>a run's grade as the crowd reads it: who rides it and how many</summary>
    public enum Grade { Green, Blue, Black }

    /// <summary>A run as the crowd rides it: drawn downhill, with its grade and the distance along it (pack metres).</summary>
    public sealed class CrowdLine
    {
        readonly double[] _x, _y, _cum;

        public int Run { get; }
        public Grade Grade { get; }
        public double Length => _cum[_cum.Length - 1];

        public CrowdLine(int run, Grade grade, double[][] points)
        {
            Run = run;
            Grade = grade;
            int n = points.Length;
            // drawn uphill (its first point lower than its last): ridden the other way; no heights, as drawn
            bool flip = points[0].Length > 2 && points[n - 1].Length > 2 && points[0][2] < points[n - 1][2];
            _x = new double[n];
            _y = new double[n];
            _cum = new double[n];
            for (int i = 0; i < n; i++)
            {
                var p = points[flip ? n - 1 - i : i];
                _x[i] = p[0];
                _y[i] = p[1];
                if (i > 0) _cum[i] = _cum[i - 1] + Geom2D.Length(_x[i] - _x[i - 1], _y[i] - _y[i - 1]);
            }
        }

        /// <summary>the point <paramref name="s"/> metres along (clamped to the line) and the unit direction of travel there</summary>
        public void At(double s, out double x, out double y, out double tx, out double ty)
        {
            s = Math.Max(0, Math.Min(Length, s));
            int lo = 1, hi = _cum.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_cum[mid] < s) lo = mid + 1; else hi = mid;
            }
            double seg = _cum[lo] - _cum[lo - 1], u = seg > 0 ? (s - _cum[lo - 1]) / seg : 0;
            double ex = _x[lo] - _x[lo - 1], ey = _y[lo] - _y[lo - 1], el = Geom2D.Length(ex, ey);
            x = _x[lo - 1] + ex * u;
            y = _y[lo - 1] + ey * u;
            tx = el > 0 ? ex / el : 0;
            ty = el > 0 ? ey / el : 1;
        }

        /// <summary>
        /// as <see cref="At"/>, the direction read over <see cref="Crowd.BendM"/> either side so a drawn corner is a bend
        /// </summary>
        public void Bend(double s, out double x, out double y, out double tx, out double ty)
        {
            At(s, out x, out y, out tx, out ty);
            At(s - Crowd.BendM, out double bx, out double by, out _, out _);
            At(s + Crowd.BendM, out double fx, out double fy, out _, out _);
            double l = Geom2D.Length(fx - bx, fy - by);
            if (l > 1e-6) { tx = (fx - bx) / l; ty = (fy - by) / l; }
        }

        /// <summary>room for turns this wide or more is no limit (m)</summary>
        public const double Wide = 30;
        double[] _left, _right;
        /// <summary>
        /// how far down it somebody can stop, clear of the parks (NaN: not looked at yet), and whether a park is close to its end
        /// </summary>
        internal double Ends = double.NaN;
        internal bool Hemmed;

        /// <summary>something built is beside it somewhere, and a rider has to keep to it</summary>
        public bool Tight => _left != null;

        /// <summary>how far left and right of the line there is room, every <see cref="WayFinder.Step"/> m along it</summary>
        internal void Hold(double[] left, double[] right) { _left = left; _right = right; }

        /// <summary>`off` m right of the line at `s`, held to the room there</summary>
        public double Held(double s, double off)
        {
            return _left == null ? off : Math.Max(-Room(_left, s), Math.Min(Room(_right, s), off));
        }

        static double Room(double[] room, double s)
        {
            double at = Math.Max(0, Math.Min(room.Length - 1.001, s / WayFinder.Step));
            double r = room[(int)at] + (room[(int)at + 1] - room[(int)at]) * (at - (int)at);
            return r >= Wide ? double.PositiveInfinity : r;
        }

        /// <summary>
        /// how far ahead a rider at `s` going `v` aims (m): nearer where something stands close, so he keeps to the line and cuts no corner
        /// </summary>
        public double Ahead(double s, double v)
        {
            const double enough = 6, least = 0.45;
            double ahead = Crowd.AimM + Crowd.AimS * v;
            if (_left == null) return ahead;
            double room = Math.Min(Math.Min(Room(_left, s), Room(_right, s)), Math.Min(Room(_left, s + ahead), Room(_right, s + ahead)));
            return ahead * Math.Max(least, Math.Min(1, room / enough));
        }

        /// <summary>the distance along the line of its point nearest (x, y), and how far that point is</summary>
        public double Nearest(double x, double y, out double dist)
        {
            double best = double.PositiveInfinity, bestS = 0;
            for (int i = 1; i < _x.Length; i++)
            {
                double ex = _x[i] - _x[i - 1], ey = _y[i] - _y[i - 1], len2 = ex * ex + ey * ey;
                double u = len2 > 0 ? Math.Max(0, Math.Min(1, ((x - _x[i - 1]) * ex + (y - _y[i - 1]) * ey) / len2)) : 0;
                double d = Geom2D.Length(x - _x[i - 1] - ex * u, y - _y[i - 1] - ey * u);
                if (d < best) { best = d; bestS = _cum[i - 1] + u * (_cum[i] - _cum[i - 1]); }
            }
            dist = best;
            return bestS;
        }
    }

    /// <summary>a spot riders appear on: a line, how far along it, where, and how many riders it is worth</summary>
    public readonly struct CrowdSlot
    {
        public readonly CrowdLine Line;
        public readonly double S, X, Y, Weight;

        public CrowdSlot(CrowdLine line, double s, double x, double y, double weight)
        {
            Line = line; S = s; X = x; Y = y; Weight = weight;
        }
    }

    /// <summary>
    /// The pack's runs as crowd lines, and a slot every <see cref="SlotM"/> along each, weighted by how busy its grade is
    /// (riders per km); a green near a lift's bottom station is the base area, busier still. Lifts, areas and parks aside; a run a
    /// park is built on goes round it (<see cref="ParkDetour"/>).
    /// </summary>
    public sealed class CrowdLines
    {
        public const double SlotM = 25, MinLength = 100;
        /// <summary>
        /// riders per km of line by grade, and the base-area multiplier on a green within BaseR of a lift bottom (taste
        /// calls set on a ride: greens busy without crowding, a blue's riders in small groups, a black mostly empty)
        /// </summary>
        public const double GreenPerKm = 5.5, BluePerKm = 3, BlackPerKm = 0.3, BaseBoost = 4, BaseR = 250;
        const double CellM = 250;

        readonly List<CrowdLine> _lines = new List<CrowdLine>();
        readonly Dictionary<long, List<CrowdSlot>> _cells = new Dictionary<long, List<CrowdSlot>>();

        readonly Features _features;
        readonly ParkGround _parks;
        bool _made;

        public IReadOnlyList<CrowdLine> Lines { get { Make(); return _lines; } }

        /// <param name="parks">what is built in the parks, or null</param>
        public CrowdLines(Features features, ParkGround parks = null) { _features = features; _parks = parks; }

        /// <summary>once somebody asks: the way round a park takes a moment to find, and Other riders may be off</summary>
        void Make()
        {
            if (_made) return;
            _made = true;
            var (features, parks) = (_features, _parks);
            var bottoms = LiftBottoms(features);
            for (int ri = 0; ri < features.Runs.Count; ri++)
            {
                var run = features.Runs[ri];
                if (run.Area || run.Points == null || run.Points.Length < 2 || PeoplePlan.IsPark(run.Name)) continue;
                var line = new CrowdLine(ri, GradeOf(run.Difficulty), run.Points);
                if (line.Length < MinLength) continue;
                if (parks == null) Add(line, bottoms);
                else foreach (var clear in ParkDetour.Round(line, parks)) Add(clear, bottoms);
            }
        }

        void Add(CrowdLine line, List<double[]> bottoms)
        {
            _lines.Add(line);
            for (double s = SlotM / 2; s < line.Length; s += SlotM)
            {
                line.At(s, out double x, out double y, out _, out _);
                double perKm = PerKm(line.Grade);
                if (line.Grade == Grade.Green && Near(bottoms, x, y, BaseR)) perKm *= BaseBoost;
                var slot = new CrowdSlot(line, s, x, y, perKm * SlotM / 1000);
                long k = Key(x, y);
                if (!_cells.TryGetValue(k, out var list)) _cells[k] = list = new List<CrowdSlot>();
                list.Add(slot);
            }
        }

        /// <summary>novice and easy are green, advanced and up black; anything else (none, unknown) blue, as the piste colours</summary>
        public static Grade GradeOf(string difficulty)
        {
            switch (difficulty)
            {
                case "novice": case "easy": return Grade.Green;
                case "advanced": case "expert": case "extreme": case "freeride": return Grade.Black;
                default: return Grade.Blue;
            }
        }

        public static double PerKm(Grade g) => g == Grade.Green ? GreenPerKm : g == Grade.Black ? BlackPerKm : BluePerKm;

        /// <summary>every slot within <paramref name="r"/> of (x, y) into <paramref name="into"/> (cleared first)</summary>
        public void Near(double x, double y, double r, List<CrowdSlot> into)
        {
            Make();
            into.Clear();
            long c0 = Cell(x - r), c1 = Cell(x + r), r0 = Cell(y - r), r1 = Cell(y + r);
            for (long cy = r0; cy <= r1; cy++)
                for (long cx = c0; cx <= c1; cx++)
                {
                    if (!_cells.TryGetValue(Pack(cx, cy), out var list)) continue;
                    foreach (var s in list)
                        if (Geom2D.Length(s.X - x, s.Y - y) <= r) into.Add(s);
                }
        }

        /// <summary>how many riders are expected within r of (x, y): the slots' weights summed</summary>
        public double Expected(double x, double y, double r, List<CrowdSlot> scratch)
        {
            Near(x, y, r, scratch);
            double e = 0;
            foreach (var s in scratch) e += s.Weight;
            return e;
        }

        static List<double[]> LiftBottoms(Features f)
        {
            var output = new List<double[]>();
            foreach (var l in f.Lifts)
            {
                var s = l.Stations;
                if (s == null || s.Length < 2 || s[0].Length < 3) continue;
                output.Add(s[0][2] <= s[s.Length - 1][2] ? s[0] : s[s.Length - 1]);
            }
            return output;
        }

        static bool Near(List<double[]> pts, double x, double y, double r)
        {
            foreach (var p in pts) if (Geom2D.Length(p[0] - x, p[1] - y) < r) return true;
            return false;
        }

        static long Cell(double v) => (long)Math.Floor(v / CellM);
        static long Pack(long cx, long cy) => (cx << 32) ^ (cy & 0xffffffffL);
        static long Key(double x, double y) => Pack(Cell(x), Cell(y));
    }
}
