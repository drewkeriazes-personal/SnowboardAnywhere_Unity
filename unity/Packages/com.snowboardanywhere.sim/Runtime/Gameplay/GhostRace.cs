using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>Who went past whom on the frame the distance gap changed side.</summary>
    public enum GhostPass { None, YouPassed, GhostPassed }

    /// <summary>Whether the time gap to the ghost is shrinking or growing.</summary>
    public enum GapTrend { Steady, Closing, Opening }

    /// <summary>
    /// The live race against the time trial's ghost: how far ahead along the course it is, the time between you at the
    /// rider's distance, its speed, the trend, and the frame one of you passes the other. Each sample is projected onto
    /// the course once per best. Positive gaps mean the rider is behind, as a split delta reads.
    /// </summary>
    public sealed class GhostRace
    {
        /// <summary>the distance gap must cross this far past zero (m) to count as a pass, so riding level never flickers</summary>
        public const double PassMargin = 1.5;
        /// <summary>the trend's smoothing time (s)</summary>
        const double TrendTime = 1;
        /// <summary>a gap changing slower than this (s per s) is steady</summary>
        const double TrendDeadband = 0.03;

        Best _best;
        Course _course;
        /// <summary>each sample's distance along the course, never less than the one before</summary>
        double[] _along = new double[0];
        int _side;
        double _lastGap = double.NaN, _rate;
        /// <summary>the rider's furthest distance along the course this run, held as the ghost's is</summary>
        double _riderAlong = double.NegativeInfinity;
        /// <summary>the run time last seen: a smaller one is a new run, even with no idle frame between</summary>
        double _lastTime = double.NegativeInfinity;

        /// <summary>a run is on against a ghost, and the numbers below are this frame's</summary>
        public bool Live { get; private set; }
        /// <summary>the ghost's distance along the course minus the rider's (m): positive while the ghost leads</summary>
        public double DistanceGap { get; private set; }
        /// <summary>the run's time minus the ghost's time at the rider's distance along the course (s): positive while behind</summary>
        public double TimeGap { get; private set; }
        /// <summary>the ghost's speed (m/s), 0 once it has finished</summary>
        public double GhostSpeed { get; private set; }
        /// <summary>the ghost is past its last sample, stood at the end of its run</summary>
        public bool GhostFinished { get; private set; }
        public GapTrend Trend { get; private set; }
        /// <summary>set on the one frame a pass happens</summary>
        public GhostPass Pass { get; private set; }

        /// <summary>once a frame after the trial's update</summary>
        public void Update(TimeTrial trial, double dt)
        {
            Pass = GhostPass.None;
            var best = trial.best;
            Live = trial.state == TrialState.running && trial.course != null && best != null && best.hasGhost;
            if (!Live) { Reset(); return; }
            if (trial.time < _lastTime) Reset();
            _lastTime = trial.time;
            if (best != _best || trial.course != _course) Project(best, trial.course);
            var s = best.samples;
            var last = s[s.Length - 1];
            GhostFinished = trial.time >= last.t;
            double speed = 0;
            double ghostAlong = GhostFinished ? _along[_along.Length - 1] : Interpolate(s, trial.time, out speed);
            if (trial.along > _riderAlong) _riderAlong = trial.along;
            double gap = ghostAlong - _riderAlong, timeGap = trial.time - TimeAt(_riderAlong);
            if (double.IsNaN(gap) || double.IsNaN(timeGap) || double.IsNaN(speed)) { Live = false; return; }
            GhostSpeed = speed;
            DistanceGap = gap;
            TimeGap = timeGap;
            UpdateTrend(dt);
            UpdatePass();
        }

        /// <summary>no run (the trial's world is off): not live until the next running frame</summary>
        public void Stop()
        {
            Live = false;
            Pass = GhostPass.None;
            Reset();
        }

        void Reset()
        {
            _side = 0;
            _lastGap = double.NaN;
            _rate = 0;
            _riderAlong = double.NegativeInfinity;
            _lastTime = double.NegativeInfinity;
            Trend = GapTrend.Steady;
            GhostFinished = false;
        }

        /// <summary>
        /// Each sample's distance along the course. A sample that projects behind the furthest so far (a hairpin's other
        /// leg) takes the line in time between the samples either side of the dip, so the ghost neither runs back nor stalls.
        /// </summary>
        void Project(Best best, Course course)
        {
            _best = best;
            _course = course;
            var s = best.samples;
            _along = new double[s.Length];
            double max = double.NegativeInfinity;
            int dipFrom = -1;
            for (int i = 0; i < s.Length; i++)
            {
                double a = Courses.nearestOnCourse(course, s[i].x, s[i].y).along;
                bool dip = double.IsNaN(a) || a < max;
                _along[i] = dip ? max : a;
                if (dip) { if (dipFrom < 0) dipFrom = i; continue; }
                if (dipFrom > 0) FillDip(s, dipFrom, i);
                dipFrom = -1;
                max = a;
            }
        }

        /// <summary>samples `from` to `to - 1` on the line in time from the sample before them to sample `to`</summary>
        void FillDip(GhostSample[] s, int from, int to)
        {
            GhostSample a = s[from - 1], b = s[to];
            double span = Math.Max(1e-6, b.t - a.t);
            for (int j = from; j < to; j++) _along[j] = _along[from - 1] + (_along[to] - _along[from - 1]) * (s[j].t - a.t) / span;
        }

        /// <summary>the ghost's distance along the course at run time `t`, and its speed between the samples round it</summary>
        double Interpolate(GhostSample[] s, double t, out double speed)
        {
            int lo = 0, hi = s.Length - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (s[m].t <= t) lo = m; else hi = m; }
            GhostSample a = s[lo], b = s[hi];
            double span = Math.Max(1e-6, b.t - a.t);
            double k = Math.Max(0, Math.Min(1, (t - a.t) / span));
            double dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
            speed = Math.Sqrt(dx * dx + dy * dy + dz * dz) / span;
            return _along[lo] + (_along[hi] - _along[lo]) * k;
        }

        /// <summary>the ghost's time when it first reached `along` (its last sample's time past its end)</summary>
        double TimeAt(double along)
        {
            var s = _best.samples;
            if (along <= _along[0]) return s[0].t;
            int n = _along.Length;
            if (along >= _along[n - 1]) return s[n - 1].t;
            int lo = 0, hi = n - 1;
            // the first sample at or past `along`: _along never falls, so this is a binary search
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (_along[m] < along) lo = m; else hi = m; }
            double a0 = _along[lo], a1 = _along[hi];
            double k = a1 > a0 ? (along - a0) / (a1 - a0) : 1;
            return s[lo].t + (s[hi].t - s[lo].t) * k;
        }

        void UpdateTrend(double dt)
        {
            if (!double.IsNaN(_lastGap) && dt > 0)
            {
                double rate = (TimeGap - _lastGap) / dt;
                _rate += (rate - _rate) * Math.Min(1, dt / TrendTime);
            }
            _lastGap = TimeGap;
            double growing = Math.Sign(TimeGap) * _rate;
            Trend = growing > TrendDeadband ? GapTrend.Opening : growing < -TrendDeadband ? GapTrend.Closing : GapTrend.Steady;
        }

        void UpdatePass()
        {
            int side = DistanceGap > PassMargin ? 1 : DistanceGap < -PassMargin ? -1 : 0;
            if (side == 0) return;
            if (_side != 0 && side != _side) Pass = side < 0 ? GhostPass.YouPassed : GhostPass.GhostPassed;
            _side = side;
        }
    }
}
