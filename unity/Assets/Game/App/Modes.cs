using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-454 (U-71): the mode RIDE starts, on top of the ride (TS modes/TimeTrialMode.ts and OutrunMode.ts, minus their
    /// views): where the rider drops in and the U-27 sim that runs alongside. The trial's and Outrun's news goes to the HUD
    /// (U-73); the monster is U-63's MonsterView. Saves go to `FileSaveStore.inFolder(persistentDataPath)` (U-28).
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
        /// <summary>once a frame, after the rider's steps (TS RideFrame runs modes.update after the sim and the view)</summary>
        public virtual void Frame(RideSession ride, double dt, bool tuck) { }
        /// <summary>leaving the ride (Esc to the menu)</summary>
        public virtual void End(RideSession ride) { }
        /// <summary>read before the rider's steps: true while the mode holds the rider (no steps, no run stats; TS Modes.holdsRider)</summary>
        public virtual bool HoldsRider => false;
        /// <summary>after Frame: a held rider drawn by the mode (its body's root), and the camera with it</summary>
        public virtual void DrawHeld(Transform rider, Camera cam, float dt) { }

        protected static void Place(RideSession ride, StartPoint start) => ride.Place(start.x, start.y, start.heading, start.groomed);
    }

    /// <summary>Free ride: the top of the start run, or the map drop-in (U-70)</summary>
    sealed class FreeRide : RideMode
    {
        public override void Begin(RideSession ride, StartPoint start) => Place(ride, start);
    }

    /// <summary>
    /// Time trial: the course on the start run (else the first), a few metres above its start gate on its line, facing down
    /// it (TS TimeTrialMode.place); the trial samples its ghost on the sim's fixed step (Rider.OnStep, BUG-187). The pause
    /// menu's Mode picks another course (<see cref="Pick"/>, U-72). While it rides, the gates, the course's walls and
    /// beacons and the best run's ghost are drawn (<see cref="TrialWorld"/>; null: not drawn). With Settings > Gameplay > Time
    /// trials on, RideFlow attaches it beside Free ride and Outrun too (<see cref="Attach"/>, TS TimeTrialMode.on). A ghost
    /// run starts on clean snow: placed by this mode above a course whose best rides as a ghost, the ride's tracks are
    /// cleared (TS keeps them); Free ride keeps its tracks.
    /// </summary>
    sealed class TrialMode : RideMode
    {
        public readonly TimeTrial trial;
        public Course course { get; private set; }
        readonly List<Course> courses;
        readonly Func<bool> tuck;
        readonly double runUp;
        readonly TrialWorld view;
        Action stepHook;  // this mode's Rider.OnStep handler, so End removes only its own

        /// <summary>
        /// <paramref name="tuck"/>: this frame's tuck, read on each sim step (the mode's own frame comes after the steps);
        /// <paramref name="runUp"/>: metres back up the course from its start gate
        /// </summary>
        public TrialMode(string slug, List<Course> courses, string run, ISaveStore store, Action<TrialEvent, int> news, Func<bool> tuck, double runUp,
            TrialWorld view)
        {
            this.view = view;
            this.runUp = runUp;
            this.courses = courses;
            this.tuck = tuck;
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

        /// <summary>the course the next Begin starts above</summary>
        public void Pick(string id) => course = courses.Find(c => c.id == id) ?? course;

        public override void Begin(RideSession ride, StartPoint start)
        {
            if (course == null) { Place(ride, start); return; }
            PlaceAbove(ride, course, start.groomed, true);
            Attach(ride);
        }

        /// <summary>the gates are out and the trial samples the rider's steps (this mode, or the Time trials setting in another)</summary>
        public bool attached => stepHook != null;

        public void Attach(RideSession ride)
        {
            if (attached) return;
            stepHook = () => trial.step(ride.Rider, tuck());
            ride.Rider.OnStep += stepHook;
            if (view != null) view.Player = ride.Rider; // the ghost's lasting path rides under this rider
            view?.SetEnabled(true);
        }

        /// <summary>the gates in; a run in progress stops for <paramref name="why"/></summary>
        public void Detach(RideSession ride, string why)
        {
            trial.cancel(why);
            ride.Rider.OnStep -= stepHook;
            stepHook = null;
            view?.SetEnabled(false);
        }

        /// <summary>
        /// T: above the course start nearest the rider (TS TimeTrialMode.toNearest and goTo); false with no course. The
        /// picked course stays as it was. <paramref name="freshSnow"/>: the trial is the ride's mode, so a ghost run clears
        /// the tracks (Free ride with the Time trials setting keeps them)
        /// </summary>
        public bool ToNearest(RideSession ride, bool freshSnow)
        {
            var c = trial.nearestStart(ride.Rider.X, ride.Rider.Y);
            if (c == null) return false;
            trial.cancel("Moved");
            PlaceAbove(ride, c, false, freshSnow);
            return true;
        }

        /// <summary>
        /// a few metres above <paramref name="c"/>'s start gate on its line, facing down it (TS TimeTrialMode.goTo); with
        /// <paramref name="freshSnow"/> and a best that rides as a ghost, on clean snow (the teleport hides the clear)
        /// </summary>
        void PlaceAbove(RideSession ride, Course c, bool groomed, bool freshSnow)
        {
            double x = c.start[0] - c.dir[0] * runUp, y = c.start[1] - c.dir[1] * runUp;
            ride.Place(x, y, System.Math.Atan2(c.dir[0], c.dir[1]), groomed);
            if (freshSnow && trial.loadBest(c)?.hasGhost == true) view?.ClearTracks();
        }

        /// <summary>
        /// TS TimeTrialMode.update: on a lift or off the board ends the run, else the trial's frame; then the trial drawn
        /// </summary>
        public override void Frame(RideSession ride, double dt, bool tuck) => Frame(ride, dt, tuck, false);

        /// <summary><paramref name="frozen"/>: a replay or rewind is on the rider, so the run's clock and gates wait</summary>
        public void Frame(RideSession ride, double dt, bool tuck, bool frozen)
        {
            if (ride.OnLift) trial.cancel("On a lift");
            else if (ride.Rider.Unstrapped) trial.cancel("Unstrapped");
            else if (!frozen) trial.update(ride.Rider, dt, tuck);
            else trial.Hold(ride.Rider);
            view?.Frame(trial, dt);
        }

        public override void End(RideSession ride) => Detach(ride, "menu");
    }

    /// <summary>
    /// Outrun: from the top of the start run (or the map drop-in, U-70) with the settings' options (Gameplay > Modes, TS
    /// defaults normal and reach the base), the monsters drawn by U-63's MonsterView (chase pose, big prints) and, caught, the eat sequence; `card` is set
    /// (and logged) when the HUD's end card is due: EATEN once the eat sequence is done, ESCAPED 2.5 s in. `seed` fixes the
    /// run (null: a fresh seed each run, as TS). On a lift the monster follows the cable behind the chair (`lifts`, the
    /// scene's network; <see cref="NoLifts"/> when they failed to build).
    /// </summary>
    sealed class OutrunMode : RideMode
    {
        public readonly Outrun outrun;
        public readonly Monsters monsters = new Monsters();
        public readonly MonsterEat eat = new MonsterEat();
        /// <summary>the end card's line, once it is due (null before)</summary>
        public string card { get; private set; }
        readonly IGround ground;

        readonly Action<OutrunEvent> news;
        readonly Func<OutrunConfig> config;
        readonly double escapedCardAfter;
        Action stepHook;  // this mode's Rider.OnStep handler, so End removes only its own

        /// <summary><paramref name="escapedCardAfter"/>: seconds after the escape before the end card</summary>
        public OutrunMode(RideSession ride, ILiftNetwork lifts, string slug, ISaveStore store, Action<OutrunEvent> news,
            Func<OutrunConfig> config, uint? seed, double escapedCardAfter)
        {
            this.escapedCardAfter = escapedCardAfter;
            ground = ride.Ground;
            this.config = config;
            this.news = news;
            outrun = new Outrun(ride.Ground, ride.Pack.Features, slug, lifts ?? NoLifts.Instance, store) { seed = seed };
        }

        public override void Begin(RideSession ride, StartPoint start)
        {
            Place(ride, start);
            StartHere(ride);
        }

        /// <summary>the chase from where the rider is (U-70: Outrun picked with the map starts once the map has closed)</summary>
        public void StartHere(RideSession ride)
        {
            End(ride);
            outrun.start(config(), ride.Rider);
            stepHook = () => outrun.step(ride.Rider);
            ride.Rider.OnStep += stepHook;
        }

        public override void Frame(RideSession ride, double dt, bool tuck)
        {
            if (!outrun.active) return;
            outrun.update(dt, ride.Rider, ride.OnLift ? ride.Lift : null); // TS OutrunMode: the ride only while on a lift
            foreach (var e in outrun.events)
            {
                news(e);
                if (e.kind == OutrunEventKind.footfall) continue;
                Debug.Log($"Outrun: {e.kind} at {outrun.time:F2} s");
                if (e.kind == OutrunEventKind.caught && e.m != null) eat.Start(e.m, ride.Rider.X, ride.Rider.Y, ride.Rider.Z);
            }
            outrun.events.Clear();
            monsters.Update(outrun, ride.Ground, (float)dt, eat.active ? eat.monster : -1);
            if (card != null) return;
            if (eat.done) Card("EATEN");
            else if (outrun.phase == OutrunPhase.escaped && outrun.t > escapedCardAfter) Card("ESCAPED");
        }

        void Card(string what)
        {
            card = $"Outrun: {what}. Score {outrun.score:F0}, {outrun.time:F1} s, {outrun.closeCalls} close calls{(outrun.isBest ? ", a new best" : "")}. R to retry, Esc for the menu.";
            Debug.Log(card);
        }

        /// <summary>caught: the rider stands still from the frame after the catch (TS RideFrame's `eaten` drive)</summary>
        public override bool HoldsRider => outrun.phase == OutrunPhase.caught;

        public override void DrawHeld(Transform rider, Camera cam, float dt)
        {
            if (!eat.active) return;
            var v = monsters.View(eat.monster);
            if (v == null) return;
            eat.Update(v, ground, cam, dt);
            if (rider.gameObject.activeSelf != eat.riderShown) rider.gameObject.SetActive(eat.riderShown);
            rider.SetPositionAndRotation(eat.riderAt, v.root.rotation * Quaternion.Euler(0, 180, 0));
        }

        public override void End(RideSession ride)
        {
            outrun.stop();
            ride.Rider.OnStep -= stepHook;
            stepHook = null;
            eat.End();
            monsters.Clear();
            card = null;
        }

    }

    /// <summary>the lifts an Outrun monster can follow when the scene's lifts failed to build: none</summary>
    sealed class NoLifts : ILiftNetwork
    {
        public static readonly NoLifts Instance = new NoLifts();

        public LiftLine nearestBoardable(double x, double y, double maxDist) => null;
        public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) => System.Array.Empty<LiftLine>();
        public double rideLength(LiftLine l) => LiftLine.rideLength(l);
        public Vec3 seatAt(LiftLine l, double up, Vec3 o) => o;
    }
}
