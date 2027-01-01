using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How the ghost's lasting path rides, under the player's board in a time trial: Fire's singed strip is wet bare
    /// ground (slow, and it scrapes like rock); Ice's strip is glazed (fast, little grip) between two banks of snow that
    /// build up behind it, solid ground the board rides up, so the path becomes a luge run. All of it follows from the
    /// ghost and <see cref="Steps"/>, so it rides the same at any frame rate and when a run is ridden again.
    /// </summary>
    public sealed class GhostPatch : ISnowPatch
    {
        /// <summary>wet bare ground: about 20 times groomed's base drag</summary>
        public static readonly SnowFeel Scorched = new SnowFeel(0.8, 1.4, 0.04, 0.85, 1.3, 0.05);
        /// <summary>glazed ice: a third of groomed's grip, almost no drag</summary>
        public static readonly SnowFeel Glazed = new SnowFeel(0.3, 0.02, 0, 1.0, 0.3, 0.003);
        /// <summary>
        /// Heavenly's trail: a little more grip and a push along the board's travel (a negative drag, m/s^2), strongest
        /// where the ghost just passed and gone where its trail has faded (<see cref="GhostLine.Window"/>)
        /// </summary>
        public static readonly SnowFeel Blessed = new SnowFeel(1.1, -1.8, 0, 1.0, 0.8, 0.02);
        /// <summary>the share of rock the singed strip reads as (the scrape sound and the rock grip)</summary>
        const double ScorchedRock = 0.6;
        /// <summary>a bank's crest height (m), its width from the path's edge outward (m), where its crest sits across that
        /// width, and the ghost's age (s) over which it builds from nothing</summary>
        public const double BankHeight = 0.5, BankWidth = 2.6, BankCrest = 0.5, BankFrom = 0.2, BankBuilt = 1.5;
        /// <summary>the segment grid's cell (m): wider than a half path plus a bank</summary>
        const double Cell = 8;

        readonly GhostLine _line;
        readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
        readonly List<int> _near = new List<int>();
        /// <summary>segments 1.._indexed are in the grid; the last segment (to the moving pose) is always checked</summary>
        int _indexed;
        int _laid = -1;

        /// <summary>the path of the ghost <paramref name="samples"/> (two or more), at the start of its run</summary>
        public GhostPatch(GhostAbility ability, GhostSample[] samples)
        {
            Ability = ability;
            Samples = samples;
            _line = new GhostLine(ability, GhostLine.BlessedWidth);
        }

        public GhostAbility Ability { get; }
        internal GhostSample[] Samples { get; }
        /// <summary>its clock: how many 1/120 s steps the run has gone</summary>
        public int Steps { get; set; }

        /// <summary>the path as it lies at <see cref="Steps"/>; false when there is none yet</summary>
        bool Lay()
        {
            if (_laid != Steps)
            {
                _laid = Steps;
                double time = Steps * Tuning.Step;
                if (_line.Show(Samples, time, GhostSample.At(Samples, time))) { _grid.Clear(); _indexed = 0; }
                if (_line.Lasting) Index();
            }
            return _line.Points.Count >= 2;
        }

        public void Apply(double x, double y, SnowState snow, SurfaceInfo surface)
        {
            if (!Lay()) return;
            Nearest(x, y, out double d, out double h, out double age);
            if (double.IsInfinity(d) || h <= 0) return;
            double k = Math.Clamp((d / h - 0.75) / 0.25, 0, 1);
            double w = 1 - k * k * (3 - 2 * k);
            if (Ability == GhostAbility.Boost)
            {
                Blessed.BlendInto(snow, w * Math.Max(0, 1 - age / GhostLine.Window));
                return;
            }
            if (Ability == GhostAbility.Melt)
            {
                Scorched.BlendInto(snow, w);
                surface.Rock = Math.Max(surface.Rock, ScorchedRock * w);
            }
            else Glazed.BlendInto(snow, w);
        }

        public double Bank(double x, double y)
        {
            if (Ability != GhostAbility.Freeze || !Lay()) return 0;
            // The height must have no step: a step is a wall the board climbs in one frame (the normal's finite difference
            // reads a cliff) and then leaves as a kicker. Each segment's own bank, as built so far, is continuous, and so is
            // their highest; but a segment's rounded end lies inside its neighbours' path, where its bank would be a bump
            // in the run. So that highest is capped by a full bank on the distance out of the whole path, which is 0 inside
            // it. Taking the age at the nearest edge instead would step where two legs of different ages meet.
            double outOf = double.PositiveInfinity, built = 0;
            foreach (int i in Near(x, y))
            {
                Segment(i, x, y, out double d, out double h, out double age);
                outOf = Math.Min(outOf, d - h);
                built = Math.Max(built, Profile(d - h, age));
            }
            return double.IsInfinity(outOf) ? 0 : Math.Min(built, Profile(outOf, BankBuilt));
        }

        /// <summary>a bank's height <paramref name="out"/> m outside the path's edge, built for <paramref name="age"/> s</summary>
        public static double Profile(double @out, double age)
        {
            double s = @out / BankWidth;
            if (s <= 0 || s >= 1) return 0;
            double grown = Smooth((age - BankFrom) / (BankBuilt - BankFrom));
            double shape = s < BankCrest ? Smooth(s / BankCrest) : 1 - Smooth((s - BankCrest) / (1 - BankCrest));
            return BankHeight * grown * shape;
        }

        static double Smooth(double k)
        {
            k = Math.Clamp(k, 0, 1);
            return k * k * (3 - 2 * k);
        }

        /// <summary>the distance to the path's centre line, its half width and its age there, at the nearest segment</summary>
        void Nearest(double x, double y, out double dist, out double half, out double age)
        {
            dist = double.PositiveInfinity; half = 0; age = 0;
            foreach (int i in Near(x, y))
            {
                Segment(i, x, y, out double d, out double h, out double a);
                if (d < dist) { dist = d; half = h; age = a; }
            }
        }

        /// <summary>the segments that can reach (x, y): the grid's cell, then the ones not yet in the grid</summary>
        List<int> Near(double x, double y)
        {
            _near.Clear();
            int n = _line.Points.Count;
            // a glowing trail drops its old points, so its indices move: it is short, read it all
            int from = 1;
            if (_line.Lasting)
            {
                if (_grid.TryGetValue(Key(Math.Floor(x / Cell), Math.Floor(y / Cell)), out var list)) _near.AddRange(list);
                from = _indexed + 1;
            }
            for (int i = from; i < n; i++) _near.Add(i);
            return _near;
        }

        /// <summary>segment <paramref name="i"/> (points i - 1 to i): the distance from (x, y) to it, and the path's half
        /// width and age there</summary>
        void Segment(int i, double x, double y, out double dist, out double halfWidth, out double age)
        {
            var pts = _line.Points;
            var half = _line.HalfWidths;
            var a = pts[i - 1]; var b = pts[i];
            double dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
            double t = len2 > 1e-9 ? Math.Clamp(((x - a.x) * dx + (y - a.y) * dy) / len2, 0, 1) : 0;
            double cx = a.x + dx * t - x, cy = a.y + dy * t - y;
            dist = Math.Sqrt(cx * cx + cy * cy);
            halfWidth = half[i - 1] + (half[i] - half[i - 1]) * t;
            age = _line.Time - (a.t + (b.t - a.t) * t);
        }

        /// <summary>the grid follows the path: a settled segment goes in once</summary>
        void Index()
        {
            int n = _line.Points.Count;
            var pts = _line.Points;
            // every segment but the last, whose end is the moving pose
            for (int i = _indexed + 1; i <= n - 2; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double r = GhostLine.MaxHalfWidth + BankWidth;
                int x0 = (int)Math.Floor((Math.Min(a.x, b.x) - r) / Cell), x1 = (int)Math.Floor((Math.Max(a.x, b.x) + r) / Cell);
                int y0 = (int)Math.Floor((Math.Min(a.y, b.y) - r) / Cell), y1 = (int)Math.Floor((Math.Max(a.y, b.y) + r) / Cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cy = y0; cy <= y1; cy++)
                    {
                        long key = Key(cx, cy);
                        if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<int>();
                        list.Add(i);
                    }
                _indexed = i;
            }
        }

        static long Key(double cx, double cy) => ((long)cx << 32) ^ (uint)(int)cy;
    }
}
