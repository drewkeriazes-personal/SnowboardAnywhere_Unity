using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The ride's replay viewer and rewind (TS ReplayState, RewindState): the frames the play mode tests drive.</summary>
    public sealed partial class RideFlow
    {
        /// <summary>K, Create or the pause menu's Replay: the viewer opens and the trial run stops (TS modes.interrupt)</summary>
        public void OpenReplay() => _modes.OpenReplay();

        public void CloseReplay() => _replays.CloseViewer();

        /// <summary>one replay viewer frame with these keys (the play mode tests call it), then the frozen world and the HUD</summary>
        public void ReplayFrame(float dt, in ReplayKeys keys)
        {
            _replays.ViewerFrame(dt, keys);
            _modes.FrozenFrame(dt);
        }

        /// <summary>one frame of the rewind held (the play mode tests call it)</summary>
        public void RewindFrame(float dt)
        {
            if (!_replays.Rewinding) _replays.StartRewind();
            _replays.RewindFrame(dt);
            _modes.FrozenFrame(dt);
        }

        /// <summary>the rewind let go: back on the snow at a recorded moment, the trial run stopped (TS rewindTo)</summary>
        public void LandRewind() => _modes.LandRewind();

        /// <summary>the sim's rider back under a replayed pose, once the camera has read it (App.LateUpdate)</summary>
        public void AfterCamera()
        {
            if (Replaying) _replays.Restore();
        }
    }
}
