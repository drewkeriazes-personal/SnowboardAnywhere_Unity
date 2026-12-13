using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The riding keys that act on the ride itself (TS RidingState): the restart hold and the strap.</summary>
    public sealed partial class RideFlow
    {
        readonly RestartHold _restartHold = new RestartHold();
        /// <summary>the last frame reached the riding keys, so a hold carries on (TS RidingState.exit resets it)</summary>
        bool _restartCounting;

        /// <summary>
        /// R held for <see cref="RestartHold.Seconds"/> restarts the run, once per hold, with the ring filling meanwhile.
        /// <paramref name="holding"/>: the last frame counted too; else the hold starts again. True on the frame it fires.
        /// </summary>
        bool RestartFrame(float dt, bool holding)
        {
            if (!holding) _restartHold.Reset();
            _restartCounting = true;
            bool fired = _restartHold.Tick(dt, _controls.RestartHeld);
            _hud.restartRing.Update(_restartHold.Fill);
            if (fired) Restart();
            return fired;
        }

        /// <summary>B or L3 anywhere, E away from lifts: strap in or out; an unstrap stops a trial run (TS modes.interrupt)</summary>
        void StrapKeys()
        {
            if (_lifts.Strap(_controls.BoardPressed, _controls.LiftPressed, _controls.BoostPressed, OutrunRunning)) Interrupt("Unstrapped");
        }

        /// <summary>the map's key this frame (M, D-pad right, a touchpad click, or what Settings > Controls binds), for its close</summary>
        internal bool MapKeyPressed => _controls != null && _controls.MapPressed;
    }
}
