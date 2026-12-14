using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.DualSense;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The ride (TS RideState and the app's half of RideFrame): the session on the ride scene, the mode on the cards
    /// (Modes.cs), the run stats, the static people round the rider, the HUD and the pause menu. Each ride frame is
    /// <see cref="Step"/>, in TS RideFrame.update's order.
    /// </summary>
    public sealed partial class RideFlow : IDisposable
    {
        /// <summary>made on the first ride (or map drop), kept for the next</summary>
        public RideSession Session { get; private set; }
        /// <summary>the static people round the rider, made with the session</summary>
        public StaticPeople People { get; private set; }
        /// <summary>the run so far and the run card's summary, made with the session</summary>
        public RunStats RunStats { get; private set; }
        /// <summary>the map drop-in the next ride starts at (`spawn:&lt;slug&gt;`), [x, y, heading], or null</summary>
        public double[] SpawnPoint { get; private set; }
        /// <summary>the mode sims, made on their first ride (null before)</summary>
        public TimeTrial Trial => _trialMode?.trial;
        public Outrun Outrun => _outrunMode?.outrun;
        /// <summary>Outrun's monsters, its eat sequence and the end card's line (the card null until the end)</summary>
        public Monsters Monsters => _outrunMode?.monsters;
        public MonsterEat Eat => _outrunMode?.eat;
        public string OutrunCard => _outrunMode?.card;
        /// <summary>fixes every Outrun run's seed (tests, `-outrunSeed n`); null: a fresh seed each run, as TS</summary>
        public uint? OutrunSeed { get; set; }
        public bool Paused => _pause.open;
        /// <summary>the keyboard and pad while riding (null on the menu)</summary>
        public RideControls Controls => _controls;
        /// <summary>the session's recording, the replay viewer and the rewind</summary>
        public ReplayFlow Replays => _replays;
        /// <summary>the replay viewer is open or the rewind is held: the recording drives the rider</summary>
        public bool Replaying => _replays.ViewerOpen || _replays.Rewinding;
        internal bool OutrunRunning => _mode is OutrunMode && Outrun.active;
        /// <summary>the trial's courses while riding one (the map's course flags), else null</summary>
        internal IReadOnlyList<Course> TrialCourses => TrialsOn ? _trialMode.all : null;
        /// <summary>
        /// the time trial gates are out: the Time trial mode rides, or Settings > Gameplay > Time trials is on in any mode
        /// (TS TimeTrialMode.on); then the trial runs alongside the mode
        /// </summary>
        public bool TrialsOn => _mode is TrialMode || (_mode != null && _settings.on("timeTrials"));
        /// <summary>the out of bounds yeti and the monsters drawn for it, made with the session (null before)</summary>
        public YetiEgg Egg => _yeti?.egg;
        public Monsters YetiMonsters => _yeti?.monsters;
        /// <summary>the smoothed frame rate (Settings over the game shows it)</summary>
        public double Fps { get; private set; } = 60;

        /// <summary>M, D-pad right on a pad, or the pause menu's Map: open the map</summary>
        internal event Action MapPressed;
        /// <summary>C cycled the camera to this one: Settings > Default camera takes it, so the next ride starts there (TS RidingState)</summary>
        internal event Action<CameraMode> CameraCycled;
        CameraRig _seenRig;
        CameraMode _seenHome;
        /// <summary>the pause menu's Quit</summary>
        internal event Action Quit;
        internal event Action<double[]> SpawnChanged;
        /// <summary>a session's start showed Settings' one-time key layout note and cleared it: save the settings</summary>
        internal event Action KeysNoteShown { add => _rideHud.KeysNoteShown += value; remove => _rideHud.KeysNoteShown -= value; }

        readonly RideScene _scene;
        readonly Camera _cam;
        readonly Resort _resort;
        readonly FileSaveStore _saves;
        readonly Settings _settings;
        readonly Hud _hud;
        readonly PauseMenu _pause;
        readonly SettingsScreen _settingsScreen;
        readonly GameConfig _config;
        readonly HudStill _hudStill;
        readonly PerfRun _perf;
        readonly LiftFlow _lifts;
        readonly RideHud _rideHud;
        readonly RideOverlays _overlays;
        readonly ReplayFlow _replays;
        /// <summary>-inputView, read each frame (the dev console may change it)</summary>
        readonly AppArgs _args;
        /// <summary>the ride bindings: a copy of the committed asset, rebound from the settings</summary>
        readonly InputActionAsset _actions;
        RideControls _controls;
        /// <summary>the lens on the ride camera, whose worn lens the lightbar shows (null until first asked)</summary>
        GoggleLens _lens;
        RideMode _mode;
        TrialMode _trialMode;
        OutrunMode _outrunMode;
        OutOfBoundsYeti _yeti;
        List<Course> _courses;
        int _unpausedFrame = -1;
        /// <summary>the ride's clock (s, the conditions hold)</summary>
        double _rideT;
        /// <summary>the DualSense's gyro look and touchpad swipe, and the report they read</summary>
        readonly PadExtras _padExtras = new PadExtras();
        readonly DsInput _padReport = new DsInput();

        internal RideFlow(Resort resort, RideScene scene, Camera cam, FileSaveStore saves, Settings settings, AppScreens screens,
            InputActionAsset actions, GameConfig config, AppArgs args, string shotsDir)
        {
            _resort = resort;
            _scene = scene;
            _cam = cam;
            _saves = saves;
            _settings = settings;
            _hud = screens.Hud;
            _pause = screens.Pause;
            _settingsScreen = screens.SettingsScreen;
            _actions = UnityEngine.Object.Instantiate(actions);
            _config = config;
            _hudStill = args.HudStill;
            _perf = args.Perf;
            _args = args;
            OutrunSeed = args.OutrunSeed;
            _lifts = new LiftFlow(_hud, settings, scene);
            _rideHud = new RideHud(_hud, settings, scene, cam);
            _overlays = new RideOverlays(_hud, settings, scene, cam);
            _replays = new ReplayFlow(scene, _hud, settings, cam, resort.Slug, shotsDir);
            _hud.onRetry = Restart;
            _hud.onExit = ToFreeRide;
            _pause.onAction = OnPause;
        }

        bool Metric => _settings.metric;
        JumpMode JumpMode => _settings.str("jumpMode") == "arcade" ? JumpMode.Arcade : JumpMode.Real;

        /// <summary>the drop-in saved for this resort, if any, with -x -y -h over it</summary>
        internal void LoadSpawn()
        {
            var o = GameOptions.Current;
            var s = _resort.Start;
            SetSpawn(Spawn.Over(Spawn.Load(_saves, _resort.Slug), o.X, o.Y, o.H, s.X, s.Y, s.Heading));
        }

        internal void ResetSpawn()
        {
            Spawn.Reset(_saves, _resort.Slug);
            ClearSpawnOptions(); // TS resetStart deletes x, y and h from the URL
            SetSpawn(null);
        }

        /// <summary>-x -y -h are a start the next ride takes until a drop-in or Reset to resort start replaces it</summary>
        static void ClearSpawnOptions()
        {
            foreach (string at in new[] { "x", "y", "h" }) GameOptions.Current.Reset(at);
        }

        void SetSpawn(double[] s)
        {
            SpawnPoint = s;
            SpawnChanged?.Invoke(s);
        }

        /// <summary>the session, made on the first ride, with the HUD's side of the news (TS HudEvents): toasts and the after-run card</summary>
        internal RideSession EnsureSession()
        {
            if (Session != null) return Session;
            Session = _scene.Session;
            var people = PeoplePlan.ModeOf(GameOptions.Current.People);
            People = new StaticPeople(_resort.Pack, Session.Ground, Session.Colliders, mode: people)
            {
                GroundReady = _scene.Terrain.GroundReady,
            };
            _scene.LandmarkPassed += name => _hud.Toast(name, HudText.LandmarkMs); // TS HudEvents
            var r = Session.Rider;
            r.TrickLanded += n => _hud.Toast(n, HudText.TrickMs);
            r.WashedOut += side => _hud.Toast(HudText.Washout(side), HudText.TrickMs);
            r.PressEnded += p => _hud.Toast(
                HudText.PressToast(p.How, p.Dir, p.Time, p.Distance, p.Switch, p.From, Metric, _saves, _resort.Slug), HudText.PressMs);
            RunStats = new RunStats(_resort.Pack.Features, _saves) { onRunEnd = s => _hud.ShowRunCard(s, Metric) };
            _yeti = new OutOfBoundsYeti(Session, _scene.Boundary, GameOptions.Current.YetiOdds ?? OutOfBounds.ODDS, _resort.Slug, _saves, _hud.Toast);
            _rideHud.Start(_resort.Pack, (x, y) => Session.Ground.groundHeight(x, y));
            _replays.Record(Session);
            return Session;
        }

        /// <summary>the mode RIDE rides in (the session made first)</summary>
        internal void Pick(Mode m)
        {
            EnsureSession();
            _mode = m == Mode.trial ? TrialFor() : m == Mode.outrun ? OutrunFor() : (RideMode)new FreeRide();
            SyncTrials();
        }

        /// <summary>riding: the devices read from here on</summary>
        internal void Enter() => _controls = new RideControls(_actions);

        /// <summary>the mode ended (the pause menu's Quit, Esc to the menu)</summary>
        internal void End()
        {
            _pause.Hide();
            _mode?.End(Session);
            _mode = null;
            if (_trialMode?.attached == true) _trialMode.Detach(Session, "Quit");
            _yeti?.egg.moved();
            RunStats?.end();
        }

        /// <summary>back on the menu: the devices let go, the HUD away</summary>
        internal void Leave()
        {
            _controls?.Dispose();
            _controls = null;
            _hud.Hide();
            ReleaseCursor();
        }

        /// <summary>
        /// The ride camera's mouse look lets go of the cursor (a click in free or first person camera locks it again), so
        /// a menu or the map over the ride can be clicked (TS PauseMenu.show exitPointerLock)
        /// </summary>
        internal static void ReleaseCursor() => UnityEngine.Cursor.lockState = CursorLockMode.None;

        /// <summary>the rider at the ride's start: the map drop-in if there is one, else the top of the start run</summary>
        internal void Place()
        {
            RunStats.end(); // a restart closes the run (it counts if it was a real one)
            _hud.HideOutrunCard();
            var s = _resort.Start;
            var at = SpawnPoint != null
                ? new StartPoint { x = SpawnPoint[0], y = SpawnPoint[1], heading = SpawnPoint[2] }
                : new StartPoint { x = s.X, y = s.Y, heading = Spawn.StartHeading(GameOptions.Current.H, s.Heading), groomed = s.Groomed };
            _yeti.egg.moved(); // TS Modes.restart and interrupt: a teleport, and the yeti is left behind
            if (_mode is OutrunMode) _trialMode?.trial.cancel("Outrun"); // TS OutrunMode.onStart
            _mode.Begin(Session, at);
            SyncTrials();
            if (_mode is OutrunMode) OutrunToast();
            _scene.OnPlaced();
        }

        void Restart()
        {
            _mode.End(Session);
            _trialMode?.trial.cancel("Restarted");
            Place();
        }

        /// <summary>
        /// leave the mode for Free ride (the pause menu's Free ride and Stop the chase); the gates and a run in progress
        /// stay while the Time trials setting keeps them out (TS Modes.freeRide)
        /// </summary>
        void ToFreeRide()
        {
            if (!(_mode is TrialMode && _settings.on("timeTrials"))) _mode.End(Session);
            _mode = new FreeRide();
            SyncTrials();
        }

        /// <summary>the trial attached exactly while the gates are out (it is the mode, or the setting is on)</summary>
        void SyncTrials()
        {
            if (Session == null || _mode == null) return;
            if (TrialsOn) TrialFor().Attach(Session);
            else if (_trialMode?.attached == true) _trialMode.Detach(Session, "Time trials off");
        }

        /// <summary>T: to the nearest course start, while the gates are out and no Outrun runs (TS Modes.trialKey)</summary>
        public void TrialKey()
        {
            if (!TrialsOn || OutrunRunning) return;
            if (!_trialMode.ToNearest(Session, _mode == _trialMode)) return;
            _scene.OnPlaced();
        }

        /// <summary>
        /// E pressed this frame as the ride frame's interact (board, skip), or the lift picker opened in a zone of two or
        /// more lifts (then false); the play mode tests press it here
        /// </summary>
        public bool Interact(bool pressed) => _lifts.Interact(pressed, OutrunRunning);

        /// <summary>the lift picker is open over the ride</summary>
        public bool LiftPicking => _lifts.Picking;

        /// <summary>F, or L3: Outrun's boost while a run is on (TS OutrunMode.boostKey; the whoosh waits for the chase sounds, #430)</summary>
        public void BoostKey()
        {
            if (OutrunRunning) Outrun.boost();
        }

        /// <summary>a map drop-in: the rider there, the new start saved; a trial start (<paramref name="course"/>) rides that course</summary>
        internal void DropIn(double x, double y, double h, Course course)
        {
            Spawn.Save(_saves, _resort.Slug, x, y, h);
            ClearSpawnOptions(); // TS writes the drop-in over x, y and h in the URL
            SetSpawn(new[] { x, y, h });
            _yeti.egg.moved(); // TS modes.interrupt: a teleport, and the yeti is left behind
            if (course != null)
            {
                _mode.End(Session);
                _mode = TrialFor();
                _trialMode.Pick(course.id);
                _mode.Begin(Session, new StartPoint { x = x, y = y, heading = h });
            }
            else
            {
                if (TrialsOn) _trialMode.trial.cancel("Moved"); // TS modes.interrupt
                Session.Place(x, y, h, false);
            }
            _scene.OnPlaced();
        }

        /// <summary>the prepared Outrun from where the rider is (the map has closed)</summary>
        internal void StartOutrunHere()
        {
            _trialMode?.trial.cancel("Outrun"); // TS OutrunMode.onStart
            _yeti.egg.end();
            _outrunMode.StartHere(Session);
            _mode = _outrunMode;
            SyncTrials();
            OutrunToast();
        }

        /// <summary>the settings' ride half (TS applySettings): the rider's feel and stance, the trial's jump mode, the controls and their bindings</summary>
        public void ApplySettings(string what)
        {
            if (Session != null)
            {
                var r = Session.Rider;
                r.PressMode = WireText.Parse<PressMode>(_settings.str("pressBalance") ?? "on");
                r.Goofy = _settings.str("stance") == "goofy";
                r.FallLine = Settings.FALL_LINE(_settings.str("fallLine"));
                r.JumpMode = JumpMode;
                r.Discipline = _settings.str("discipline") == "ski" ? Discipline.Ski : Discipline.Board;
            }
            var pad = DualSenseService.Feedback;
            pad.strength = _settings.rumbleStrength;
            pad.triggers = _settings.padTriggers;
            pad.lightbar = _settings.padLightbar;
            _padExtras.Gyro = _settings.on("padGyro");
            _padExtras.GyroSpeed = _settings.num("gyroSens");
            _padExtras.InvertY = _settings.on("invertLookY");
            _trialMode?.trial.setMode(JumpMode);
            // TS TimeTrialMode.applySettings: turning them off ends a course picked in Mode too
            if (what == "timeTrials" && !_settings.on("timeTrials") && _mode is TrialMode) _mode = new FreeRide(); // SyncTrials detaches it
            SyncTrials();
            if (_controls != null)
            {
                _controls.Dead = (float)_settings.num("padDead");
                _controls.TrigDead = (float)_settings.num("padTrigDead");
                _controls.InvertSteer = _settings.on("invertSteer");
            }
            if (what == "init" || what == "keys" || what == "padKeys" || what == "reset") Bindings.Apply(_actions, _settings);
        }

        /// <summary>Esc or Options / Start while riding: the pause menu over the ride, which stands still (TS PauseInfo)</summary>
        public void OpenPause()
        {
            ReleaseCursor();
            var s = Session.Rider;
            var info = new PauseInfo
            {
                resort = _resort.Name, place = RunStats.placeAt(s.X, s.Y), metric = Metric,
                run = RunStats.active ? (RunStats.time, RunStats.distance, RunStats.vertical, RunStats.topSpeed) : ((double, double, double, double)?)null,
                dayRuns = RunStats.day?.runs ?? 0, dayVertical = RunStats.day?.vertical ?? 0,
                mode = _mode is TrialMode ? Mode.trial : _mode is OutrunMode ? Mode.outrun : Mode.free, course = (_mode as TrialMode)?.course?.id,
                replayBlocked = _replays.Blocked(OutrunRunning),
            };
            var trial = TrialFor().trial;
            trial.setMode(JumpMode);
            foreach (var c in _courses)
                info.courses.Add(new PauseCourse { id = c.id, name = c.name, length = c.length, best = trial.loadBest(c)?.time,
                    away = Geom2D.Length(c.start[0] - s.X, c.start[1] - s.Y) });
            _pause.Show(info);
        }

        void OnPause(PauseAction a, string arg)
        {
            _unpausedFrame = Time.frameCount;
            switch (a)
            {
                case PauseAction.restart: Restart(); break;
                case PauseAction.map: MapPressed?.Invoke(); break;
                case PauseAction.quit: Quit?.Invoke(); break;
                case PauseAction.freeride: case PauseAction.outrunStop: ToFreeRide(); break;
                case PauseAction.trial: _mode.End(Session); _mode = TrialFor(); _trialMode.Pick(arg); Place(); break;
                case PauseAction.outrunStart: _mode.End(Session); _mode = OutrunFor(); Place(); break;
                case PauseAction.replay: OpenReplay(); break;
            }
        }

        TrialMode TrialFor() => _trialMode ??= new TrialMode(_resort.Slug,
            _courses ??= Courses.buildCourses(_resort.Pack.Features, ShippedContract.Value.Course),
            _resort.StartRun, _saves, OnTrialEvent, () => _scene.Driver.Tuck, _config.TrialRunUp, _scene.Trial);

        /// <summary>Outrun, made on its first ride (or ahead of one that starts once the map closes)</summary>
        internal OutrunMode OutrunFor() => _outrunMode ??= new OutrunMode(EnsureSession(), _scene.Lifts, _resort.Slug, _saves,
            OnOutrunEvent, OutrunOptions, OutrunSeed, _config.EscapedCardAfter);

        /// <summary>the trial's news: the HUD's panel (and a start's GO), a start's sound, then the rumble (TS's order)</summary>
        void OnTrialEvent(TrialEvent e, int candidates)
        {
            _hud.OnTrialEvent(e, candidates);
            if (e.kind == TrialEventKind.start) _scene.TrialStartCue();
            DualSenseService.Feedback.OnTrial(e);
        }

        void OnOutrunEvent(OutrunEvent e)
        {
            if (e.kind == OutrunEventKind.second) _hud.Toast(HudText.Second, HudText.SecondMs);
            DualSenseService.Feedback.OnOutrun(e);
        }

        OutrunConfig OutrunOptions()
        {
            var o = _settings.obj("outrun");
            return new OutrunConfig
            {
                difficulty = (OutrunDifficulty)Enum.Parse(typeof(OutrunDifficulty), o["difficulty"] as string ?? "normal"),
                escape = o["escape"] as string == "endless" ? Escape.endless : Escape.@base,
                gentle = o["gentle"] is bool g && g,
            };
        }

        /// <summary>TS OutrunMode.start's toast</summary>
        void OutrunToast() => _hud.Toast(Outrun.baseMissing ? "Outrun: no base on this pack, so it is endless"
            : Outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive", _config.OutrunToastMs);

        /// <summary>one frame riding: the pause and map keys, a restart or the ride frame with the devices' input, then the HUD</summary>
        internal void Frame(float dt)
        {
            _replays.Restore(); // a replayed pose a frame left behind never reaches the sim
            bool holding = _restartCounting;
            _restartCounting = false; // set again below only on a frame that reaches the riding keys
            _hud.restartRing.Update(null);
            var pad = Gamepad.current;
            bool start = Bindings.PausePressed(pad); // Options, or the PS button (TS PAUSE_BUTTONS)
            // the HUD steps back behind the menu (TS body.paused), and out of the replay viewer's photo
            _hud.el.style.visibility = Paused || _replays.TakingPhoto ? Visibility.Hidden : Visibility.Visible;
            if (Paused)
            {
                DualSenseService.Feedback.Idle(); // TS PausedState: no rumble, triggers off, every frame behind the menu
                if (start && !_settingsScreen.isOpen) { _pause.Hide(); _unpausedFrame = Time.frameCount; }
                return; // the ride stands still behind the menu
            }
            if (_lifts.Picking)
            {
                // TS LiftPickState: the picker has the keys (MenuNav) and the rider stands still under it
                _lifts.PickerKey(_controls.LiftPressed);
                HudFrame(dt);
                return;
            }
            var keys = Keyboard.current;
            bool esc = start || keys != null && keys.escapeKey.wasPressedThisFrame;
            if (_replays.ViewerOpen) { ViewerKeys(esc, pad, dt); return; }
            if (_replays.Rewinding) { RewindKeys(esc, dt); return; }
            if (esc && Time.frameCount != _unpausedFrame && !_lifts.PickerFrame) { OpenPause(); return; }
            // M, or D-pad right or a touchpad click on a pad (README), opens the map
            if (_controls.MapPressed) { MapPressed?.Invoke(); return; }
            bool restart = RestartFrame(dt, holding);
            if (_controls.TrialPressed) TrialKey();
            if (_controls.BoostPressed) BoostKey();
            // the replay viewer (K) and the practice rewind (hold) freeze the sim and take the rest of this frame (TS states.go)
            if (_controls.ReplayPressed && _replays.Blocked(OutrunRunning) == null) { OpenReplay(); return; }
            if (_replays.RewindWanted(_controls.RewindHeld, OutrunRunning)) { _replays.StartRewind(); return; }
            if (_controls.PistePressed) _scene.PisteLines = !_scene.PisteLines;
            StrapKeys();
            bool interact = Interact(_controls.LiftPressed);
            if (_lifts.Picking) { HudFrame(dt); return; } // E opened the picker: it takes the rest of this frame (TS states.go)
            FeedPadLook(dt);
            if (!restart) // the frame the hold fires places the rider and does not step
            {
                var input = _controls.Read(Session.Rider);
                _hudStill?.Drive(input);
                _perf?.Drive(input);
                Step(dt, input, interact);
            }
            HudFrame(dt);
            _hudStill?.Frame(_hud, Metric, dt);
            WatchCameraCycle();
        }

        /// <summary>
        /// One ride frame with this input (the play mode tests call it with scripted input), in TS RideFrame.update's order:
        /// unless the mode holds the rider (Outrun caught), the ride scene's frame (the lift ride or the rider's steps, and
        /// what follows the rider) and the run stats; then the mode's frame and the rider it holds; then the end of the frame
        /// (the sounds hear the hits, which are then cleared) and the people round the rider (TS people.maintain). LateUpdate
        /// runs the camera. <paramref name="interact"/> is E this frame (board a lift, skip to the top).
        /// </summary>
        public void Step(double dt, Sim.Input input, bool interact = false)
        {
            var rider = Session.Rider;
            rider.Boost = OutrunRunning && Outrun.boosting; // TS RideFrame.simulate: before the rider's steps
            _scene.FovBoost = rider.Boost ? 12 : 0; // TS Modes.fovBoost
            bool held = _mode.HoldsRider;
            if (!held)
            {
                _scene.Ride(dt, input, interact);
                if (!(_mode is OutrunMode)) RunStats.update(dt, Session.Rider, Session.OnLift); // TS Modes.countsRunStats
            }
            else Session.Hold(); // TS's eaten drive runs no lift
            bool onLift = Session.OnLift;
            FeedPad(dt, !held && !_scene.Detached && !onLift && !rider.Unstrapped);
            _mode.Frame(Session, dt, input.Tuck);
            if (_mode != _trialMode && TrialsOn) _trialMode.Frame(Session, dt, input.Tuck); // TS Modes.order: free, outrun, trials
            _yeti.Frame(rider, dt, OutrunRunning, onLift, !_scene.Detached && _scene.RopeVisible);
            _mode.DrawHeld(_scene.RiderBody, _cam, (float)dt);
            _scene.HoldPowder(held || Eat?.active == true);
            _scene.EndFrame(dt);
            People.Maintain(Session.Rider.X, Session.Rider.Y);
        }

        /// <summary>
        /// The controller's rumble, lightbar and triggers for this frame (TS RideFrame.simulate's padFx.update): the ride
        /// frame after the rider's steps, and the menu and the map with <paramref name="riding"/> false (TS runs its frame
        /// there with the physics off). Riding is on the board on the snow: not held by the mode, not in free fly, strapped in.
        /// </summary>
        internal void FeedPad(double dt, bool riding)
        {
            var rider = _scene.Session?.Rider;
            if (rider == null) return;
            if (_lens == null) _lens = _cam.GetComponent<GoggleLens>();
            var outrun = _outrunMode?.outrun;
            DualSenseService.Feedback.Update(dt, new PadFxFrame
            {
                rider = rider, riding = riding,
                monsterDist = outrun != null && outrun.running ? outrun.dist : double.PositiveInfinity,
                lens = Lenses.Swatch(_lens != null ? _lens.Worn : null),
            });
        }

        /// <summary>
        /// The DualSense's tilt and touchpad swipe for this frame's camera (TS Controls.readPad's extras, read only while
        /// the native HID reports: TS's `gp.source === 'hid'`)
        /// </summary>
        void FeedPadLook(float dt)
        {
            var device = DualSenseService.Device;
            bool live = device != null && device.Live;
            if (live) device.ReadInput(_padReport);
            _padExtras.Frame(dt, live ? _padReport : null);
            _scene.RideCamera.Pad = new PadLook((float)_padExtras.Dx, (float)_padExtras.Dy, _padExtras.Looking, _padExtras.Cycle);
        }

        /// <summary>
        /// The rig's home moves only when C cycles to a camera other than free fly (<see cref="CameraRig.Frame"/>), so a new
        /// home is the pick to save. A new rig (a new resort) starts from the setting and is only recorded.
        /// </summary>
        void WatchCameraCycle()
        {
            var rig = _scene.Rig;
            if (rig == null) return;
            if (rig == _seenRig && rig.home != _seenHome) CameraCycled?.Invoke(rig.home);
            _seenRig = rig;
            _seenHome = rig.home;
        }

        /// <summary>
        /// the HUD after the frame (TS RideFrame.draw's hudLine, the modes' hud(), the input display, the press meter, the
        /// key hints and the horizon labels); the play mode tests call it after <see cref="Step"/>
        /// </summary>
        public void HudFrame(float dt)
        {
            _rideT += dt;
            if (dt > 0) Fps += (1 / dt - Fps) * Math.Min(1, dt * 2);
            _hud.Tick(dt);
            _lifts.Tick(dt);
            var terrain = _scene.Terrain;
            var stats = new HudStats
            {
                fps = Fps, chunks = terrain.Built, triangles = terrain.Triangles, trees = (int)_scene.Trees.LiveTrees,
                camMode = _scene.Rig?.mode.ToString() ?? "chase", debug = GameOptions.Current.DebugHud,
            };
            _hud.Line(Session.Rider, RunStats, Metric, _rideT, stats);
            _hud.Prompt(_lifts.Prompt());
            var trial = TrialsOn ? _trialMode.trial : null;
            var f = trial?.course?.finish;
            var finish = f == null ? default : WorldFrame.ToUnity(f[0], f[1], Session.Ground.groundHeight(f[0], f[1]) + 6);
            _hud.Trial(dt, trial, Metric, _cam, finish, trial != null && _scene.Trial != null ? _scene.Trial.HudGhost : default);
            var o = _mode is OutrunMode ? _outrunMode.outrun : null;
            _hud.Outrun(o, Metric, _settings.KeysOf("boost"));
            // the end card: TS shows EATEN once the eat sequence is done, ESCAPED a moment in (OutrunMode.card)
            if (o != null && !_hud.outrunCardOpen && _outrunMode.card != null)
                _hud.ShowOutrunCard(o, o.phase == OutrunPhase.caught);
            bool viewer = _replays.ViewerOpen;
            _hud.input.Update((_args.InputView || _settings.inputView) && !viewer, _controls.Input, Gamepad.current);
            _rideHud.Frame(dt, OutrunRunning, Eat?.active == true);
            _overlays.Frame(dt, Eat?.active == true, Replaying);
        }

        public void Dispose()
        {
            DualSenseService.Feedback.Stop(); // TS Session dispose: motors and triggers off, the next session starts fresh
            _controls?.Dispose();
            UnityEngine.Object.Destroy(_actions);
        }
    }
}
