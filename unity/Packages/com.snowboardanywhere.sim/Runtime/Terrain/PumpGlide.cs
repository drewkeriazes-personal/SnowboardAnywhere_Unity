using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The pump along a line before anyone rides it, for the speeds a jump is built for and the HUD's gauge: the same shape and
    /// legs as <see cref="Pump"/>, over heights a metre apart. <see cref="Start"/> it, put the heights in, then go down it.
    /// </summary>
    internal sealed class PumpGlide
    {
        /// <summary>the furthest ahead a timed squat looks (m)</summary>
        const double Farthest = 8;
        const int Before = BodyShape.Behind, After = BodyShape.Ahead + 1 + (int)Farthest;
        /// <summary>the step along the line (m)</summary>
        const double Pace = 0.25;

        readonly BodyShape _shape = new BodyShape();
        double[] _heights = Array.Empty<double>();
        double _from, _auto, _timed, _squat;
        PumpLegs _legs, _ahead;

        /// <summary>how many heights the line needs, a few before it and past its end too; none when he does not pump</summary>
        public int Count { get; private set; }
        /// <summary>how far along the line height `i` is taken (m)</summary>
        public double Along(int i) => _from + i - Before;
        public double this[int i] { set => _heights[i] = value; }

        /// <summary>
        /// Readies a glide from `from` to `to` (m along the line) by a rider whose legs are as `legs`; `timed`: he squats and stands at
        /// the best moments too
        /// </summary>
        public void Start(double from, double to, PumpTune tune, bool timed = false, PumpLegs legs = default)
        {
            _from = from; _auto = tune.Auto; _timed = timed ? tune.Timed : 0; _squat = 0;
            _legs = legs; _ahead = default;
            Count = !(_auto > 0 || _timed > 0) ? 0 : Before + (int)Math.Ceiling(Math.Max(0, to - from)) + After;
            if (_heights.Length < Count) _heights = new double[Count];
        }

        /// <summary>`v2`, his squared speed over the map, with what he pumps over the `length` m from `s` in it</summary>
        public double Over(double v2, double s, double length)
        {
            if (Count == 0) return v2;
            int n = Math.Max(1, (int)Math.Ceiling(length / Pace));
            double step = length / n;
            for (int i = 0; i < n && v2 > 0; i++) v2 = Step(v2, s + i * step, step);
            return v2;
        }

        double Step(double v2, double s, double length)
        {
            double plan = Math.Sqrt(v2), dt = length / plan;
            bool down = false;
            if (_timed > 0)
            {
                Read(s + Math.Min(Farthest, PumpPilot.Early * plan));
                down = PumpPilot.Wants(ref _ahead, _shape.Curve, length, dt);
            }
            Read(s);
            double along = Math.Sqrt(1 + _shape.Slope * _shape.Slope), v = plan * along, was = _squat;
            _squat = Math.Clamp(was + (down ? dt : -dt) / Tuning.SquatIn, 0, 1);
            double moved = _legs.Ride(_shape.Next, v * dt, dt, Pump.Own(v, _squat), 0);
            double gain = Pump.Push(_shape.Curve, v, along) * (_auto * moved - _timed * (_squat - was)) / (v * v);
            double k = Math.Max(0, 1 + gain);
            return v2 * k * k;
        }

        void Read(double s)
        {
            double at = Math.Clamp(s - _from, 0, Count - BodyShape.Count - 1);
            int i = Math.Min((int)at, Count - BodyShape.Count - 1);
            for (int k = 0; k < BodyShape.Count; k++)
                _shape.Heights[k] = _heights[i + k] + (_heights[i + k + 1] - _heights[i + k]) * (at - i);
            _shape.Read();
        }
    }
}
