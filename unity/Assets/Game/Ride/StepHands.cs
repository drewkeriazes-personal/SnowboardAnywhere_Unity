using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// What the hands did since the last frame, given out a sim step at a time: a frame's real time is shared evenly over its
    /// steps, each step takes the hands as they were by its end, and the last takes them as they are now. Engine-free:
    /// <see cref="RideControls"/> tells it what the Input System saw and when.
    /// </summary>
    public sealed class StepHands
    {
        /// <summary>
        /// frames that go this long (s) with no step are a hold, not riding: what was pressed in them is stale. One long frame
        /// is a hitch.
        /// </summary>
        const double Stale = Sim.RideSteps.CatchUp;

        readonly List<(double at, RideSnapshot hands)> _seen = new List<(double, RideSnapshot)>();
        RideSnapshot _taken, _now;
        double _from, _to;
        int _next, _frame = int.MinValue;
        bool _waiting;

        /// <summary>the ride did not read the hands last frame (a menu, a replay): what is pressed now is not for it</summary>
        public bool Away(int frame) => frame < _frame || frame > (long)_frame + 1;

        /// <summary>the hands changed at `at` (s)</summary>
        public void Changed(double at, in RideSnapshot hands) => _seen.Add((at, hands));

        /// <summary>a frame of the ride reads the hands at `now` (s)</summary>
        public void Frame(int frame, double now, in RideSnapshot hands)
        {
            if (Away(frame) || _waiting && _to - _from > Stale)
            {
                Forget();
                _taken = hands;
                _from = now;
            }
            _frame = frame;
            _to = now;
            _now = hands;
            _waiting = true;
        }

        /// <summary>
        /// The hands for the step that ends `share` (0..1) of the way through the frame. A button pressed and let go inside one
        /// step is down for that step, so no tap is lost; `press` is the travel that counts as down.
        /// </summary>
        public RideSnapshot Step(double share, float press)
        {
            RideSnapshot before = _taken, peak = default;
            double until = _from + (_to - _from) * share;
            for (; _next < _seen.Count && (share >= 1 || _seen[_next].at <= until); _next++)
            {
                _taken = _seen[_next].hands;
                peak = RideSnapshot.Most(peak, _taken);
            }
            if (share >= 1)
            {
                _taken = _now;
                _from = _to;
                _waiting = false;
                Forget();
            }
            return RideSnapshot.Tapped(before, peak, _taken, press);
        }

        void Forget()
        {
            _seen.Clear();
            _next = 0;
        }
    }
}
