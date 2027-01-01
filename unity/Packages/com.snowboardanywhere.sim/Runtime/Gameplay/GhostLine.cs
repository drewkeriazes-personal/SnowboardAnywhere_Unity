using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Where a time trial ghost's trail lies at a moment of its run, fanning out as a cone off the tail of its board. Fire's
    /// and Ice's stay for the whole run; the glowing ones follow it for <see cref="Window"/> s. What it holds depends only
    /// on the ghost and the moment, however often it was shown on the way there.
    /// </summary>
    public sealed class GhostLine
    {
        /// <summary>how far back a glowing trail reaches (s of the ghost's run)</summary>
        public const double Window = 8;
        /// <summary>the age (s) at which a trail's cone reaches its full width</summary>
        public const double ConeAge = 0.6;
        /// <summary>the full widths of Fire's, Ice's and Heavenly's, and every trail's width at the board's tail (m)</summary>
        public const float BurnWidth = 3.6f, IceWidth = 2.4f, BlessedWidth = 1.4f, ConeTip = 0.3f;
        /// <summary>the widest half width any path has (m)</summary>
        public const double MaxHalfWidth = BurnWidth / 2;
        /// <summary>the most points of a glowing trail: a 10 Hz ghost over the window, the pose and room for faster old ghosts</summary>
        public const int MaxPoints = 128;
        /// <summary>a lasting path keeps the whole run, one point every PathStep m, at most PathPoints</summary>
        const int PathPoints = 4096;
        const double PathStep = 1.5;

        readonly double _width;
        readonly List<(double x, double y, double t)> _points = new List<(double, double, double)>(MaxPoints);
        readonly List<double> _half = new List<double>(MaxPoints);
        /// <summary>the ghost it was read from, and the next of its samples not yet read</summary>
        GhostSample[] _of;
        int _next;
        /// <summary>the last point is the ghost's pose, not a sample</summary>
        bool _posed;

        /// <summary><paramref name="glowWidth"/>: the full width (m) when the ability has no path of its own</summary>
        public GhostLine(GhostAbility ability, double glowWidth)
        {
            Lasting = ability == GhostAbility.Melt || ability == GhostAbility.Freeze;
            _width = ability == GhostAbility.Melt ? BurnWidth : ability == GhostAbility.Freeze ? IceWidth : glowWidth;
        }

        /// <summary>it stays for the whole run</summary>
        public bool Lasting { get; }
        /// <summary>its points (pack x, y and the ghost's time there)</summary>
        public IReadOnlyList<(double x, double y, double t)> Points => _points;
        /// <summary>its half width at each point (m)</summary>
        public IReadOnlyList<double> HalfWidths => _half;
        /// <summary>the run time it was last shown at (s)</summary>
        public double Time { get; private set; } = double.NaN;

        /// <summary>
        /// the trail of the ghost <paramref name="samples"/> at run time <paramref name="time"/>, ending at
        /// <paramref name="now"/>; true when it started over (another ghost, or back in time)
        /// </summary>
        public bool Show(GhostSample[] samples, double time, GhostSample now)
        {
            bool over = samples != _of || !(time >= Time);
            if (over) Clear();
            _of = samples;
            double shown = Time;
            Time = time;
            if (Lasting) Grow(now, shown);
            else Reread(now);
            return over;
        }

        public void Clear()
        {
            _points.Clear();
            _half.Clear();
            _of = null;
            _next = 0;
            _posed = false;
        }

        /// <summary>the last <see cref="Window"/> s of the run, read afresh</summary>
        void Reread(GhostSample now)
        {
            _points.Clear();
            _half.Clear();
            for (int i = FirstAfter(Time - Window); i < _of.Length; i++)
            {
                var s = _of[i];
                if (s.t >= now.t || _points.Count == MaxPoints - 1) break;
                Add(s);
            }
            // the pose's own time: a finished ghost stands at its last sample, and its trail fades out behind it
            if (now.t > Time - Window) Add(now);
        }

        /// <summary>
        /// the whole run so far, one point every <see cref="PathStep"/> m, reading only the samples the ghost passed since the
        /// last one, then the pose
        /// </summary>
        /// <param name="shown">the time it was shown at before this one (s)</param>
        void Grow(GhostSample now, double shown)
        {
            if (_posed) { _points.RemoveAt(_points.Count - 1); _half.RemoveAt(_half.Count - 1); }
            for (; _next < _of.Length; _next++)
            {
                var s = _of[_next];
                if (s.t >= now.t || _points.Count == PathPoints - 1) break;
                if (_points.Count > 0 && Away(_points[_points.Count - 1], s) < PathStep) continue;
                Add(s);
            }
            _posed = Add(now);
            // the cone's young end widens with age: back to the first point that had its full width when last shown, which
            // may be long ago (he stood still), so a new point at its full width says nothing about those before it
            for (int i = _points.Count - 1; i >= 0 && !(shown - _points[i].t >= ConeAge); i--)
                _half[i] = HalfWidth(Time - _points[i].t);
        }

        /// <summary>the first sample (they are in time order) later than <paramref name="cut"/> s</summary>
        int FirstAfter(double cut)
        {
            int lo = 0, hi = _of.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_of[mid].t <= cut) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        static double Away((double x, double y, double t) p, GhostSample s) =>
            Math.Sqrt((p.x - s.x) * (p.x - s.x) + (p.y - s.y) * (p.y - s.y));

        bool Add(GhostSample s)
        {
            if (double.IsNaN(s.x) || double.IsNaN(s.y) || double.IsInfinity(s.x) || double.IsInfinity(s.y)) return false;
            _points.Add((s.x, s.y, s.t));
            _half.Add(HalfWidth(Time - s.t));
            return true;
        }

        /// <summary>the half width (m) at a point <paramref name="age"/> s old</summary>
        double HalfWidth(double age)
        {
            double k = Math.Min(1, Math.Max(0, age / ConeAge));
            k = k * k * (3 - 2 * k);
            return (ConeTip + (_width - ConeTip) * k) / 2;
        }
    }
}
