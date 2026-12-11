using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The time trial in the world while the Time trial mode rides: the start and finish gates, the active course's
    /// walls and beacons, and the ghost of the best run. Port of the view half of game/src/modes/TimeTrialMode.ts update
    /// and TrialWorld.setEnabled.
    /// </summary>
    public sealed class TrialWorld
    {
        public TrialRoute Route { get; }
        public GhostRider Ghost { get; }
        public bool Enabled { get; private set; }

        readonly TrialGates _gates;
        /// <summary>the walls' pulse clock (s): ride frames only, so it stands still while paused</summary>
        double _time;

        /// <summary>on <paramref name="ground"/> (the rider's), with <paramref name="gates"/> (null when the props failed to build)</summary>
        public TrialWorld(Transform parent, IGround ground, TrialGates gates)
        {
            _gates = gates;
            Route = new TrialRoute(ground);
            Route.Root.transform.SetParent(parent, false);
            Ghost = new GhostRider(parent, ground);
        }

        /// <summary>on: the gates stand round the rider; off: gates, route and ghost gone</summary>
        public void SetEnabled(bool on)
        {
            Enabled = on;
            if (_gates != null) _gates.Enabled = on;
            if (on) return;
            Route.Hide();
            Ghost.Show(null, 0);
        }

        /// <summary>
        /// Once a ride frame, after <paramref name="trial"/>'s update: the ghost at the run's time, then the route, shown
        /// while running or while armed in a gate that starts only one course.
        /// </summary>
        public void Frame(TimeTrial trial, double dt)
        {
            if (!Enabled) return;
            _time += dt;
            Ghost.Show(trial.ghostAt(trial.time), (float)dt);
            bool walls = trial.state == TrialState.running || (trial.state == TrialState.armed && trial.candidates.Count == 1);
            if (walls && trial.course != null) Route.Show(trial.course, trial.along, trial.nextTarget, _time, trial.outside > 0);
            else Route.Hide();
        }

        public void Destroy()
        {
            Route.Destroy();
            Ghost.Destroy();
        }
    }
}
