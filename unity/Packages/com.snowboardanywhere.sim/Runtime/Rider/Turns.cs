using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A finished turn: the on-snow time between two edge sign changes. Duration in seconds; Carve the share of it not
    /// skidding (0..1); EdgePeak the highest edge angle in degrees; Speed the mean speed (m/s); Switch the stance it was
    /// ridden in; Powder the mean powder share under the board; Moguls the highest mogul amplitude under it (m).
    /// </summary>
    public readonly struct TurnEnd
    {
        public readonly double Duration, Carve, EdgePeak, Speed, Powder, Moguls;
        public readonly bool Switch;

        public TurnEnd(double duration, double carve, double edgePeak, double speed, bool @switch, double powder, double moguls)
        {
            Duration = duration; Carve = carve; EdgePeak = edgePeak; Speed = speed; Switch = @switch; Powder = powder; Moguls = moguls;
        }
    }

    /// <summary>
    /// Times the turn in progress, one on-snow step at a time, and raises it on the rider when the edge changes sign. Air
    /// time pauses a turn; a crash or leaving the board drops it unraised, since it never finished. Reads the rider only.
    /// </summary>
    sealed class Turns
    {
        double _sign, _time, _carved, _edgePeak, _distance, _powder, _moguls;
        bool _switch;

        public void Drop() => _sign = 0;

        /// <summary>Count one on-snow step of `dt` seconds, after the step has moved the rider.</summary>
        public void Step(Rider r, double dt)
        {
            if (r.Crashed > 0) return;
            double sign = Math.Sign(r.Edge);
            if (sign != 0 && sign != _sign)
            {
                if (_sign != 0 && _time > 0) r.RaiseTurnEnded(End());
                _sign = sign; _switch = r.Switch;
                _time = _carved = _edgePeak = _distance = _powder = _moguls = 0;
            }
            if (_sign == 0) return;
            _time += dt;
            if (!r.Skidding) _carved += dt;
            _edgePeak = Math.Max(_edgePeak, Math.Abs(r.Edge));
            _distance += Geom2D.Length(r.Vx, r.Vy) * dt;
            _powder += r.Snow.powder * dt;
            _moguls = Math.Max(_moguls, r.Surface.Moguls);
        }

        TurnEnd End()
            => new TurnEnd(_time, _carved / _time, _edgePeak * 180 / Math.PI, _distance / _time, _switch, _powder / _time, _moguls);
    }
}
