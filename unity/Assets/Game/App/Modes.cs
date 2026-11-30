using System.Collections.Generic;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-454 (U-71): the mode RIDE starts, on top of the ride (TS modes/TimeTrialMode.ts and OutrunMode.ts, minus their
    /// views): where the rider drops in and the U-27 sim that runs alongside. The trial's and Outrun's news goes to the log
    /// until the HUD (U-73); the monster is a stand-in figure until U-63. Saves go to `FileSaveStore.inFolder(persistentDataPath)` (U-28).
    /// </summary>
    abstract class RideMode
    {
        /// <summary>drop the rider in and start the mode's sim</summary>
        public abstract void Begin(RideSession ride, RunStart start);
        /// <summary>once a frame, after the rider's steps</summary>
        public virtual void Frame(RideSession ride, double dt, bool tuck) { }
        /// <summary>leaving the ride (Esc to the menu)</summary>
        public virtual void End(RideSession ride) { }
        /// <summary>after Frame: true when the mode holds the rider this frame (no ride step) and draws it and the camera itself</summary>
        public virtual bool Holds(Figure rider, Camera cam, float dt) => false;

        protected static void Place(RideSession ride, RunStart start) => ride.Place(start.x, start.y, start.heading, start.groomed);
    }

    /// <summary>Free ride: the top of the start run</summary>
    sealed class FreeRide : RideMode
    {
        public override void Begin(RideSession ride, RunStart start) => Place(ride, start);
    }

    /// <summary>
    /// Time trial: the course on the start run (else the first), a few metres above its start gate on its line, facing down
    /// it (TS TimeTrialMode.place); the trial samples its ghost on the sim's fixed step (Rider.onStep, BUG-187). The course
    /// picker is U-72's panel.
    /// </summary>
    sealed class TrialMode : RideMode
    {
        public readonly TimeTrial trial;
        readonly Course course;
        bool tuck;

        public TrialMode(string slug, SnowboardAnywhere.Pack.Features features, string run, ISaveStore store)
        {
            var courses = Courses.buildCourses(features);
            course = courses.Find(c => c.name == run) ?? (courses.Count > 0 ? courses[0] : null);
            trial = new TimeTrial(slug, courses, store) { onEvent = e => Debug.Log($"Time trial: {e.kind} {e.course?.name} {e.time:F2} s{(e.isBest ? " (best)" : "")}") };
        }

        public string courseName => course?.name;

        public override void Begin(RideSession ride, RunStart start)
        {
            if (course == null) { Place(ride, start); return; }
            double x = course.start[0] - course.dir[0] * 6, y = course.start[1] - course.dir[1] * 6;
            ride.Place(x, y, System.Math.Atan2(course.dir[0], course.dir[1]), start.groomed);
            ride.sim.onStep = () => trial.step(ride.sim, tuck);
        }

        public override void Frame(RideSession ride, double dt, bool tuck)
        {
            this.tuck = tuck;
            trial.update(ride.sim, dt, tuck);
        }

        public override void End(RideSession ride)
        {
            if (trial.state != TrialState.idle) trial.cancel("menu");
            ride.sim.onStep = null;
        }
    }

    /// <summary>
    /// Outrun: from the top of the start run with the TS default options (normal, reach the base), the monsters drawn by
    /// U-63's MonsterView (chase pose, big prints) and, caught, the eat sequence; the end card is a log line until the HUD
    /// (U-73): EATEN or ESCAPED with the score and time, then R retries and Esc goes to the menu. `seed` fixes the run (null:
    /// a fresh seed each run, as TS). No lifts in the Unity ride yet, so the monster never follows a chair.
    /// </summary>
    sealed class OutrunMode : RideMode, ILiftNetwork, IRideState
    {
        public readonly Outrun outrun;
        public readonly Monsters monsters = new Monsters();
        public readonly MonsterEat eat = new MonsterEat();
        /// <summary>the end card has gone out (the log line)</summary>
        public string card { get; private set; }
        readonly IGround ground;

        public OutrunMode(RideSession ride, string slug, ISaveStore store, uint? seed)
        {
            ground = ride.ground;
            outrun = new Outrun(ride.ground, ride.pack.Features, slug, this, store) { seed = seed };
        }

        public override void Begin(RideSession ride, RunStart start)
        {
            Place(ride, start);
            End(ride);
            outrun.start(new OutrunConfig(), ride.sim);
            Debug.Log(outrun.baseMissing ? "Outrun: no base on this pack, so it is endless" : outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive");
        }

        public override void Frame(RideSession ride, double dt, bool tuck)
        {
            if (!outrun.active) return;
            outrun.update(dt, ride.sim, null);
            foreach (var e in outrun.events)
            {
                if (e.kind == OutrunEventKind.footfall) continue;
                Debug.Log($"Outrun: {e.kind} at {outrun.time:F2} s");
                if (e.kind == OutrunEventKind.caught && e.m != null) eat.Start(e.m, ride.sim.x, ride.sim.y, ride.sim.z);
            }
            outrun.events.Clear();
            monsters.Update(outrun, ride.ground, (float)dt, eat.active ? eat.monster : -1);
            if (card != null) return;
            if (eat.done) Card("EATEN");
            else if (outrun.phase == OutrunPhase.escaped && outrun.t > 2.5) Card("ESCAPED");
        }

        void Card(string what)
        {
            card = $"Outrun: {what}. Score {outrun.score:F0}, {outrun.time:F1} s, {outrun.closeCalls} close calls{(outrun.isBest ? ", a new best" : "")}. R to retry, Esc for the menu.";
            Debug.Log(card);
        }

        public override bool Holds(Figure rider, Camera cam, float dt)
        {
            if (!eat.active) return false;
            var v = monsters.View(eat.monster);
            if (v == null) return false;
            eat.Update(v, ground, cam, dt);
            rider.visible = eat.riderShown;
            rider.Pose(eat.riderAt, v.root.rotation * Quaternion.Euler(0, 180, 0), Quaternion.identity);
            return true;
        }

        public override void End(RideSession ride)
        {
            outrun.stop();
            eat.End();
            monsters.Clear();
            card = null;
        }

        LiftLine ILiftNetwork.nearestBoardable(double x, double y, double maxDist) => null;
        IReadOnlyList<LiftLine> ILiftNetwork.boardableNear(double x, double y, double maxDist) => new LiftLine[0];
        double ILiftNetwork.rideLength(LiftLine l) => LiftLine.rideLength(l);
        Vec3 ILiftNetwork.seatAt(LiftLine l, double up, Vec3 o) => o;
        bool IRideState.riding => false;
        LiftLine IRideState.lift => null;
        double IRideState.up => 0;
        bool IRideState.fast => false;
    }
}
