using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The ride's replay viewer and practice rewind branches (TS ReplayState, RewindState): when they open, close and land.</summary>
    public sealed partial class RideFlow
    {
        /// <summary>K, Create or the pause menu's Replay: the viewer opens and the trial run stops (TS modes.interrupt)</summary>
        public void OpenReplay()
        {
            Interrupt("Replay");
            _replays.OpenViewer();
        }

        public void CloseReplay()
        {
            _replays.CloseViewer();
            _unpausedFrame = Time.frameCount; // the Esc that closed it does not pause
        }

        /// <summary>the viewer's frame: closed by Esc (or Options), K while it may open, or Circle; else its keys</summary>
        void ViewerKeys(bool esc, Gamepad pad, float dt)
        {
            if (esc || (_controls.ReplayPressed && _replays.Blocked(OutrunRunning) == null) || pad?.buttonEast.wasPressedThisFrame == true)
            {
                CloseReplay();
                HudFrame(dt);
                return;
            }
            ReplayFrame(dt, ReplayFlow.ReadKeys(Keyboard.current, pad));
        }

        /// <summary>while the rewind is held; Esc lands where it got to, then pauses; letting go lands and rides on</summary>
        void RewindKeys(bool esc, float dt)
        {
            if (esc || !_replays.RewindWanted(_controls.RewindHeld, OutrunRunning))
            {
                LandRewind();
                if (esc) OpenPause();
                return;
            }
            RewindFrame(dt);
        }

        /// <summary>one replay viewer frame with these keys (the play mode tests call it), then the frozen world and the HUD</summary>
        public void ReplayFrame(float dt, in ReplayKeys keys)
        {
            _replays.ViewerFrame(dt, keys);
            Frozen(dt);
            HudFrame(dt);
        }

        /// <summary>one frame of the rewind held (the play mode tests call it)</summary>
        public void RewindFrame(float dt)
        {
            if (!_replays.Rewinding) _replays.StartRewind();
            _replays.RewindFrame(dt);
            Frozen(dt);
            HudFrame(dt);
        }

        /// <summary>the rewind let go: back on the snow at a recorded moment, the trial run stopped (TS rewindTo)</summary>
        public void LandRewind()
        {
            if (_replays.Land()) Interrupt("Rewound");
        }

        /// <summary>the sim's rider back under a replayed pose, once the camera has read it (App.LateUpdate)</summary>
        public void AfterCamera()
        {
            if (Replaying) _replays.Restore();
        }

        /// <summary>
        /// the rest of a frame under the recording (TS RideFrame's `recording` drive, modes frozen): no run stats, the
        /// trial's cancels and gates but not its clock, the yeti's chase ended, the pad not riding, the people kept round
        /// </summary>
        void Frozen(double dt)
        {
            var rider = Session.Rider;
            _scene.FovBoost = 0;
            FeedPad(dt, false);
            if (TrialsOn) _trialMode.Frame(Session, dt, false, frozen: true);
            _yeti.Frame(rider, dt, OutrunRunning, false, false, frozen: true);
            _scene.EndFrame(dt);
            People.Maintain(rider.X, rider.Y);
        }

        /// <summary>the rider was moved or stopped riding (a replay, a rewind): a trial run stops, the yeti is left behind (TS Modes.interrupt)</summary>
        void Interrupt(string why)
        {
            if (TrialsOn) _trialMode.trial.cancel(why);
            _yeti.egg.moved();
        }
    }
}
