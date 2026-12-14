using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The time trial in the world while the Time trial mode rides: the start and finish gates, the active course's
    /// walls and beacons, the ghost of the best run with its trail, and the race against it (the HUD's marker and gap,
    /// and a whoosh when one passes the other). Port of the view half of game/src/modes/TimeTrialMode.ts update and
    /// TrialWorld.setEnabled.
    /// </summary>
    public sealed class TrialWorld
    {
        public TrialRoute Route { get; }
        public GhostRider Ghost { get; }
        public GhostRace Race { get; } = new GhostRace();
        public bool Enabled { get; private set; }

        /// <summary>the HUD's view of the ghost: the race, the point its marker floats at (m over the head) and its colour</summary>
        public GhostHud HudGhost => new GhostHud
        {
            Race = Ghost.Visible ? Race : null, Color = Ghost.Look.Marker,
            Head = Ghost.Visible ? Ghost.View.Rig[RiderRig.B.Head].position + Vector3.up * MarkerOver : default,
        };
        const float MarkerOver = 0.45f;

        /// <summary>the player's rider, who rides the ghost's lasting path (null: nobody does)</summary>
        public SnowboardAnywhere.Sim.Rider Player { get; set; }

        readonly TrialGates _gates;
        readonly SnowTracks _tracks;
        readonly RideSounds _sounds;
        /// <summary>the walls' pulse clock (s): ride frames only, so it stands still while paused</summary>
        double _time;

        /// <summary>
        /// on the rider's <paramref name="ground"/>, with <paramref name="gates"/> (null: the props failed to build) and the
        /// ride's <paramref name="tracks"/> and <paramref name="sounds"/> (null: none)
        /// </summary>
        public TrialWorld(Transform parent, IGround ground, TrialGates gates, SnowTracks tracks = null, RideSounds sounds = null)
        {
            _gates = gates;
            _tracks = tracks;
            _sounds = sounds;
            Route = new TrialRoute(ground);
            Route.Root.transform.SetParent(parent, false);
            Ghost = new GhostRider(parent, ground);
            if (tracks?.Deform != null) Ghost.MeltInto(tracks.Deform, tracks.StampMaterial); // Fire's melt dents the ride's snow
        }

        /// <summary>on: the gates stand round the rider; off: gates, route and ghost gone</summary>
        public void SetEnabled(bool on)
        {
            Enabled = on;
            if (_gates != null) _gates.Enabled = on;
            if (on) return;
            Route.Hide();
            Ghost.Show(null, 0);
            if (Player != null) Player.SnowPatch = null;
            Race.Stop();
        }

        /// <summary>
        /// Once a ride frame, after <paramref name="trial"/>'s update: the ghost at the run's time, then the route, shown
        /// while running or while armed in a gate that starts only one course, and while armed the start lines and lanes.
        /// </summary>
        public void Frame(TimeTrial trial, double dt)
        {
            if (!Enabled) return;
            _time += dt;
            Ghost.Show(trial.ghostAt(trial.time), (float)dt);
            Ghost.ShowTrail(trial.best, trial.time);
            // Settings > Time trial > Ghost abilities: the ghost's path rides differently, only while the run is on
            bool rides = trial.state == TrialState.running && Ghost.Abilities && Ghost.Look.Ability != GhostAbility.None;
            if (Player != null) Player.SnowPatch = rides ? Ghost.Patch : null;
            Race.Update(trial, dt);
            if (Race.Pass != GhostPass.None) _sounds?.GhostPass();
            bool walls = trial.state == TrialState.running || (trial.state == TrialState.armed && trial.candidates.Count == 1);
            if (walls && trial.course != null) Route.Show(trial.course, trial.along, trial.nextTarget, _time, trial.outside > 0);
            else Route.Hide();
            Route.ShowStart(trial.state == TrialState.armed ? trial.candidates : null);
        }

        /// <summary>a ghost run is about to start: the rider's old tracks go, so the ghost and the rider ride clean snow</summary>
        public void ClearTracks() => _tracks?.Clear();

        public void Destroy()
        {
            Route.Destroy();
            Ghost.Destroy();
        }
    }
}
