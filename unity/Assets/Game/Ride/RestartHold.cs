using System;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// Restart needs a hold, so a stray tap next to E or W does not end the run. The hold adds up the frame's dt while the
    /// key is down, fires once when it reaches <see cref="Seconds"/> and fires again only after the key is let go. The ring
    /// shows how far it has got. Port of the restart hold in game/src/states/RidingState.ts.
    /// </summary>
    public sealed class RestartHold
    {
        /// <summary>how long restart is held (s)</summary>
        public const double Seconds = 0.6;
        /// <summary>the ring stays hidden for the first moment of a hold (s), so a tap does not flash it</summary>
        const double RingAfter = 0.05;

        double _held;
        bool _done;

        /// <summary>
        /// One riding frame with the key <paramref name="down"/> or not; true on the frame the hold reaches
        /// <see cref="Seconds"/>
        /// </summary>
        public bool Tick(double dt, bool down)
        {
            if (!down)
            {
                Reset();
                return false;
            }
            _held += dt;
            if (_held < Seconds || _done) return false;
            _done = true;
            return true;
        }

        /// <summary>How far the ring is filled, 0 to 1, or null while it is hidden</summary>
        public double? Fill => _held > RingAfter && !_done ? Math.Min(1, _held / Seconds) : (double?)null;

        /// <summary>The hold counts only while riding: a menu, the map or a replay over the ride starts it again</summary>
        public void Reset()
        {
            _held = 0;
            _done = false;
        }
    }
}
