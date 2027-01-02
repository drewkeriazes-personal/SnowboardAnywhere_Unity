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
using SnowboardAnywhere.Game.Vfx;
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
        /// <summary>the other riders on the runs round the rider (Settings > Map and world > Other riders), made with the session</summary>
        public Crowd Crowd { get; private set; }
        CrowdView _crowdView;
        MateFlow _mates;
        /// <summary>the three fast locals (Settings > Map and world), made with the session</summary>
        public Mates Mates => _mates?.Mates;
        /// <summary>the run so far and the run card's summary, made with the session</summary>
        public RunStats RunStats { get; private set; }
        /// <summary>the map drop-in the next ride starts at (`spawn:&lt;slug&gt;`), [x, y, heading], or null</summary>
        public double[] SpawnPoint { get; private set; }
        /// <summary>the mode sims, made on their first ride (null before)</summary>
        public TimeTrial Trial => _modes.Trial;
        public Outrun Outrun => _modes.Outrun;
        /// <summary>Outrun's monsters, its eat sequence and the end card's line (the card null until the end)</summary>
        public Monsters Monsters => (_modes.OutrunView as OutrunView)?.Monsters;
        public MonsterEat Eat => (_modes.OutrunView as OutrunView)?.Eat;
        public string OutrunCard => _modes.OutrunCard;
        /// <summary>fixes every Outrun run's seed (tests, `-outrunSeed n`); null: a fresh seed each run, as TS</summary>
        public uint? OutrunSeed { get; set; }
        public bool Paused => _pause.open;
        /// <summary>the keyboard and pad while riding (null on the menu)</summary>
        public RideControls Controls => _controls;
        /// <summary>the session's recording, the replay viewer and the rewind</summary>
        public ReplayFlow Replays => _replays;
        /// <summary>the replay viewer is open or the rewind is held: the recording drives the rider</summary>
        public bool Replaying => _replays.ViewerOpen || _replays.Rewinding;
        internal bool OutrunRunning => _modes.OutrunRunning;
        /// <summary>the trial's courses while riding one (the map's course flags), else null</summary>
        internal IReadOnlyList<Course> TrialCourses => _modes.TrialCourses;
        /// <summary>the time trial gates are out (<see cref="RideModes.TrialsOn"/>)</summary>
        public bool TrialsOn => _modes.TrialsOn;
        /// <summary>the mode flow: which mode rides and what each key and frame does to it</summary>
        internal RideModes Modes => _modes;
        /// <summary>the out of bounds yeti and the monsters drawn for it, made with the session (null before)</summary>
        public YetiEgg Egg => _yeti?.egg;
        public Monsters YetiMonsters => _yeti?.monsters;
        /// <summary>the smoothed frame rate (Settings over the game shows it)</summary>
        public double Fps { get; private set; } = 60;

        /// <summary>one drawn frame into <see cref="Fps"/>, riding or paused (TS fps.tick in RideFrame and PausedState)</summary>
        public void CountFps(float dt)
        {
            if (dt > 0) Fps += (1 / dt - Fps) * Math.Min(1, dt * 2);
        }

        /// <summary>M, D-pad right on a pad, or the pause menu's Map: open the map</summary>
        internal event Action MapPressed;
        /// <summary>C cycled the camera to this one: Settings > Default camera takes it, so the next ride starts there (TS RidingState)</summary>
        internal event Action<CameraMode> CameraCycled;
        /// <summary>show this moment in the speed's gauge, not the rider's own</summary>
        internal void PoseGauge(GaugePose pose) => _rideHud.Pose = pose;
        CameraRig _seenRig;
        CameraMode _seenHome;
        /// <summary>the pause menu's Quit to main menu, and its Quit game</summary>
        internal event Action Quit, QuitGame;
        internal event Action<double[]> SpawnChanged;
        /// <summary>the replay viewer opened, whatever opened it</summary>
        internal event Action ReplayOpened;
        /// <summary>the line for a lift ride that is due a tip, or null (<see cref="RideHints.LiftTip"/>)</summary>
        internal Func<string> LiftTip { set => _rideHud.LiftTip = value; }
        /// <summary>a session's start showed Settings' one-time key layout note and cleared it: save the settings</summary>
        internal event Action KeysNoteShown { add => _rideHud.KeysNoteShown += value; remove => _rideHud.KeysNoteShown -= value; }

        readonly RideScene _scene;
        readonly Camera _cam;
        readonly Resort _resort;
        readonly FileSaveStore _saves;
        readonly Settings _settings;
        readonly Hud _hud;
        readonly PauseMenu _pause;
        readonly GameConfig _config;
        readonly HudStill _hudStill;
        readonly PerfRun _perf;
        readonly PipeStills _pipeStills;
        readonly PumpStills _pumpStills;
        readonly MateStills _mateStills;
        readonly FpStills _fpStills;
        readonly LiftFlow _lifts;
        readonly RideHud _rideHud;
        readonly RideOverlays _overlays;
        readonly ReplayFlow _replays;
        /// <summary>-inputView, read each frame (the dev console may change it)</summary>
        readonly AppArgs _args;
        /// <summary>the ride bindings: a copy of the committed asset, rebound from the settings</summary>
        readonly InputActionAsset _actions;
        RideControls _controls;
        InputLog _inputLog;
        /// <summary>the lens on the ride camera, whose worn lens the lightbar shows (null until first asked)</summary>
        GoggleLens _lens;
        readonly RideModes _modes;
        OutOfBoundsYeti _yeti;
        List<Course> _courses;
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
            _actions = UnityEngine.Object.Instantiate(actions);
            _config = config;
            _hudStill = args.HudStill;
            _perf = args.Perf;
            _pipeStills = args.PipeStills;
            _pumpStills = args.PumpStills;
            _mateStills = args.MateStills;
            _fpStills = args.FpStills;
            _args = args;
            OutrunSeed = args.OutrunSeed;
            _modes = new RideModes(this);
            scene.ModeCamera = _modes.AfterCamera;
            _lifts = new LiftFlow(_hud, settings, scene, () => _controls?.MutePad());
            _rideHud = new RideHud(_hud, settings, scene, cam);
            _overlays = new RideOverlays(_hud, settings, scene, cam);
            _replays = new ReplayFlow(scene, _hud, settings, cam, resort.Slug, shotsDir);
            _hud.onRetry = _modes.Restart;
            _hud.onExit = _modes.ToFreeRide;
            _pause.onAction = OnPause;
        }

        bool Metric => _settings.metric;

        /// <summary>
        /// the drop-in saved for this resort, if any, with -x -y -h over it; -parkTest's drop-in above its jumps over the saved
        /// one while neither -x nor -y is given, since a tester who asks for the jumps wants to start at them
        /// </summary>
        internal void LoadSpawn()
        {
            var o = RunOptions.Current;
            var s = _resort.Start;
            var park = o.X == null && o.Y == null ? _scene.ParkDropIn : null;
            SetSpawn(Spawn.Over(park ?? Spawn.Load(_saves, _resort.Slug), o.X, o.Y, o.H, s.X, s.Y, s.Heading));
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
            foreach (string at in new[] { "x", "y", "h" }) RunOptions.Current.Reset(at);
        }

        void SetSpawn(double[] s)
        {
            SpawnPoint = s;
            SpawnChanged?.Invoke(s);
        }

        /// <summary>the parks as built, for the other riders; null where no jump is</summary>
        ParkGround ParkPeople()
        {
            var furniture = _scene.Furniture;
            if (furniture == null) return null; // no jump or rail built, or the parks failed to build
            return ParkGround.Of(_resort.Pack.Features, _scene.Parks, _scene.ParkLines, Session.Ground,
                furniture.Signs, furniture.Edges, Session.Trees);
        }

        /// <summary>the session, made on the first ride, with the HUD's side of the news (TS HudEvents): toasts and the after-run card</summary>
        internal RideSession EnsureSession()
        {
            if (Session != null) return Session;
            Session = _scene.Session;
            var people = PeoplePlan.ModeOf(RunOptions.Current.People);
            var parks = ParkPeople();
            People = new StaticPeople(_resort.Pack, Session.Ground, Session.Colliders, mode: people)
            {
                GroundReady = _scene.Terrain.GroundReady,
                RoomAt = (x, y) => parks != null && !parks.Quiet(x, y) ? false : _scene.RoomBySigns(x, y),
                Model = RiderModelSetting,
            };
            Crowd = new Crowd(_resort.Pack.Features, Session.Ground, Session.Colliders.Collider, (uint)Environment.TickCount, parks)
            {
                Enabled = CrowdWanted, Density = CrowdDensitySetting,
                Fell = g => _scene.Puffs.Emit(g.X, g.Y, g.Z + 0.3, PuffBurst.Tumble),
            };
            _crowdView = CrowdView.Create(Crowd, null, _scene.Lifts); // and its riders seated on the lifts
            _crowdView.Model = RiderModelSetting;
            var passing = new CrowdSounds();
            _mates = new MateFlow(Session, Crowd.Lines, _scene, _cam, _hud,
                _mateStills != null ? MateStills.Seed : (uint)Environment.TickCount);
            SetMates();
            _scene.HearOthers = world => { passing.Step(Crowd.Riders, world); _mates.Hear(world); };
            _scene.LandmarkPassed += name => _hud.Toast(name, HudText.LandmarkMs); // TS HudEvents
            var r = Session.Rider;
            _ = new FallLog(r, line => UnityEngine.Debug.Log(line));
            _ = new LandingText(r, () => Metric, _hud.Toast);
            r.WashedOut += side => _hud.Toast(HudText.Washout(side), HudText.TrickMs);
            r.GrindEnded += g => { if (g.Distance >= 1) _hud.Toast(Grind.Name(g) + " " + Units.Distance(g.Distance, Metric), HudText.TrickMs); };
            r.PressEnded += p => _hud.Toast(
                HudText.PressToast(p.How, p.Dir, p.Time, p.Distance, p.Switch, p.From, Metric, _saves, _resort.Slug), HudText.PressMs);
            RunStats = new RunStats(_resort.Pack.Features, _saves) { onRunEnd = s => _hud.ShowRunCard(s, Metric) };
            _yeti = new OutOfBoundsYeti(Session, _scene.Boundary, _resort.Slug, _saves,
                _hud.Toast, _scene.Chase != null ? _scene.Chase.Audio : null, _scene.Puffs);
            RideSettings.From(_settings).ApplyTo(_yeti.egg, RunOptions.Current);
            _rideHud.Start(_resort.Pack, (x, y) => Session.Ground.groundHeight(x, y));
            _replays.Record(Session);
            Session.Steps.Reading = ReadStep;
            if (RunOptions.Current.InputLog is string folder)
                _inputLog = InputLog.Open(r, () => _controls != null ? _controls.Now : default, folder, UnityEngine.Debug.LogWarning);
            _scene.RecordingClock = () => _replays.Recording.t;
            return Session;
        }

        /// <summary>the mode RIDE rides in (the session made first)</summary>
        internal void Pick(Mode m) => _modes.Pick(m);

        /// <summary>riding: the devices read from here on</summary>
        internal void Enter() => _controls = new RideControls(_actions);

        /// <summary>the mode ended (the pause menu's Quit, Esc to the menu)</summary>
        internal void End() => _modes.End();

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

        /// <summary>the rider at the ride's start: the map drop-in if there is one, else the resort start</summary>
        internal void Place() => _modes.Place();

        /// <summary>T: to the nearest course start, while the gates are out and no Outrun runs (TS Modes.trialKey)</summary>
        public void TrialKey() => _modes.TrialKey();

        /// <summary>
        /// E pressed this frame as the ride frame's interact (board, skip), or the lift picker opened in a zone of two or
        /// more lifts (then false); the play mode tests press it here
        /// </summary>
        public bool Interact(bool pressed) => _lifts.Interact(pressed, OutrunRunning);

        /// <summary>the lift picker is open over the ride</summary>
        public bool LiftPicking => _lifts.Picking;

        /// <summary>F, or L3: Outrun's boost while a run is on (TS OutrunMode.boostKey)</summary>
        public void BoostKey() => _modes.BoostKey();

        /// <summary>Settings > Rider density (Normal until picked)</summary>
        CrowdDensity CrowdDensitySetting => _settings.str("riderDensity") switch
        {
            "few" => CrowdDensity.Few,
            "busy" => CrowdDensity.Busy,
            _ => CrowdDensity.Normal,
        };

        /// <summary>
        /// Other riders on, and not `-people off`. Nature mode (not in Unity yet) belongs here too, beside StaticPeople's
        /// hidden hook.
        /// </summary>
        bool CrowdWanted => _settings.on("otherRiders") && PeoplePlan.ModeOf(RunOptions.Current.People) != PeopleMode.Off;

        /// <summary>the three locals, with or without the crowd; a scripted run meets them only when it is about them</summary>
        void SetMates()
        {
            string meet = RunOptions.Current.Meet;
            Mates.Enabled = meet != null || _mateStills != null || (_settings.Mates && !_args.Scripted
                && PeoplePlan.ModeOf(RunOptions.Current.People) != PeopleMode.Off);
            Mates.Soon = meet != null || _mateStills != null;
            Mates.Only = Enum.TryParse<Mate>(meet, true, out var who) ? who : (Mate?)null;
            Mates.RiddenAs = MateLooks.Who(RiderBody.RiderLook.FromOutfit(_settings.Outfit).Model);
        }

        /// <summary>Settings > Rider model, which the crowd wears too; the plain body when you ride as one of the gear room's people</summary>
        RiderBody.RiderModel RiderModelSetting =>
            RiderBody.RiderPeople.Crowd(RiderBody.RiderLook.FromOutfit(_settings.Outfit).Model);

        /// <summary>the settings' ride half (TS applySettings): the rider's feel and stance, the trial's jump mode, the controls and their bindings</summary>
        public void ApplySettings(string what)
        {
            var ride = RideSettings.From(_settings);
            if (Session != null) ride.ApplyTo(Session.Rider, RunOptions.Current, Debug.LogWarning);
            if (_yeti != null) ride.ApplyTo(_yeti.egg, RunOptions.Current);
            var pad = DualSenseService.Feedback;
            pad.strength = ride.RumbleStrength;
            pad.triggers = ride.PadTriggers;
            pad.lightbar = ride.PadLightbar;
            _padExtras.Gyro = ride.Gyro;
            _padExtras.GyroSpeed = ride.GyroSpeed;
            _padExtras.InvertY = ride.InvertLookY;
            SetTrialMode(_modes.Trial, ride);
            if (People != null) People.Model = RiderModelSetting;
            if (Crowd != null)
            {
                Crowd.Enabled = CrowdWanted;
                if (Crowd.Density != CrowdDensitySetting) Crowd.Density = CrowdDensitySetting;
                _crowdView.Model = RiderModelSetting;
            }
            if (_mates != null) SetMates();
            _modes.SettingsChanged(what);
            if (_controls != null)
            {
                _controls.Dead = ride.StickDeadZone;
                _controls.TrigDead = ride.TriggerDeadZone;
                _controls.InvertSteer = ride.InvertSteer;
            }
            if (what == "init" || what == "keys" || what == "padKeys" || what == "reset") Bindings.Apply(_actions, _settings);
        }

        /// <summary>the jump mode, line assist and Challenge style a trial's bests are kept under; the trial may not exist yet</summary>
        static void SetTrialMode(TimeTrial trial, RideSettings ride) =>
            trial?.setMode(ride.JumpMode, ride.Assist(RunOptions.Current, Debug.LogWarning).Label, ride.Challenge);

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
                mode = _modes.Current, course = _modes.CourseId,
                replayBlocked = _replays.Blocked(OutrunRunning),
            };
            var trialMode = _modes.EnsureTrial();
            var trial = trialMode.Trial;
            foreach (var c in trialMode.All)
                info.courses.Add(new PauseCourse { id = c.id, name = c.name, length = c.length, best = trial.loadBest(c)?.time,
                    away = Geom2D.Length(c.start[0] - s.X, c.start[1] - s.Y) });
            var clock = _scene.Sky.Clock;
            _pause.dayHour = () => clock.OnPackSun ? (double?)null : clock.Hour(DateTime.UtcNow);
            _pause.Show(info);
        }

        void OnPause(PauseAction a, string arg)
        {
            _modes.Unpaused(Time.frameCount);
            switch (a)
            {
                case PauseAction.restart: _modes.Restart(); break;
                case PauseAction.map: MapPressed?.Invoke(); break;
                case PauseAction.quit: Quit?.Invoke(); break;
                case PauseAction.quitGame: QuitGame?.Invoke(); break;
                case PauseAction.freeride: case PauseAction.outrunStop: _modes.ToFreeRide(); break;
                case PauseAction.trial: _modes.RideCourse(arg); break;
                case PauseAction.outrunStart: _modes.RideOutrun(); break;
                case PauseAction.replay: OpenReplay(); break;
            }
        }

        /// <summary>one frame riding with this frame's keys (<see cref="RideModes.Frame"/>)</summary>
        internal void Frame(float dt) => _modes.Frame(dt, ReadKeys());

        /// <summary>
        /// One ride frame with this input (the play mode tests call it with scripted input), in TS RideFrame.update's order
        /// (<see cref="RideModes.Step"/>); LateUpdate runs the camera. <paramref name="interact"/> is E this frame.
        /// </summary>
        public void Step(double dt, Sim.Input input, bool interact = false) => _modes.Step(dt, input, interact);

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
            var outrun = _modes.Outrun;
            DualSenseService.Feedback.Update(dt, new PadFxFrame
            {
                rider = rider, riding = riding,
                monsterDist = outrun != null && outrun.running ? outrun.dist : double.PositiveInfinity,
                lens = Lenses.Swatch(_lens != null ? _lens.Worn : null),
            });
        }

        void FeedPadLook(float dt) => _scene.RideCamera.Pad = ReadPadLook(dt);

        /// <summary>
        /// The DualSense's tilt and touchpad swipe for this frame's camera (TS Controls.readPad's extras, read only while
        /// the native HID reports: TS's `gp.source === 'hid'`); the ride's camera and the menu's eye camera read it
        /// </summary>
        internal PadLook ReadPadLook(float dt)
        {
            var device = DualSenseService.Device;
            bool live = device != null && device.Live;
            if (live) device.ReadInput(_padReport);
            _padExtras.Frame(dt, live ? _padReport : null);
            return new PadLook((float)_padExtras.Dx, (float)_padExtras.Dy, _padExtras.Looking, _padExtras.Cycle);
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
            CountFps(dt);
            _hud.Tick(dt);
            _lifts.Tick(dt);
            var terrain = _scene.Terrain;
            var stats = new HudStats
            {
                fps = Fps, chunks = terrain.Built, triangles = terrain.Triangles, trees = (int)_scene.Trees.LiveTrees,
                camMode = _scene.Rig?.mode.ToString() ?? "chase", debug = RunOptions.Current.DebugHud,
                quiet = _rideHud.Quiet, snowApart = true, fpsApart = true,
                crowdOn = Crowd.Enabled, crowdTarget = Crowd.Target, crowdLive = Crowd.Riders.Count, crowdDrawn = _crowdView.Drawn,
            };
            _hud.Line(Session.Rider, RunStats, Metric, _rideT, stats);
            _hud.Prompt(_lifts.Prompt());
            var trial = TrialsOn ? _modes.Trial : null;
            var f = trial?.course?.finish;
            var finish = f == null ? default : WorldFrame.ToUnity(f[0], f[1], Session.Ground.groundHeight(f[0], f[1]) + 6);
            _hud.Trial(dt, trial, Metric, _cam, finish, trial != null && _scene.Trial != null ? _scene.Trial.HudGhost : default);
            var o = _modes.ModeOutrun;
            _hud.Outrun(o, Metric, _settings.KeysOf("boost"));
            // the end card: TS shows EATEN once the eat sequence is done, ESCAPED a moment in (OutrunMode.EndCard)
            if (o != null && !_hud.outrunCardOpen && _modes.OutrunCard != null)
                _hud.ShowOutrunCard(o, o.phase == OutrunPhase.caught);
            bool viewer = _replays.ViewerOpen;
            bool input = (_args.InputView || _settings.InputView) && !viewer;
            _hud.Fps(dt, _settings.on("showFps"), Fps, input);
            _hud.input.Update(input, _controls.Input, Gamepad.current,
                _controls.Dead, _controls.TrigDead);
            _hud.el.EnableInClassList("viewer", viewer);
            _rideHud.Frame(dt, RunStats, OutrunRunning, _modes.Eating, Replaying);
            _overlays.Frame(dt, _modes.Eating, Replaying);
        }

        public void Dispose()
        {
            DualSenseService.Feedback.Stop(); // TS Session dispose: motors and triggers off, the next session starts fresh
            _controls?.Dispose();
            _inputLog?.Dispose();
            _mates?.Dispose();
            UnityEngine.Object.Destroy(_actions);
        }
    }
}
