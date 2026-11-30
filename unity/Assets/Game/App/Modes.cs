using System;
using System.Collections.Generic;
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
    /// <summary>where a ride starts: the start run's top, or the map drop-in (U-70, TS spawn.ts); pack metres, radians</summary>
    struct StartPoint
    {
        public double x, y, heading;
        public bool groomed;
    }

    abstract class RideMode
    {
        /// <summary>drop the rider in and start the mode's sim</summary>
        public abstract void Begin(RideSession ride, StartPoint start);
        /// <summary>once a frame, after the rider's steps</summary>
        public virtual void Frame(RideSession ride, double dt, bool tuck) { }
        /// <summary>leaving the ride (Esc to the menu)</summary>
        public virtual void End(RideSession ride) { }

        protected static void Place(RideSession ride, StartPoint start) => ride.Place(start.x, start.y, start.heading, start.groomed);
    }

    /// <summary>Free ride: the top of the start run, or the map drop-in (U-70)</summary>
    sealed class FreeRide : RideMode
    {
        public override void Begin(RideSession ride, StartPoint start) => Place(ride, start);
    }

    /// <summary>
    /// Time trial: the course on the start run (else the first), a few metres above its start gate on its line, facing down
    /// it (TS TimeTrialMode.place); the trial samples its ghost on the sim's fixed step (Rider.onStep, BUG-187). The course
    /// picker is U-72's panel.
    /// </summary>
    sealed class TrialMode : RideMode
    {
        public readonly TimeTrial trial;
        readonly List<Course> courses;
        Course course;
        bool tuck;

        public TrialMode(string slug, SnowboardAnywhere.Pack.Features features, string run, ISaveStore store, Action<TrialEvent, int> news)
        {
            courses = Courses.buildCourses(features);
            course = courses.Find(c => c.name == run) ?? (courses.Count > 0 ? courses[0] : null);
            trial = new TimeTrial(slug, courses, store);
            trial.onEvent = e =>
            {
                Debug.Log($"Time trial: {e.kind} {e.course?.name} {e.time:F2} s{(e.isBest ? " (best)" : "")}");
                news(e, trial.candidates.Count);
            };
        }

        public string courseName => course?.name;
        public IReadOnlyList<Course> all => courses;

        /// <summary>U-70: ride the course of this id next (a map drop at its start)</summary>
        public void Use(string id) => course = courses.Find(c => c.id == id) ?? course;

        public override void Begin(RideSession ride, StartPoint start)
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
    /// Outrun: from the top of the start run (or the map drop-in) with the TS default options (normal, reach the base); the monster drawn as a
    /// big dark stand-in. No lifts in the Unity ride yet, so the monster never follows a chair.
    /// </summary>
    sealed class OutrunMode : RideMode, ILiftNetwork, IRideState
    {
        public readonly Outrun outrun;
        readonly Material material;
        readonly List<Figure> monsters = new List<Figure>();

        readonly Action<OutrunEvent> news;

        public OutrunMode(RideSession ride, string slug, ISaveStore store, Material material, Action<OutrunEvent> news)
        {
            outrun = new Outrun(ride.ground, ride.pack.Features, slug, this, store);
            this.material = material;
            this.news = news;
        }

        public override void Begin(RideSession ride, StartPoint start)
        {
            Place(ride, start);
            StartHere(ride);
        }

        /// <summary>the chase from where the rider is (U-70: Outrun picked with the map starts once the map has closed)</summary>
        public void StartHere(RideSession ride) => outrun.start(new OutrunConfig(), ride.sim);

        public override void Frame(RideSession ride, double dt, bool tuck)
        {
            outrun.update(dt, ride.sim, this);
            foreach (var e in outrun.events) news(e);
            outrun.events.Clear();
            for (int i = 0; i < outrun.monsters.Count; i++)
            {
                if (i == monsters.Count)
                {
                    var f = new Figure($"Monster {i}", "All black", 0, null, material);
                    f.scale = 3;
                    monsters.Add(f);
                }
                var m = outrun.monsters[i];
                monsters[i].visible = true;
                monsters[i].Pose(World.WorldFrame.ToUnity(m.x, m.y, m.z), Quaternion.Euler(0, World.WorldFrame.Yaw(m.heading), 0), Quaternion.identity);
            }
            for (int i = outrun.monsters.Count; i < monsters.Count; i++) monsters[i].visible = false;
        }

        public override void End(RideSession ride)
        {
            outrun.stop();
            foreach (var f in monsters) f.visible = false;
        }

        LiftLine ILiftNetwork.nearestBoardable(double x, double y, double maxDist) => null;
        IReadOnlyList<LiftLine> ILiftNetwork.boardableNear(double x, double y, double maxDist) => System.Array.Empty<LiftLine>();
        double ILiftNetwork.rideLength(LiftLine l) => LiftLine.rideLength(l);
        Vec3 ILiftNetwork.seatAt(LiftLine l, double up, Vec3 o) => o;
        bool IRideState.riding => false;
        LiftLine IRideState.lift => null;
        double IRideState.up => 0;
        bool IRideState.fast => false;
    }
}
