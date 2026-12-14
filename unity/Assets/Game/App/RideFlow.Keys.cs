using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The riding keys read from the devices into the frame's <see cref="RideKeys"/> (TS RidingState's keys).</summary>
    public sealed partial class RideFlow
    {
        /// <summary>this frame's keys; none on a frame with no ride controls (the menu)</summary>
        RideKeys ReadKeys()
        {
            var pad = Gamepad.current;
            var keys = Keyboard.current;
            var c = _controls;
            return new RideKeys
            {
                FrameCount = Time.frameCount,
                Start = Bindings.PausePressed(pad), // Options, or the PS button (TS PAUSE_BUTTONS)
                Escape = keys != null && keys.escapeKey.wasPressedThisFrame,
                Back = pad?.buttonEast.wasPressedThisFrame == true,
                // M, or D-pad right or a touchpad click on a pad (README), opens the map
                Map = c != null && c.MapPressed,
                Trial = c != null && c.TrialPressed,
                Boost = c != null && c.BoostPressed,
                Replay = c != null && c.ReplayPressed,
                Piste = c != null && c.PistePressed,
                Board = c != null && c.BoardPressed,
                Lift = c != null && c.LiftPressed,
                RestartHeld = c != null && c.RestartHeld,
                RewindHeld = c != null && c.RewindHeld,
            };
        }

        /// <summary>the map's key this frame (M, D-pad right, a touchpad click, or what Settings > Controls binds), for its close</summary>
        internal bool MapKeyPressed => _controls != null && _controls.MapPressed;
    }
}
