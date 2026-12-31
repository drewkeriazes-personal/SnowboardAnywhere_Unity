using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>where a ride starts: the resort start (meta.start), or the map drop-in (TS spawn.ts); pack metres, radians</summary>
    struct StartPoint
    {
        public double X, Y, Heading;
        public bool Groomed;
    }

    /// <summary>
    /// The mode RIDE starts, on top of the ride (TS modes/TimeTrialMode.ts and OutrunMode.ts, minus their views): where
    /// the rider drops in and the sim that runs alongside. What they draw is behind <see cref="ITrialView"/> and
    /// <see cref="IOutrunView"/>, so the modes compile without Unity.
    /// </summary>
    abstract class RideMode
    {
        /// <summary>drop the rider in and start the mode's sim</summary>
        public abstract void Begin(IRide ride, StartPoint start);
        /// <summary>once a frame, after the ride's steps (TS RideFrame runs modes.update after the sim and the view)</summary>
        public virtual void Frame(IRide ride, double dt, bool tuck) { }
        /// <summary>leaving the ride (Esc to the menu)</summary>
        public virtual void End(IRide ride) { }
        /// <summary>read before the rider's steps: the mode holds the rider (no steps, no run stats; TS Modes.holdsRider)</summary>
        public virtual bool HoldsRider => false;
        /// <summary>after Frame: a held rider drawn by the mode, and the camera with it</summary>
        public virtual void DrawHeld(float dt) { }
        /// <summary>after the ride camera: true when the mode placed the camera itself (TS Modes.afterCamera)</summary>
        public virtual bool AfterCamera() => false;

        protected static void Place(IRide ride, StartPoint start) => ride.Place(start.X, start.Y, start.Heading, start.Groomed);
    }

    /// <summary>
    /// Free ride: the resort start, or the map drop-in; or the spot it was made for (<see cref="RideModes.GoTo"/>), which a
    /// restart comes back to and which goes with the mode
    /// </summary>
    sealed class FreeRide : RideMode
    {
        readonly StartPoint? _spot;

        public FreeRide(StartPoint? spot = null) => _spot = spot;

        public override void Begin(IRide ride, StartPoint start) => Place(ride, _spot ?? start);
    }

    /// <summary>what the time trial draws while its gates are out: the gates, the course's walls and the best run's ghost</summary>
    interface ITrialView
    {
        /// <summary>the gates out</summary>
        void Show();
        void Hide();
        /// <summary>the ride's tracks cleared, so a ghost run starts on clean snow</summary>
        void ClearTracks();
        /// <summary>after the frame's steps: the ghost drawn <paramref name="alpha"/> of the way through the last one</summary>
        void Frame(TimeTrial trial, double dt, double alpha);
    }

    /// <summary>
    /// Time trial: the course whose start gate is nearest the resort start, a few metres above that gate on its line, facing
    /// down it (TS TimeTrialMode.goTo; TS's RIDE rides the course picked in the menu's list, which Unity lacks, so the
    /// nearest stands in); the trial, its samples and the ghost's path under the rider all go by the ride's fixed step.
    /// The pause menu's Mode picks another course (<see cref="Pick"/>). With Settings > Gameplay > Time trials on, the flow attaches it
    /// beside Free ride and Outrun too (<see cref="Attach"/>, TS TimeTrialMode.on). A ghost run starts on clean snow:
    /// placed by this mode above a course whose best rides as a ghost, the ride's tracks are cleared (TS keeps them); Free
    /// ride keeps its tracks.
    /// </summary>
    sealed class TrialMode : RideMode
    {
        public TimeTrial Trial { get; }
        /// <summary>the course the next Begin starts above</summary>
        public Course Course { get; private set; }
        readonly List<Course> _courses;
        readonly Func<bool> _tuck;
        readonly double _runUp;
        readonly ITrialView _view;
        Action _sample, _step;  // this mode's Rider.OnStep and IRide.Stepped handlers, so End removes only its own
        Rider _rider;
        /// <summary>the Challenge ghost's path under the rider while a run is on, else null</summary>
        GhostPatch _path;

        /// <summary>
        /// <paramref name="tuck"/>: this frame's tuck, read on each sim step (the mode's own frame comes after the steps);
        /// <paramref name="runUp"/>: metres back up the course from its start gate; <paramref name="view"/> null: not drawn
        /// </summary>
        public TrialMode(string slug, List<Course> courses, StartPoint resortStart, ISaveStore store, Action<TrialEvent, int> news,
            Func<bool> tuck, double runUp, ITrialView view, Action<string> log)
        {
            if (log == null) throw new ArgumentNullException(nameof(log));
            _view = view;
            _runUp = runUp;
            _courses = courses;
            _tuck = tuck;
            Trial = new TimeTrial(slug, courses, store);
            Course = Trial.nearestStart(resortStart.X, resortStart.Y);
            Trial.onEvent = e =>
            {
                if (e.kind == TrialEventKind.start) LayPath();
                else if (e.kind == TrialEventKind.finish || e.kind == TrialEventKind.cancel) LiftPath();
                log($"Time trial: {e.kind} {e.course?.name} {e.time:F2} s{(e.isBest ? " (best)" : "")}");
                news(e, Trial.candidates.Count);
            };
        }

        public IReadOnlyList<Course> All => _courses;

        public void Pick(string id) => Course = _courses.Find(c => c.id == id) ?? Course;

        public override void Begin(IRide ride, StartPoint start)
        {
            if (Course == null) { Place(ride, start); return; }
            PlaceAbove(ride, Course, start.Groomed, true);
            Attach(ride);
        }

        /// <summary>the gates are out and the trial samples the rider's steps (this mode, or the Time trials setting in another)</summary>
        public bool Attached => _step != null;

        public void Attach(IRide ride)
        {
            if (Attached) return;
            _rider = ride.Rider;
            _sample = () => Trial.step(ride.Rider, _tuck());
            ride.Rider.OnStep += _sample;
            _step = () => Step(ride);
            ride.Stepped += _step;
            _view?.Show();
        }

        /// <summary>Challenge: the ghost's path starts under the rider with the run</summary>
        void LayPath()
        {
            var ability = GhostStyles.AbilityOf(Trial.challenge);
            if (ability == GhostAbility.None || Trial.ghost?.hasGhost != true) return;
            _rider.SnowPatch = _path = new GhostPatch(ability, Trial.ghost.samples);
        }

        void LiftPath()
        {
            if (_path == null) return;
            _rider.SnowPatch = _path = null;
        }

        /// <summary>the gates in; a run in progress stops for <paramref name="why"/></summary>
        public void Detach(IRide ride, string why)
        {
            Trial.cancel(why);
            ride.Rider.OnStep -= _sample;
            ride.Stepped -= _step;
            _step = null;
            _view?.Hide();
        }

        /// <summary>
        /// T: above the course start nearest the rider (TS TimeTrialMode.toNearest and goTo); false with no course. The
        /// picked course stays as it was. <paramref name="freshSnow"/>: the trial is the ride's mode, so a ghost run clears
        /// the tracks (Free ride with the Time trials setting keeps them)
        /// </summary>
        public bool ToNearest(IRide ride, bool freshSnow)
        {
            var c = Trial.nearestStart(ride.Rider.X, ride.Rider.Y);
            if (c == null) return false;
            Trial.cancel("Moved");
            PlaceAbove(ride, c, false, freshSnow);
            return true;
        }

        /// <summary>
        /// a few metres above <paramref name="c"/>'s start gate on its line, facing down it (TS TimeTrialMode.goTo); with
        /// <paramref name="freshSnow"/> and a run that rides as its ghost, on clean snow (the teleport hides the clear)
        /// </summary>
        void PlaceAbove(IRide ride, Course c, bool groomed, bool freshSnow)
        {
            double x = c.start[0] - c.dir[0] * _runUp, y = c.start[1] - c.dir[1] * _runUp;
            ride.Place(x, y, Math.Atan2(c.dir[0], c.dir[1]), groomed);
            if (freshSnow && Trial.loadGhost(c)?.hasGhost == true) _view?.ClearTracks();
        }

        /// <summary>TS TimeTrialMode.update: on a lift or off the board ends the run; true when it did</summary>
        bool Ended(IRide ride)
        {
            string why = ride.OnLift ? "On a lift" : ride.Rider.Unstrapped ? "Unstrapped" : null;
            if (why != null) Trial.cancel(why);
            return why != null;
        }

        /// <summary>the trial's fixed step, so a run starts and ends on the same step at any frame rate</summary>
        void Step(IRide ride)
        {
            if (Ended(ride)) return;
            if (_path != null) _path.Steps++;
            Trial.update(ride.Rider, Tuning.Step, _tuck());
        }

        public override void Frame(IRide ride, double dt, bool tuck) => Frame(ride, dt, tuck, false);

        /// <summary><paramref name="frozen"/>: a replay or rewind is on the rider, so no step came and the gates wait</summary>
        public void Frame(IRide ride, double dt, bool tuck, bool frozen)
        {
            if (!Ended(ride) && frozen) Trial.Hold(ride.Rider);
            _view?.Frame(Trial, dt, ride.Alpha);
        }

        public override void End(IRide ride) => Detach(ride, "menu");
    }

    /// <summary>what Outrun draws: the monsters and, once caught, the eat sequence that holds the rider</summary>
    interface IOutrunView
    {
        /// <summary>
        /// <paramref name="m"/> caught the rider at (x, y, z): the eat sequence starts, the rider swallowed whole if
        /// <paramref name="gentle"/>, else torn in half
        /// </summary>
        void Caught(MonsterState m, double x, double y, double z, bool gentle);
        /// <summary>
        /// the monsters after the frame's steps, drawn <paramref name="alpha"/> of a step past the last one (the eating one
        /// posed by the eat sequence)
        /// </summary>
        void Frame(Outrun outrun, float dt, double alpha);
        /// <summary>the eat sequence is running</summary>
        bool Eating { get; }
        /// <summary>the eat sequence is over: the EATEN card is due</summary>
        bool Eaten { get; }
        /// <summary>the held rider drawn in the eating monster's grip</summary>
        void DrawHeld(float dt);
        /// <summary>after the ride camera: the eat sequence's camera while it runs; true when it placed it</summary>
        bool AfterCamera();
        /// <summary>the monsters gone and the eat sequence ended</summary>
        void Clear();
    }

    /// <summary>
    /// Outrun: from the resort start (or the map drop-in) with the settings' options (Gameplay > Modes, TS defaults
    /// normal and reach the base); the monsters and, caught, the eat sequence are drawn by <see cref="View"/>.
    /// <see cref="EndCard"/> is set (and logged) when the HUD's end card is due: EATEN once the eat sequence is done,
    /// ESCAPED a moment in. The chase is heard through <see cref="ChaseAudio"/> (TS OutrunMode's chase calls and GameAudio's
    /// outrunEvent): the sim's news, the countdown beeps, the boost's whoosh, and the nearest monster each frame. The chase
    /// itself moves on the ride's fixed step (<see cref="IRide.Stepped"/>); the frame draws and hears what the steps did.
    /// </summary>
    sealed class OutrunMode : RideMode
    {
        public Outrun Outrun { get; }
        /// <summary>the end card's line, once it is due (null before)</summary>
        public string EndCard { get; private set; }
        public IOutrunView View { get; }

        readonly Action<OutrunEvent> _news;
        readonly Func<OutrunConfig> _config;
        readonly double _escapedCardAfter;
        readonly Action<string> _log;
        readonly ChaseAudio _chase;
        Action _crumbs, _chaseStep;  // this mode's Rider.OnStep and IRide.Stepped handlers, so End removes only its own
        /// <summary>the countdown's last whole second beeped, 0 once the go has (TS countLast)</summary>
        int _countLast = -1;

        /// <summary>
        /// <paramref name="outrun"/>: the chase's sim on the ride's ground and lifts; <paramref name="escapedCardAfter"/>:
        /// seconds after the escape before the end card; <paramref name="chase"/>: its sounds (null plays none)
        /// </summary>
        public OutrunMode(Outrun outrun, IOutrunView view, Action<OutrunEvent> news, Func<OutrunConfig> config, double escapedCardAfter,
            Action<string> log, ChaseAudio chase = null)
        {
            _chase = chase;
            Outrun = outrun;
            View = view ?? throw new ArgumentNullException(nameof(view));
            _news = news;
            _config = config;
            _escapedCardAfter = escapedCardAfter;
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public override void Begin(IRide ride, StartPoint start)
        {
            Place(ride, start);
            StartHere(ride);
        }

        /// <summary>the chase from where the rider is (Outrun picked with the map starts once the map has closed)</summary>
        public void StartHere(IRide ride)
        {
            Clear(ride);
            Outrun.start(_config(), ride.Rider);
            _countLast = -1;
            _crumbs = () => Outrun.step(ride.Rider);
            ride.Rider.OnStep += _crumbs;
            _chaseStep = () => Step(ride);
            ride.Stepped += _chaseStep;
        }

        /// <summary>the chase's fixed step; a boost ends, and a catch stops the rider, on its own step, not at the frame's end</summary>
        void Step(IRide ride)
        {
            Outrun.update(Tuning.Step, ride.Rider, ride.OnLift ? ride.Lift : null); // TS OutrunMode: the ride only while on a lift
            ride.Rider.Boost = Outrun.running && Outrun.boosting;
            if (HoldsRider) ride.Halt();
        }

        public override void Frame(IRide ride, double dt, bool tuck)
        {
            if (!Outrun.active) return;
            foreach (var e in Outrun.events)
            {
                _chase?.Hear(e); // the sounds first, as TS's audio listens before the mode (the record scratch, then the eat)
                _news(e);
                if (e.kind == OutrunEventKind.footfall) continue;
                _log($"Outrun: {e.kind} at {Outrun.time:F2} s");
                // gentle as the chase started (its own copy of the settings, as TS's sim.cfg), not as the menu says now
                if (e.kind == OutrunEventKind.caught && e.m != null)
                    View.Caught(e.m, ride.Rider.X, ride.Rider.Y, ride.Rider.Z, Outrun.cfg.gentle);
            }
            CountdownBeeps();
            View.Frame(Outrun, (float)dt, ride.Alpha);
            Outrun.clearNews();
            if (_chase != null)
            {
                if (Outrun.nearest != null) _chase.SetMonster(Outrun.nearest);
                _chase.Update(dt, Outrun.dist, Outrun.phase == OutrunPhase.chase, Outrun.boosting);
            }
            if (EndCard != null) return;
            if (View.Eaten) ShowCard("EATEN");
            else if (Outrun.phase == OutrunPhase.escaped && Outrun.t > _escapedCardAfter) ShowCard("ESCAPED");
        }

        /// <summary>a beep on each whole second of the countdown, then the go as the head start begins</summary>
        void CountdownBeeps()
        {
            if (Outrun.phase == OutrunPhase.countdown)
            {
                int n = (int)Math.Ceiling(3 - Outrun.t);
                if (n == _countLast) return;
                _countLast = n;
                _chase?.CountBeep(false);
            }
            else if (Outrun.phase == OutrunPhase.headstart && _countLast != 0)
            {
                _countLast = 0;
                _chase?.CountBeep(true);
            }
        }

        /// <summary>the boost key: adrenaline burnt for a few seconds of speed, with its whoosh (TS OutrunMode.boostKey)</summary>
        public void Boost()
        {
            if (Outrun.boost()) _chase?.BoostWhoosh();
        }

        void ShowCard(string what)
        {
            EndCard = $"Outrun: {what}. Score {Outrun.score:F0}, {Outrun.time:F1} s, {Outrun.closeCalls} close calls"
                + $"{(Outrun.isBest ? ", a new best" : "")}. R to retry, Esc for the menu.";
            _log(EndCard);
        }

        /// <summary>caught: the rider stands still from the step of the catch (TS RideFrame's `eaten` drive, from the next frame)</summary>
        public override bool HoldsRider => Outrun.phase == OutrunPhase.caught;

        public override void DrawHeld(float dt) => View.DrawHeld(dt);

        /// <summary>caught, the eat sequence owns the camera (TS OutrunMode.afterCamera)</summary>
        public override bool AfterCamera() => View.AfterCamera();

        /// <summary>the run over: the chase quiet and the music back (TS OutrunMode.end and the retry)</summary>
        public override void End(IRide ride)
        {
            Clear(ride);
            _chase?.End();
        }

        void Clear(IRide ride)
        {
            Outrun.stop();
            ride.Rider.OnStep -= _crumbs;
            ride.Stepped -= _chaseStep;
            _crumbs = _chaseStep = null;
            View.Clear();
            EndCard = null;
        }
    }

    /// <summary>the lifts an Outrun monster can follow when the scene's lifts failed to build: none</summary>
    sealed class NoLifts : ILiftNetwork
    {
        public static readonly NoLifts Instance = new NoLifts();

        public LiftLine nearestBoardable(double x, double y, double maxDist) => null;
        public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) => Array.Empty<LiftLine>();
        public double rideLength(LiftLine l) => LiftLine.rideLength(l);
        public Vec3 seatAt(LiftLine l, double up, Vec3 o) => o;
    }
}
