using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The turn in progress: on-snow riding between two edge sign changes, reported through the rider's TurnEnded when
    /// the edge crosses to the other side. Air time is not counted; a crash, getting off the board or a reset drops the
    /// open turn unreported.
    /// </summary>
    internal sealed class TurnTracker
    {
        /// <summary>
        /// rad: under this the board is flat, on neither edge, so riding straight or easing off a turn and back onto the
        /// same edge is not a sign change
        /// </summary>
        const double SideEdge = 3 * Tuning.D2R;

        int _side;
        double _time, _gripped, _edgePeak, _distance, _powder, _moguls;

        /// <summary>One on-snow step of `dt` s at `speed` m/s, after the grip has decided whether the board skids.</summary>
        public void Step(Rider r, double dt, double speed, bool skidding)
        {
            int side = Math.Abs(r.Edge) < SideEdge ? 0 : Math.Sign(r.Edge);
            if (side != 0 && side != _side)
            {
                if (_side != 0) r.RaiseTurnEnded(Ended(r));
                Clear();
                _side = side;
            }
            _time += dt;
            if (!skidding) _gripped += dt;
            _edgePeak = Math.Max(_edgePeak, Math.Abs(r.Edge));
            _distance += speed * dt;
            _powder += r.Snow.powder * dt;
            _moguls = Math.Max(_moguls, r.Surface.Moguls);
        }

        /// <summary>The rider turned round: the same edge in the snow now has the other sign.</summary>
        public void TurnRound() => _side = -_side;

        /// <summary>Forget the open turn without reporting it.</summary>
        public void Drop()
        {
            Clear();
            _side = 0;
        }

        TurnEnded Ended(Rider r) => new TurnEnded(
            _time, _gripped / _time, _edgePeak / Tuning.D2R, _distance / _time, r.Switch, _powder / _time, _moguls);

        void Clear() => _time = _gripped = _edgePeak = _distance = _powder = _moguls = 0;
    }
}
