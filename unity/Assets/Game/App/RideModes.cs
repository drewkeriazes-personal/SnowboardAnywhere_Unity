using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride's mode flow (TS Modes, RidingState's keys and RideFrame.update's order): which mode rides, the trial
    /// attached beside it, the moves between modes, which key takes each frame, and the order of a ride frame. Plain C#
    /// over <see cref="IRideHost"/> and a <see cref="RideKeys"/> snapshot, so dotnet tests every transition; RideFlow,
    /// LiftFlow and MapFlow are its Unity side.
    /// </summary>
    sealed class RideModes
    {
        readonly IRideHost _host;
        RideMode _mode;
        TrialMode _trialMode;
        OutrunMode _outrunMode;
        readonly RestartHold _restartHold = new RestartHold();
        /// <summary>the last frame reached the riding keys, so a hold carries on (TS RidingState.exit resets it)</summary>
        bool _restartCounting;
        /// <summary>the frame the pause menu closed: its Esc or Options is not also a press that opens it again</summary>
        int _unpausedFrame = -1;
        /// <summary>Outrun picked with "or drop in from the map" starts once the map closes (TS outrun.afterMap)</summary>
        bool _outrunAfterMap;

        public RideModes(IRideHost host) => _host = host ?? throw new ArgumentNullException(nameof(host));

        IRide Ride => _host.Session;

        /// <summary>the mode sims, made on their first ride (null before)</summary>
        public TimeTrial Trial => _trialMode?.Trial;
        public Outrun Outrun => _outrunMode?.Outrun;
        /// <summary>Outrun's end card line (null until it is due)</summary>
        public string OutrunCard => _outrunMode?.EndCard;
        public IOutrunView OutrunView => _outrunMode?.View;
        public bool OutrunRunning => _mode is OutrunMode && Outrun.active;
        /// <summary>a chase is on or a trial's clock runs: another rider knocks nobody down then</summary>
        public bool OnTheClock => OutrunRunning || Trial?.state == TrialState.running;
        /// <summary>Outrun is the mode on the cards (its HUD panel shows), running or not</summary>
        public Outrun ModeOutrun => _mode is OutrunMode ? _outrunMode.Outrun : null;
        /// <summary>the eat sequence holds the rider</summary>
        public bool Eating => _outrunMode?.View.Eating == true;
        /// <summary>after the ride camera, the mode's own (RideScene.ModeCamera): true when it placed the camera</summary>
        public bool AfterCamera() => _mode != null && _mode.AfterCamera();
        /// <summary>
        /// the time trial gates are out: the Time trial mode rides, or Settings > Gameplay > Time trials is on in any mode
        /// (TS TimeTrialMode.on); then the trial runs alongside the mode
        /// </summary>
        public bool TrialsOn => _mode is TrialMode || (_mode != null && _host.TimeTrialsSetting);
        /// <summary>the trial's courses while riding one (the map's course flags), else null</summary>
        public IReadOnlyList<Course> TrialCourses => TrialsOn ? _trialMode.All : null;
        /// <summary>the mode on the cards; free with none</summary>
        public Mode Current => _mode is TrialMode ? Mode.trial : _mode is OutrunMode ? Mode.outrun : Mode.free;
        /// <summary>the course the trial mode rides, else null</summary>
        public string CourseId => (_mode as TrialMode)?.Course?.id;

        /// <summary>the trial mode, made on first ask (the pause menu lists its courses and bests)</summary>
        public TrialMode EnsureTrial() => _trialMode ??= _host.MakeTrial();

        /// <summary>Outrun, made on its first ride (or ahead of one that starts once the map closes)</summary>
        public OutrunMode EnsureOutrun() => _outrunMode ??= _host.MakeOutrun();

        /// <summary>the mode RIDE rides in (the session made first)</summary>
        public void Pick(Mode m)
        {
            _host.EnsureSession();
            _mode = m == Mode.trial ? EnsureTrial() : m == Mode.outrun ? EnsureOutrun() : (RideMode)new FreeRide();
            SyncTrials();
        }

        /// <summary>the mode ended (the pause menu's Quit, Esc to the menu)</summary>
        public void End()
        {
            _host.HidePause();
            _mode?.End(Ride);
            _mode = null;
            if (_trialMode?.Attached == true) _trialMode.Detach(Ride, "Quit");
            _host.YetiMoved();
            _host.EndRun();
        }

        /// <summary>the rider at the ride's start: the map drop-in if there is one, else the resort start</summary>
        public void Place()
        {
            _host.EndRun(); // a restart closes the run (it counts if it was a real one)
            _host.HideOutrunCard();
            var at = _host.Start();
            _host.YetiMoved(); // TS Modes.restart and interrupt: a teleport, and the yeti is left behind
            if (_mode is OutrunMode) _trialMode?.Trial.cancel("Outrun"); // TS OutrunMode.onStart
            _mode.Begin(Ride, at);
            SyncTrials();
            if (_mode is OutrunMode) _host.OutrunToast(OutrunToastText());
            _host.Placed();
        }

        /// <summary>R held, the run card's retry, the pause menu's Restart</summary>
        public void Restart()
        {
            _mode.End(Ride);
            _trialMode?.Trial.cancel("Restarted");
            Place();
        }

        /// <summary>
        /// leave the mode for Free ride (the pause menu's Free ride and Stop the chase); the gates and a run in progress
        /// stay while the Time trials setting keeps them out (TS Modes.freeRide)
        /// </summary>
        public void ToFreeRide()
        {
            if (!(_mode is TrialMode && _host.TimeTrialsSetting)) _mode.End(Ride);
            _mode = new FreeRide();
            SyncTrials();
        }

        /// <summary>the pause menu's Mode screen: a course to ride from its start</summary>
        public void RideCourse(string id)
        {
            _mode.End(Ride);
            _mode = EnsureTrial();
            _trialMode.Pick(id);
            Place();
        }

        /// <summary>the pause menu's Mode screen: Outrun from the start</summary>
        public void RideOutrun()
        {
            _mode.End(Ride);
            _mode = EnsureOutrun();
            Place();
        }

        /// <summary>
        /// the pause menu closed on <paramref name="frame"/>: that frame's Esc is the close, not a new open, and the
        /// button that closed it (Cross on Resume) is no riding press until let go (TS PausedState.exit)
        /// </summary>
        public void Unpaused(int frame)
        {
            _unpausedFrame = frame;
            _host.MutePad();
        }

        /// <summary>the trial attached exactly while the gates are out (it is the mode, or the setting is on)</summary>
        void SyncTrials()
        {
            if (Ride == null || _mode == null) return;
            if (TrialsOn) EnsureTrial().Attach(Ride);
            else if (_trialMode?.Attached == true) _trialMode.Detach(Ride, "Time trials off");
        }

        /// <summary>a setting changed (<paramref name="what"/> its key; "init", "reset" and the like for many)</summary>
        public void SettingsChanged(string what)
        {
            // TS TimeTrialMode.applySettings: turning them off ends a course picked in Mode too; SyncTrials detaches it
            if (what == "timeTrials" && !_host.TimeTrialsSetting && _mode is TrialMode) _mode = new FreeRide();
            SyncTrials();
        }

        /// <summary>T: to the nearest course start, while the gates are out and no Outrun runs (TS Modes.trialKey)</summary>
        public void TrialKey()
        {
            if (!TrialsOn || OutrunRunning) return;
            if (!_trialMode.ToNearest(Ride, _mode == _trialMode)) return;
            _host.Placed();
        }

        /// <summary>F, or L3: Outrun's boost while a run is on (TS OutrunMode.boostKey)</summary>
        public void BoostKey()
        {
            if (OutrunRunning) _outrunMode.Boost();
        }

        /// <summary>a map drop-in: the rider there, the new start saved; a trial start (<paramref name="course"/>) rides it</summary>
        public void DropIn(double x, double y, double h, Course course)
        {
            _host.SaveSpawn(x, y, h);
            _host.YetiMoved(); // TS modes.interrupt: a teleport, and the yeti is left behind
            if (course != null)
            {
                _mode.End(Ride);
                _mode = EnsureTrial();
                _trialMode.Pick(course.id);
                _mode.Begin(Ride, new StartPoint { X = x, Y = y, Heading = h });
            }
            else
            {
                if (TrialsOn) _trialMode.Trial.cancel("Moved"); // TS modes.interrupt
                if (_mode is FreeRide) _mode = new FreeRide(); // a restart comes back to this drop, not to an earlier GoTo
                Ride.Place(x, y, h, false);
            }
            _host.Placed();
        }

        /// <summary>
        /// the rider put down somewhere in Free ride (the What's new page): the run, the chase and the trial there were end. A
        /// restart comes back here for as long as this Free ride lasts; where the next ride starts is left alone, unlike a
        /// map drop-in
        /// </summary>
        public void GoTo(double x, double y, double h)
        {
            _host.EndRun();
            _host.HideOutrunCard();
            _host.YetiMoved();
            if (TrialsOn) _trialMode.Trial.cancel("Moved");
            ToFreeRide();
            _mode = new FreeRide(new StartPoint { X = x, Y = y, Heading = h });
            Ride.Place(x, y, h, false);
            _host.Placed();
        }

        /// <summary>the prepared Outrun from where the rider is (the map has closed)</summary>
        public void StartOutrunHere()
        {
            _trialMode?.Trial.cancel("Outrun"); // TS OutrunMode.onStart
            _host.YetiEnd();
            _outrunMode.StartHere(Ride);
            _mode = _outrunMode;
            SyncTrials();
            _host.OutrunToast(OutrunToastText());
        }

        /// <summary>TS OutrunMode.start's toast</summary>
        string OutrunToastText() => Outrun.baseMissing ? "Outrun: no base on this pack, so it is endless"
            : Outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive";

        /// <summary>"or drop in from the map" on the menu: the mode the ride starts in (an Outrun waits for the map to close)</summary>
        public Mode MapFromMenu(Mode m)
        {
            _outrunAfterMap = m == Mode.outrun;
            if (!_outrunAfterMap) return m;
            EnsureOutrun();
            return Mode.free;
        }

        /// <summary>
        /// the map closed (a drop in too): the button that closed it is no riding press until let go (TS MapState.exit),
        /// and an Outrun picked with it starts now
        /// </summary>
        public void MapClosed()
        {
            _host.MutePad();
            if (!_outrunAfterMap) return;
            _outrunAfterMap = false;
            StartOutrunHere();
        }

        /// <summary>
        /// a drop on the map; a flag drop wins: the trial for that course, and an Outrun picked from the menu no longer
        /// starts once the map closes (TS Modes.rideCourse ends the Outrun before it starts the trial)
        /// </summary>
        public void MapDrop(double x, double y, double h, Course course)
        {
            if (course != null) _outrunAfterMap = false;
            DropIn(x, y, h, course);
        }

        /// <summary>leaving the ride with the map open: no Outrun waits on it</summary>
        public void MapLeft() => _outrunAfterMap = false;

        /// <summary>
        /// One frame riding: the pause menu, the lift picker, the replay viewer and the rewind each take the whole frame
        /// while open; then Esc pauses and the map key opens the map; then the restart hold, T, boost, the replay and
        /// rewind keys, the piste lines, the strap and E; then the ride frame (not on the frame the restart fires), the
        /// HUD and the frame's end.
        /// </summary>
        public void Frame(float dt, in RideKeys keys)
        {
            _host.FrameStart();
            bool holding = _restartCounting;
            _restartCounting = false; // set again below only on a frame that reaches the riding keys
            if (_host.Paused)
            {
                _host.PadIdle(); // TS PausedState: every frame behind the menu
                _host.CountFps(dt); // Settings over the pause shows the paused game's live frame rate
                // Options or the PS button resumes, from Settings over the pause too (the pause closes it)
                if (keys.Start) { _host.HidePause(); Unpaused(keys.FrameCount); }
                return; // the ride stands still behind the menu
            }
            if (_host.LiftPicking)
            {
                // TS LiftPickState: the picker has the keys and the rider stands still under it
                _host.PickerKey(keys.Lift);
                _host.HudFrame(dt);
                return;
            }
            bool esc = keys.Start || keys.Escape;
            if (_host.ViewerOpen) { ViewerKeys(esc, keys, dt); return; }
            if (_host.Rewinding) { RewindKeys(esc, keys, dt); return; }
            if (esc && keys.FrameCount != _unpausedFrame && !_host.PickerFrame) { _host.OpenPause(); return; }
            if (keys.Map) { _host.OpenMap(); return; }
            bool restart = RestartFrame(dt, holding, keys.RestartHeld);
            if (keys.Trial) TrialKey();
            if (keys.Boost) BoostKey();
            // the replay viewer and the practice rewind freeze the sim and take the rest of this frame (TS states.go)
            if (keys.Replay && _host.ReplayBlocked(OutrunRunning) == null) { OpenReplay(); return; }
            if (_host.RewindWanted(keys.RewindHeld, OutrunRunning)) { _host.StartRewind(); return; }
            if (keys.Piste) _host.TogglePiste();
            if (_host.Strap(keys.Board, keys.Lift, keys.Boost, OutrunRunning)) Interrupt("Unstrapped");
            bool interact = _host.Interact(keys.Lift, OutrunRunning);
            if (_host.LiftPicking) { _host.HudFrame(dt); return; } // E opened the picker: it takes the rest of this frame
            _host.FeedPadLook(dt);
            if (!restart) Step(dt, _host.ReadInput(), interact); // the frame the hold fires places the rider and does not step
            _host.HudFrame(dt);
            _host.FrameEnd(dt);
        }

        /// <summary>
        /// R held for <see cref="RestartHold.Seconds"/> restarts the run, once per hold, with the ring filling meanwhile.
        /// <paramref name="holding"/>: the last frame counted too; else the hold starts again. True on the frame it fires.
        /// </summary>
        bool RestartFrame(float dt, bool holding, bool held)
        {
            if (!holding) _restartHold.Reset();
            _restartCounting = true;
            bool fired = _restartHold.Tick(dt, held);
            _host.RestartRing(_restartHold.Fill);
            if (fired) Restart();
            return fired;
        }

        /// <summary>
        /// One ride frame with this input, in TS RideFrame.update's order: unless the mode holds the rider (Outrun caught),
        /// the ride scene's frame and the run stats; then the pad, the mode's frame and the trial beside it, the yeti, the
        /// rider the mode holds; then the end of the frame (the sounds hear the hits, which are then cleared) and the people
        /// round the rider (TS people.maintain). <paramref name="interact"/> is E this frame (board a lift, skip to the top).
        /// </summary>
        public void Step(double dt, Input input, bool interact)
        {
            var ride = Ride;
            var rider = ride.Rider;
            // the ride, the trial's clock and its ghost, the chase and the stats slow together, by the slower of the two
            // (a lift stops his steps, which ease the grind's slowing out)
            dt *= Math.Min(ride.OnLift ? 1 : Grind.TimeScale(rider), _host.CameraTimeScale);
            rider.Boost = OutrunRunning && Outrun.boosting; // TS RideFrame.simulate: before the rider's steps
            _host.FovBoost(rider.Boost ? 12 : 0); // TS Modes.fovBoost
            bool held = _mode.HoldsRider;
            if (!held)
            {
                _host.Ride(dt, input, interact);
                if (!OutrunRunning) _host.CountRun(dt); // TS Modes.countsRunStats: not while an Outrun is on
            }
            else ride.Hold(dt); // TS's eaten drive runs no lift
            bool onLift = ride.OnLift;
            _host.FeedPad(dt, !held && !_host.Detached && !onLift && !rider.Unstrapped);
            ModesFrame(ride, dt, input.Tuck, onLift, held, !held && !onLift);
        }

        /// <summary>
        /// One frame behind the map (TS MapState's `hold` drive): the rider does not step, but a lift ride carries on and
        /// the run stats count as in a ride frame, or, caught, the eat holds the rider (TS's `eaten` drive runs no lift and
        /// counts nothing); then the modes run on as in a ride frame, so the chase, the eat and its card, the trial beside
        /// the mode and the yeti go on under the map (TS RideFrame.update runs modes.update whatever the drive). The map
        /// has the keys, so nothing tucks.
        /// </summary>
        public void MapFrame(double dt)
        {
            var ride = Ride;
            bool held = _mode != null && _mode.HoldsRider;
            if (held) ride.Hold(dt);
            else _host.Held(dt);
            if (_mode == null) return;
            if (!OutrunRunning) _host.CountRun(dt); // TS RUNS.hold counts the run stats (a caught rider is in an Outrun)
            ModesFrame(ride, dt, false, ride.OnLift, held, false);
        }

        /// <summary>
        /// the mode's frame and the trial beside it, the yeti, the rider the mode holds, then the end of the frame (the
        /// sounds hear the hits, which are then cleared) and the people round the rider (TS people.maintain). The crowd goes
        /// just before the end so its bumps are heard; <paramref name="live"/> only when the rider rode this frame.
        /// </summary>
        void ModesFrame(IRide ride, double dt, bool tuck, bool onLift, bool held, bool live)
        {
            _mode.Frame(ride, dt, tuck);
            if (_mode != _trialMode && TrialsOn) _trialMode.Frame(ride, dt, tuck); // TS Modes.order: free, outrun, trials
            _host.YetiFrame(dt, OutrunRunning, onLift, !_host.Detached && _host.RopeVisible, false);
            _mode.DrawHeld((float)dt);
            _host.HoldPowder(held || Eating);
            _host.CrowdFrame(dt, live);
            _host.EndFrame(dt);
            _host.MaintainPeople();
        }

        /// <summary>K, Create or the pause menu's Replay: the viewer opens and the trial run stops (TS modes.interrupt)</summary>
        public void OpenReplay()
        {
            Interrupt("Replay");
            _host.OpenViewer();
        }

        /// <summary>the viewer's frame: closed by Esc (or Options), K while it may open, or Circle; else its keys</summary>
        void ViewerKeys(bool esc, in RideKeys keys, float dt)
        {
            if (esc || (keys.Replay && _host.ReplayBlocked(OutrunRunning) == null) || keys.Back)
            {
                _host.CloseViewer();
                _host.HudFrame(dt);
                return;
            }
            _host.ViewerFrame(dt);
        }

        /// <summary>while the rewind is held; Esc lands where it got to, then pauses; letting go lands and rides on</summary>
        void RewindKeys(bool esc, in RideKeys keys, float dt)
        {
            if (esc || !_host.RewindWanted(keys.RewindHeld, OutrunRunning))
            {
                LandRewind();
                if (esc) _host.OpenPause();
                return;
            }
            _host.RewindFrame(dt);
        }

        /// <summary>the rewind let go: back on the snow at a recorded moment, the trial run stopped (TS rewindTo)</summary>
        public void LandRewind()
        {
            if (_host.LandRewind()) Interrupt("Rewound");
        }

        /// <summary>
        /// the rest of a frame under the recording (TS RideFrame's `recording` drive, modes frozen): no run stats, the
        /// trial's cancels and gates but not its clock, the yeti's chase ended, the pad not riding, the people kept round,
        /// then the HUD
        /// </summary>
        public void FrozenFrame(float dt)
        {
            var ride = Ride;
            _host.FovBoost(0);
            _host.FeedPad(dt, false);
            if (TrialsOn) _trialMode.Frame(ride, dt, false, frozen: true);
            _host.YetiFrame(dt, OutrunRunning, false, false, true);
            _host.CrowdFrame(dt, false);
            _host.EndFrame(dt);
            _host.MaintainPeople();
            _host.HudFrame(dt);
        }

        /// <summary>
        /// a replay, a rewind or an unstrap: a trial run stops; the yeti is left behind unless you only unstrapped (TS
        /// Modes.interrupt)
        /// </summary>
        void Interrupt(string why)
        {
            if (TrialsOn) _trialMode.Trial.cancel(why);
            if (why != "Unstrapped") _host.YetiMoved();
        }
    }
}
