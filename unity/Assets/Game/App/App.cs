using System;
using System.Collections;
using System.Net.Http;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.UI.Picker;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>FirstRun: no resort to load; Map: the full map over the ride, the rider held still (TS MapState)</summary>
    public enum AppState { FirstRun, Menu, Ride, Map }

    /// <summary>
    /// The game's composition root, the one component in Main.unity (TS Game.ts with AttractState and RideState). Start
    /// opens the player's profile and the resort (else the first-run screen), builds the camera, the production ride
    /// scene, the settings and the screens, and hands each system what it needs; Update runs the state on screen
    /// (<see cref="MenuFlow"/>, <see cref="RideFlow"/>, <see cref="MapFlow"/>) and LateUpdate the ride scene's camera and
    /// world. Picking another resort reloads the scene into it (<see cref="NextPack"/>, as TS reloads with ?pack=).
    /// </summary>
    public sealed class App : MonoBehaviour
    {
        // set by MainScene.Build
        [SerializeField] GameConfig _config;
        [SerializeField] GameAssets _assets;

        /// <summary>the resort the picker chose: Start loads it instead of the last one ridden</summary>
        public static string NextPack { get; set; }
        /// <summary>the catalog and downloads' client (the play mode tests swap in a fake)</summary>
        public static HttpClient Http { get; set; } = new HttpClient();
        /// <summary>set by tests before Main.unity loads, so the App never touches the player's settings, saves or packs</summary>
        public static bool TestProfile { get; set; }
        /// <summary>a test profile's account for the build watch; null (the default) leaves a test without one</summary>
        public static IAccount TestAccount { get; set; }

        public AppState State { get; private set; }
        public string PackSlug => _resort?.Slug;
        public FileSaveStore Saves => _profile.Saves;
        public Settings Settings { get; private set; }
        public RideScene Scene { get; private set; }
        public MainMenu Menu => _menu?.Menu;
        public AttractGhosts Ghosts => _menu?.Ghosts;
        public Hud Hud => _screens?.Hud;
        public SettingsScreen SettingsScreen => _screens?.SettingsScreen;
        public PauseMenu Pause => _screens?.Pause;
        public RideFlow Rides { get; private set; }
        internal SettingsFlow SettingsFlow => _settings;
        /// <summary>a setting changed outside the Settings screen (the play mode tests): saved and applied as the screen does</summary>
        public void SettingChanged(string what) => _settings?.Changed(what);
        internal MenuFlow MenuFlow => _menu;
        internal GearRoom Gear => _gear;
        internal FunFlow Fun => _fun;
        public MapScreen Map => _maps?.Screen;
        public MiniMap Minimap => _maps?.Mini;
        /// <summary>the minimap for this ride frame (Update, after the ride's frame)</summary>
        public void DrawMinimap() => _maps?.MiniFrame();
        /// <summary>the first-run screen, when there was no resort to load (else null)</summary>
        public FirstRun FirstRun => _firstRun?.Screen;

        AppArgs _args;
        GameOptions _options;
        /// <summary>-cam eye holds the menu's eye camera (the menu away)</summary>
        bool _eyeHeld;
        EyeFlow _eye;
        UserProfile _profile;
        Resort _resort;
        UiPanel _panel;
        AppScreens _screens;
        MenuFlow _menu;
        MapFlow _maps;
        SettingsFlow _settings;
        GameDisplay _display;
        GearRoom _gear;
        FunFlow _fun;
        FirstRunFlow _firstRun;
        /// <summary>the game's own update, before anything opens; null after a resort switch</summary>
        UpdateFlow _update;
        bool _opened;
        ResortPicker _picker;
        ReleaseToasts _releases;
        /// <summary>the catalog the menu's version line was last written from</summary>
        Catalog _versionFrom;
        MusicFlow _music;
        ResortBuilds _builds;
        AccountPanel _account;
        AccountLine _accountLine;

        /// <summary>-quitAfter's cap on the wait for the menu: past it the run quits with exit code 1</summary>
        public const float MenuLiveCapSeconds = 180;
        bool _menuWentLive;

        /// <summary>this load's steps; a resort switch reloads the scene and counts from the reload</summary>
        LoadLog _load;

        void Awake()
        {
            bool launch = NextPack == null;
            _load = new LoadLog(launch ? Time.realtimeSinceStartupAsDouble * 1000 : 0);
            if (launch) _load.Add("engine start", 0); // Unity's boot and splash, up to the first script
            ApplyMute();
            if (RunOptions.Current.QuitAfter != null) StartCoroutine(QuitIfMenuNeverLive());
        }

        IEnumerator QuitIfMenuNeverLive()
        {
            yield return new WaitForSecondsRealtime(MenuLiveCapSeconds);
            if (_menuWentLive) yield break;
            Debug.LogError($"App: menu never went live within {MenuLiveCapSeconds} s");
            Application.Quit(1);
        }

        /// <summary>-quitAfter: the seconds count from the menu going live, so a slow load cannot cut the run short</summary>
        IEnumerator QuitAfterMenuLive(double seconds)
        {
            _menuWentLive = true;
            yield return new WaitForSecondsRealtime((float)seconds);
            Debug.Log($"App: -quitAfter {seconds} s after the menu went live, quitting");
            Application.Quit();
        }

        void Start()
        {
            // a resort switch reloads the scene into Start again: the update and its toast are the launch's alone
            _update = NextPack == null ? new UpdateFlow(TestProfile, _assets) : null;
            if (_update == null || !_update.Waiting) Open();
        }

        /// <summary>the profile, the resort and everything over it, or the first-run screen</summary>
        void Open()
        {
            _opened = true;
            var cfg = _config != null ? _config : ScriptableObject.CreateInstance<GameConfig>();
            double opening = _load.NowMs;
            _options = RunOptions.Current;
            _args = new AppArgs(_options, cfg.MenuStillAt);
            // a measured run rides the default settings and saves nothing, as a test does
            _profile = new UserProfile(TestProfile || _args.Scripted, cfg.PacksDir, Http);
            _display = UnityWindow.Open(_profile.Saves, players: !TestProfile && !_args.Scripted && !_args.AnyStill);
            string asked = RunOptions.Current.Pack; // "" when the command line names none
            string slug = _profile.PickResort(NextPack ?? (asked.Length > 0 ? asked : null), cfg.DefaultPack);
            if (!Resort.TryOpen(_profile.Packs, slug, out _resort, out string error))
            {
                ShowFirstRun(error, gameObject);
                return;
            }
            _profile.Ridden(slug);
            _load.Add("open the resort", opening);
            string building = "camera";
            try
            {
                var cam = _assets.NewCamera();
                building = "ride scene";
                Audio.MusicPlayer.BundleRoot = System.IO.Path.Combine(_profile.Dir, MusicBundle.Folder); // before the scene's music picks its folder
                Scene = RideScene.Build(_resort.Stream, cam, _assets.Ride, RunOptions.Current, _load);
                double menu = _load.NowMs;
                building = "menu";
                Settings = _profile.LoadSettings(RunOptions.Current, _args.AnyStill);
                Settings.Display = _display;
                _args.Perf?.Preset(Settings);
                var local = _profile.Packs.Local();
                var status = local.TryGetValue(slug, out var mine) ? mine.status : null;
                // a test, a still or a perf run keeps no menu still, so what it shows never depends on an earlier run
                string keepDir = TestProfile || _args.AnyStill || _args.Scripted ? null : _profile.Dir;
                _menu = new MenuFlow(_resort, local.Count, status, Settings, cam, Scene, _args.MenuStill, _load, keepDir);
                _screens = new AppScreens(Settings, _profile, what => _settings.Changed(what));
                Rides = new RideFlow(_resort, Scene, cam, _profile.Saves, Settings, _screens, _assets.Actions, cfg, _args,
                    System.IO.Path.Combine(_profile.Dir, "shots"));
                _maps = new MapFlow(_resort, Rides, Scene, cam, Settings);
                _screens.Hud.SetMinimap(_maps.Mini.el);
                _builds = NewBuilds();
                _picker = new ResortPicker(_profile.Packs, _profile.Saves, slug, SwitchResort, builds: _builds,
                    update: () => _releases.Update());
                _panel = new UiPanel(gameObject, _args.AnyStill, cam);
                _screens.Stack(_panel, _menu.Menu.el, _maps.Screen.el);
                _eye = new EyeFlow(Scene, _screens.Hud, Settings, _menu, _panel.Root, slug, _resort.Name, _resort.Pack.Dir,
                    System.IO.Path.Combine(_profile.Dir, "shots"));
                _settings = new SettingsFlow(Settings, _profile, _panel, Scene, _menu.Menu, _screens, Rides);
                _settings.OutfitApplied = () => Ghosts?.Dress(Settings);
                _gear = new GearRoom(this, _panel, _screens, cam, _settings, () => Menu.Picture,
                    () => _maps.Picture(1152, 768), _resort.Name);
                _fun = new FunFlow(this, _resort, _maps, _settings);
                Rides.Replays.TakeSaved += take => Ghosts?.Add(take); // -debug's L: the new take rides behind the menu at once
                _menu.Menu.el.Add(_picker.el);
                MountAccount();
                _releases = new ReleaseToasts(_profile.Packs, _screens.Toasts, _profile.Saves, () => PackSlug, SwitchResort);
                _releases.Installed += _ => _picker.Reload();
                if (_builds != null) _builds.Watch.Changed += (all, changes) => _releases.Changed(changes);
                ShowVersion();
                // a still or a measured run asks no catalog: what it shows never depends on what is published
                if (!_args.AnyStill && !_args.Scripted) _ = _releases.CheckStale();
                _music = new MusicFlow(_profile.Saves, _screens.Toasts, Scene.Music, Http);
                _screens.SettingsScreen.musicDownload = _music.DownloadAndStatus;
                _screens.SettingsScreen.musicStatus = _music.Status;
                _music.Offer();
                _update?.Tell(_screens.Toasts);
                Wire();
                _options.Changed += OnOption;
                _load.Add("menu and screens", menu);
                _load.Timed("apply settings", () => _settings.Apply("init"));
                EnterMenu();
            }
            catch (Exception e)
            {
                Debug.LogError($"App: the {building} failed to build for {slug}; showing the resort picker instead.\n{e}");
                TearDown();
                // a fresh host: the failed menu's UIDocument may still be on this object until the frame ends
                string why = $"{_resort.Name} did not start: the {building} failed to build ({e.Message}). Pick a resort to try again.";
                ShowFirstRun(why, new GameObject("Resort picker"));
            }
        }

        /// <summary>the first-run screen and its resort picker: no resort to load, or the resort failed to build</summary>
        void ShowFirstRun(string error, GameObject host)
        {
            State = AppState.FirstRun;
            _builds = NewBuilds();
            _firstRun = new FirstRunFlow(host, _assets, _profile, SwitchResort, error, _args, _builds);
        }

        /// <summary>
        /// The account line in the menu's corner and the panel it opens over the cards. A test or a still gets an account
        /// that never signs in (no request, no saved session; Sign in shows off), so what it shows never depends on the PC.
        /// </summary>
        void MountAccount()
        {
            IAccountService account = TestProfile || _args.AnyStill ? FirebaseAccount.Unavailable("") : Accounts.Accounts.Service;
            _account = new AccountPanel(account);
            _menu.Menu.el.Add(_account.el);
            _accountLine = new AccountLine(_menu.Menu.account, account, OpenAccount);
        }

        /// <summary>the account panel, in place of the resort picker (one pop-up over the cards at a time, as TS)</summary>
        public void OpenAccount()
        {
            _picker.Close();
            _account.Open();
        }

        /// <summary>
        /// The maintainer's resort search, Build it and build watch, over the Build it service on this PC
        /// (<c>SBA_BUILDIT_URL</c>, else its default port). Null in a still, and in a test not given a
        /// <see cref="TestAccount"/>, which never ask the account or the service. The watch asks nothing until a
        /// maintainer is signed in.
        /// </summary>
        ResortBuilds NewBuilds()
        {
            if (_args.AnyStill || (TestProfile && TestAccount == null)) return null;
            IAccount account = TestProfile ? TestAccount : Accounts.Accounts.Service;
            var client = new BuildItClient(Http, Environment.GetEnvironmentVariable("SBA_BUILDIT_URL"));
            var watch = new BuildWatch(account, client, log: Debug.LogException);
            watch.Start();
            return new ResortBuilds(account, client, watch, log: Debug.LogException);
        }

        /// <summary>what a failed start made: the screens and every other root object (the camera, the ride scene)</summary>
        void TearDown()
        {
            DisposeSystems();
            Scene = null;
            Rides = null;
            _menu = null;
            _panel = null;
            _releases = null;
            _music = null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root != gameObject) Destroy(root);
            foreach (var doc in GetComponents<UnityEngine.UIElements.UIDocument>()) Destroy(doc);
        }

        /// <summary>what each system tells the others: the menu's buttons, the ride's and the map's transitions, the stills</summary>
        void Wire()
        {
            var m = _menu.Menu;
            m.Ride += OnRide;
            m.Map += RideFromMap;
            m.ResetStart += Rides.ResetSpawn;
            m.OpenGear += OpenGear;
            Pause.openGear = OpenGear;
            m.OpenFun += OpenFun;
            Pause.openFun = OpenFun;
            m.ChangeResort += () => { _account.Close(); _picker.Toggle(); };
            Rides.SpawnChanged += s => m.SetStart(MenuInfo.StartLine(_resort.Pack.Meta), s != null);
            Rides.LoadSpawn();
            Rides.MapPressed += () => OpenMap();
            Rides.Quit += BackToMenu;
            Rides.QuitGame += Application.Quit;
            m.QuitGame += Application.Quit;
            _maps.Closed += () => State = AppState.Ride;
            _menu.Live += () =>
            {
                _fun.Loaded();
                _args.LoadFrames?.Live();
                if (RunOptions.Current.QuitAfter is double seconds && !_menuWentLive) StartCoroutine(QuitAfterMenuLive(seconds));
                if (_args.MapStillDir != null) StartCoroutine(_maps.Stills(_args.MapStillDir, () => RideFromMap(Mode.free)));
                if (_args.MenuPicker) _picker.Open();
                if (_options.Accounts) OpenAccount();
                if (_args.HudStill is { } h) { m.Pick(h.mode); OnRide(h.mode); }
                if (_args.Perf is { } perf) StartCoroutine(perf.Run(this));
                if (_args.PipeStills is { } pipe) StartCoroutine(pipe.Run(this));
                if (_args.PumpStills is { } pump) StartCoroutine(pump.Run(this));
                if (_args.MateStills is { } mates) StartCoroutine(mates.Run(this));
                if (_args.FpStills is { } fp) StartCoroutine(fp.Run(this));
                if (_args.GaugeStills is { } gauge) StartCoroutine(gauge.Run(this));
                if (_args.GearStill is { } gear) StartCoroutine(gear.Run(this));
                if (_args.YetiStills is { } yeti) StartCoroutine(yeti.Run(this));
                HoldEyeOption();
            };
        }

        /// <summary>the gear room, over the live menu or a paused ride; Done comes back to the same place</summary>
        public void OpenGear()
        {
            if (State == AppState.Menu && !Menu.ready)
            {
                Menu.Note("The gear room opens once the resort has loaded.");
                return;
            }
            if (State != AppState.Menu && !Rides.Paused) return;
            _picker.Close();
            _account.Close();
            _fun.Did(FunDoes.Gear);
            _gear.Enter();
        }

        /// <summary>the What's new page, over the menu or a paused ride</summary>
        public void OpenFun()
        {
            _picker.Close();
            _account.Close();
            _fun.Open();
        }

        /// <summary>the resort picker over the main menu's cards</summary>
        internal void OpenPicker()
        {
            _account.Close();
            _picker.Open();
        }

        /// <summary>ride another resort: the scene reloads into it</summary>
        public void SwitchResort(string slug)
        {
            NextPack = slug;
            // TS drops the drop-in position with the pack it was on (MainMenu.ts, FirstRun.ts, ReleaseToast.ts)
            foreach (string at in new[] { "x", "y", "h" }) _options?.Reset(at);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>the pack's version on the menu, against the last catalog read (none yet, or offline: the version alone)</summary>
        void ShowVersion()
        {
            _versionFrom = _profile.Packs.catalog;
            _profile.Packs.Local().TryGetValue(PackSlug, out var pack);
            Menu.SetVersion(ResortRows.VersionLine(pack, _versionFrom, _profile.Packs.formats));
        }

        /// <summary>RIDE: the ride in the mode on the cards</summary>
        internal void OnRide(Mode m)
        {
            Rides.Pick(m);
            State = AppState.Ride;
            _releases.Riding(true);
            _picker.Close();
            _account.Close();
            _fun.Sheet.Close(); // a RIDE pressed while loading goes with the page up
            _menu.Leave();
            Rides.Enter();
            _settings.Apply("ride");
            Rides.Place();
        }

        /// <summary>"or drop in from the map": the ride, with the map open over it (as TS Modes.fromMenu)</summary>
        void RideFromMap(Mode m)
        {
            OnRide(_maps.FromMenu(m));
            OpenMap(fromMenu: true);
        }

        /// <summary>M while riding (or the menu's map link, <paramref name="fromMenu"/>): the map over the ride</summary>
        public void OpenMap(bool fromMenu = false)
        {
            if (State != AppState.Ride) return;
            State = AppState.Map;
            Hud.Prompt(""); // TS ContextPrompt: none over the map
            Hud.Labels(null, false, false); // the map and the mountain view draw their own peaks
            RideFlow.ReleaseCursor();
            _maps.Open(fromMenu);
        }

        /// <summary>the pause menu's Quit (and the play mode tests): end the mode and go back to the menu</summary>
        public void BackToMenu()
        {
            Rides.End();
            Scene.HoldNight(false);
            _maps.Close();
            EnterMenu();
        }

        void EnterMenu()
        {
            State = AppState.Menu;
            _releases.Riding(false);
            Rides.Leave();
            _menu.Enter();
            _eye.Form.Close();
            _eyeHeld = false;
            if (Menu.ready) HoldEyeOption();
        }

        /// <summary>
        /// -cam eye (TS ?cam=eye): the menu's eye camera held at -x -y -h -pitch -fov -eye, by default -spot's view (in the
        /// Editor, with no -x or -y) else the resort's start and TS's pitch 0, fov 75, 1.7 m (Session.ts). TS opens straight
        /// at it; here it holds the view on the menu (the perf run's way), and a ride in progress keeps riding until the next
        /// menu. Its keys move it from there (<see cref="EyeFlow"/>); a changed option puts it back where the options say.
        /// </summary>
        void HoldEyeOption()
        {
            if (_options.Cam != CamOption.Eye) return;
            var start = _resort.Start;
            var pose = EyeFlow.SpotPose() ?? new EyePose
            {
                x = start.X, y = start.Y, h = start.Heading * 180 / Math.PI, pitch = 0, fov = 75, eye = 1.7,
            };
            pose.id = "cam";
            pose.x = _options.X ?? pose.x;
            pose.y = _options.Y ?? pose.y;
            pose.h = _options.H ?? pose.h;
            pose.pitch = _options.Pitch ?? pose.pitch;
            pose.fov = _options.Fov ?? pose.fov;
            pose.eye = _options.Eye ?? pose.eye;
            _eye.Pose = pose;
            _menu.HoldEye(pose);
            if (!_eyeHeld) _eye.Began();
            _eyeHeld = true;
        }

        /// <summary>the dev console set -cam or the eye pose: on the live menu, hold the eye there or give the menu back</summary>
        void OnOption(string name)
        {
            if (name == "mute") ApplyMute();
            if (name == "shadowtype" || name == "shadowsize") _settings?.ApplyGraphics();
            if (name == "x" || name == "y" || name == "h") Rides?.LoadSpawn(); // the next ride's start
            if (RideSettings.Reads(name)) Rides?.ApplySettings(name); // the rider, the trial and the yeti take it now
            if (State != AppState.Menu || !Menu.ready || _gear.Open) return; // the room holds the menu as it is
            switch (name)
            {
                case "cam": case "x": case "y": case "h": case "pitch": case "fov": case "eye":
                    if (_options.Cam == CamOption.Eye) HoldEyeOption();
                    else if (_eyeHeld) EnterMenu();
                    break;
            }
        }

        /// <summary>
        /// -mute silences the listener only, so every source, filter and the music keep running as in a played run. Unmuted
        /// sets 1 rather than leaving the volume alone, so an Editor Play session never inherits a muted listener.
        /// </summary>
        static void ApplyMute() => AudioListener.volume = RunOptions.Current.Mute ? 0 : 1;

        void Update()
        {
            using var mark = FrameMarks.Of("app: menu, ride step, HUD");
            float dt = Time.deltaTime;
            _args?.LoadFrames?.Frame();
            _display?.Tick(Time.unscaledDeltaTime);
            MenuNav.Frame(Time.unscaledDeltaTime); // first run too: its picker is the top screen
            if (!_opened)
            {
                _update.Frame();
                if (!_update.Waiting) Open();
                return;
            }
            if (State == AppState.FirstRun) { _firstRun.Frame(dt); return; }
            SettingsScreen.Tick(Time.unscaledDeltaTime);
            _music?.Frame(Time.unscaledDeltaTime);
            if (_args.UiStill != null && Menu.ready) _args.UiStill.Frame(this, Time.unscaledDeltaTime);
            if (_gear.Open)
            {
                // the menu or the paused ride waits as it stood; the pause's own keys are the room's until it shuts
                _gear.Frame(Time.unscaledDeltaTime);
                Rides.FeedPad(dt, false);
                return;
            }
            if (State == AppState.Ride)
            {
                Rides.Frame(dt);
                DrawMinimap();
                return;
            }
            if (State == AppState.Menu)
            {
                _menu.HoldStill = Settings.ReduceMotion;
                if (_profile.Packs.catalog != _versionFrom) ShowVersion(); // read at start, by the picker or by a download
                if (_eyeHeld)
                {
                    _eye.Frame(dt, Rides.ReadPadLook(dt));
                    _menu.HoldEye(_eye.Pose);
                }
                _menu.Frame(dt);
            }
            else _maps.Frame(dt);
            Rides.FeedPad(dt, false); // the controller as TS's frame with the physics off: lightbar on, triggers off
        }

        /// <summary>after every Update, the ride camera (riding) and the world round the rider or the camera</summary>
        void LateUpdate()
        {
            using var mark = FrameMarks.Of("app: camera and scene");
            if (Scene == null) return; // the first-run screen
            var view = _gear.Shown ? RideView.Room : State == AppState.Menu ? RideView.Menu
                : State == AppState.Map ? RideView.Held : Rides.Paused ? RideView.Paused
                : Rides.Replaying ? RideView.Replay : RideView.Riding;
            Scene.LateFrame(Time.deltaTime, view);
            _gear.LateFrame();
            // TS reads the track key in RidingState, MapState and ReplayState only (RewindState reads only the rewind key);
            // it takes effect from the next frame's Update
            Scene.Music.TrackKeyActive = view == RideView.Riding || view == RideView.Held
                || view == RideView.Replay && !Rides.Replays.Rewinding;
            _screens.Song.Update(Scene.Music.Showing, view == RideView.Riding || view == RideView.Replay, Rides.Replays.ViewerOpen,
                Hud.Lines, Hud.snow.Shown, _panel.Root.layout.width);
            Rides.AfterCamera();
            Scene.ListenFromCamera();
        }

        /// <summary>the UI at another scale than the settings', for the stills</summary>
        internal void PoseUiScale(float scale) => _panel.SetUiScale(scale);

        void OnDestroy()
        {
            if (_options != null) _options.Changed -= OnOption;
            DisposeSystems();
            _firstRun?.Dispose();
            _update?.Dispose();
            GraphicsApply.Restore();
            _profile?.Dispose();
        }

        void DisposeSystems()
        {
            _gear?.Dispose();
            _gear = null;
            Rides?.Dispose();
            _eye?.Dispose();
            Menu?.Dispose();
            Pause?.Dispose();
            _panel?.Dispose();
            _accountLine?.Dispose();
            _account?.Dispose();
            // a scene reload (SwitchResort) builds a new library and toasts: the old ones must not install or ride on
            _releases?.Stop();
            _builds?.Watch.Stop();
            _builds = null;
        }
    }
}
