using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.UI.Picker;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Spike.Terrain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// FEAT-454 (U-71): the game's bootstrap and state machine, the one component in Main.unity. Two states for now, as
    /// TS AttractState and RideState: Menu, the main menu over the live resort (the eye camera on the backdrop shot,
    /// drifting, with the attract ghosts), and Ride (RideSession, RideControls) in the mode on the cards (Modes.cs). RIDE goes
    /// from Menu to Ride; Esc, Options / Start pauses (FEAT-455, U-72: the pause menu, whose Quit comes back). The resort is the U-11
    /// spike terrain until U-41; the rider and the ghosts are stand-in figures until U-61; the camera a plain chase until U-59.
    /// Command line (a player or the Editor): `-menuStill &lt;png&gt; [-menuStillAt &lt;s&gt;]` saves the screen once the menu has
    /// been live that long (default 8 s) and quits; `-menuPicker` opens Change resort first; `-mapStill &lt;dir&gt;` (U-70) opens
    /// the map from the menu once it is live and saves `unity-map2d.png` and, once the terrain has settled under it, the
    /// mountain view `unity-mountain.png`, then quits. Map (U-70): the full map and the mountain view over the ride
    /// (MapScreen), the rider held still. FEAT-456 (U-73): the HUD (Game/UI/Hud) rides over the Ride state, fed by
    /// RunStats, the rider's tricks and presses and the modes' news; `-inputView` turns the input display on whatever the
    /// setting says. FEAT-455 (U-72): the settings (Game/UI/Settings) load from the save store under `settings`, open from
    /// the menu's corner and the pause menu, and apply live through <see cref="ApplySettings"/>.
    /// FEAT-457 (U-74): Change resort opens the resort picker over the cards (`PackLibrary`: packs install in
    /// `persistentDataPath/packs`, and SBA_PACKS or the checkout's packs/ are read too); picking a resort reloads the scene
    /// into it (<see cref="nextPack"/>, as TS reloads the page with ?pack=). The release toasts sit over the menu and the ride.
    /// FEAT-487: with no pack given, Start opens the last resort ridden (the `lastPack` save), else <see cref="packSlug"/>,
    /// else any pack on disk (synth last). With none, or a picked one that is missing or does not load, it opens the
    /// first-run screen (State.FirstRun, TS BUG-105) instead; its download reloads into the resort. SBA_USER_DIR stands in
    /// for persistentDataPath (the packs and saves folder) for tests and empty-folder runs.
    /// </summary>
    public sealed class App : MonoBehaviour
    {
        /// <summary>Map: the full map over the ride (U-70, TS MapState), the rider held still</summary>
        public enum State { FirstRun, Menu, Ride, Map }

        [Tooltip("A folder of packs (packs/<slug>/meta.json) read after the installed ones. Blank: the SBA_PACKS variable, else <repo>/../packs")]
        public string packsDir = "";
        public string packSlug = "vail";
        [Tooltip("The run RIDE starts at (RunStart, the TS time trial's way)")]
        public string startRun = "Born Free";
        public Material terrainMaterial;
        [Tooltip("A URP Lit material for the stand-in rider and ghosts (their colours come from a property block)")]
        public Material figureMaterial;
        public InputActionAsset actions;
        /// <summary>the resort the picker chose: Start loads it instead of <see cref="packSlug"/></summary>
        public static string nextPack;
        /// <summary>the catalog and downloads' client (the play mode tests swap in a fake)</summary>
        public static HttpClient http = new HttpClient();
        const string LastPack = "lastPack";

        public State state { get; private set; }
        public MainMenu menu { get; private set; }
        public AttractGhosts ghosts { get; private set; }
        public Hud hud { get; private set; }
        /// <summary>FEAT-055: the run so far and the run card's summary (made on the first RIDE)</summary>
        public RunStats runStats { get; private set; }
        /// <summary>FEAT-455: the player settings (TS Settings), saved under `settings` in the save store</summary>
        public Settings settings { get; private set; }
        public SettingsScreen settingsScreen { get; private set; }
        public PauseMenu pause { get; private set; }
        public bool paused => pause != null && pause.open;
        public bool metric => settings.metric;
        public bool inputView => inputViewArg || settings.inputView;
        bool inputViewArg;
        /// <summary>made on the first RIDE, kept for the next</summary>
        public RideSession ride { get; private set; }
        public PackLibrary packs { get; private set; }
        public ResortPicker picker { get; private set; }
        public ReleaseToasts releases { get; private set; }
        /// <summary>the first-run screen, when there was no resort to load (else null)</summary>
        public FirstRun firstRun { get; private set; }
        /// <summary>the mode sims, made on their first RIDE (null before)</summary>
        public TimeTrial trial => trialMode?.trial;
        public Outrun outrun => outrunMode?.outrun;
        /// <summary>U-70: the full map and the mountain view</summary>
        public MapScreen map { get; private set; }
        /// <summary>U-70: the map drop-in the next ride starts at (`spawn:&lt;slug&gt;`), [x, y, heading], or null</summary>
        public double[] spawn { get; private set; }
        public FileSaveStore saves { get; private set; }
        /// <summary>Outrun's monsters, its eat sequence and the end card's line (null before its first RIDE; the card null until the end)</summary>
        public Monsters monsters => outrunMode?.monsters;
        public MonsterEat eat => outrunMode?.eat;
        public string outrunCard => outrunMode?.card;
        /// <summary>fixes every Outrun run's seed (tests, `-outrunSeed n`); null: a fresh seed each run, as TS</summary>
        public uint? outrunSeed;
        /// <summary>tests: the TS default settings in place of the saved ones, and none saved (set before Main.unity loads)</summary>
        public static bool defaultSettings;
        /// <summary>U-63: the static people, made with the ride (null before the first RIDE)</summary>
        public StaticPeople people { get; private set; }

        PackStream stream;
        ChunkTerrain terrain;
        RunStart start;
        AttractShot shot;
        Camera cam;
        RideControls controls;
        RideMode mode;
        TrialMode trialMode;
        OutrunMode outrunMode;
        LiftRide dropSpots;
        /// <summary>TS outrun.afterMap: Outrun picked with "or drop in from the map" starts once the map has closed</summary>
        bool outrunAfterMap;
        Figure rider;
        Light sun;
        PanelSettings panel;
        /// <summary>the ride bindings: a copy of `actions`, rebound from the settings (the asset itself stays as committed)</summary>
        InputActionAsset rideActions;
        List<Course> courses;
        int unpausedFrame = -1;
        float chaseYaw;
        /// <summary>seconds on the shot (from the menu going live)</summary>
        double t;
        string stillPath;
        bool stillPicker;
        float stillAt = 8;
        int stillFrames = -1;
        string mapStillDir;
        /// <summary>the ride's clock (s, the conditions hold) and the smoothed frame rate</summary>
        double rideT, fps = 60;
        HudStill hudStill;
        UiStill uiStill;
        /// <summary>the device pixel ratio the panel scales by before Settings > UI scale (1 for the stills)</summary>
        float dpr = 1;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-menuStill");
            if (i >= 0 && i + 1 < args.Length) stillPath = args[i + 1];
            i = Array.IndexOf(args, "-menuStillAt");
            if (i >= 0 && i + 1 < args.Length) stillAt = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            stillPicker = args.Contains("-menuPicker");
            i = Array.IndexOf(args, "-mapStill");
            if (i >= 0 && i + 1 < args.Length) mapStillDir = args[i + 1];
            i = Array.IndexOf(args, "-outrunSeed");
            if (i >= 0 && i + 1 < args.Length) outrunSeed = uint.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            hudStill = HudStill.FromArgs(args);
            inputViewArg = Array.IndexOf(args, "-inputView") >= 0;
            uiStill = UiStill.FromArgs(args);

            string user = Environment.GetEnvironmentVariable("SBA_USER_DIR");
            if (string.IsNullOrEmpty(user)) user = Application.persistentDataPath;
            string dev = string.IsNullOrEmpty(packsDir) ? PackStream.DefaultPacksDir() : packsDir;
            packs = new PackLibrary(Path.Combine(user, "packs"), new[] { dev }, http, Environment.GetEnvironmentVariable("SBA_CATALOG"));
            saves = FileSaveStore.inFolder(user);
            var local = packs.Local();
            string slug = nextPack ?? new[] { saves.getItem(LastPack), packSlug }
                .Concat(local.Keys.OrderBy(k => k == "synth").ThenBy(k => k, StringComparer.Ordinal))
                .FirstOrDefault(k => k != null && local.ContainsKey(k));
            if (slug == null) { OpenFirstRun(null); return; }
            packSlug = slug;
            try
            {
                if (packs.Find(slug) is not string dir) throw new DirectoryNotFoundException($"{slug} is not on this PC: download it below");
                stream = PackStream.Open(slug, dir);
                var f = stream.Reader.Features;
                // another resort has no Born Free: its highest named run
                if (RunStart.Find(f, startRun) == null) startRun = TopRun(f) ?? startRun;
                start = RunStart.Find(f, startRun) ?? throw new InvalidDataException($"{slug} has no named run to start at");
            }
            catch (Exception e) // TS: any load error opens the first-run screen with it
            {
                Debug.LogWarning($"App: {slug} did not load: {e.Message}");
                OpenFirstRun(e.Message);
                return;
            }
            var pack = stream.Reader;
            saves.setItem(LastPack, slug);

            cam = new GameObject("Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.62f, 0.88f); // StillCapture's sky until U-56
            sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(32, 330, 0);
            RenderSettings.sun = sun;

            terrain = new GameObject("Terrain (U-11 spike)").AddComponent<ChunkTerrain>();
            terrain.material = terrainMaterial;
            terrain.Init(stream);

            var content = AttractContent.Load(pack);
            shot = content.Shot(pack.Meta.Name ?? packSlug, start.X, start.Y, start.Heading);
            ghosts = new AttractGhosts(content.ghosts, figureMaterial);
            rider = new Figure("Rider", "Classic red", 0, null, figureMaterial);
            rider.visible = false;
            Debug.Log($"App: {packSlug} shot {shot.id} ({content.dir ?? "no attract folder"}), {ghosts.count} ghosts");

            settings = defaultSettings ? Settings.Defaults() : Settings.Load(saves);
            var opt = GameOptions.Current; // U-80: TS Game.ts lays ?rider, ?lens, ?stance and ?lowgfx over the loaded settings
            if (opt.Rider != null) settings["discipline"] = opt.Rider;
            if (opt.Lens != null) settings["goggleLens"] = opt.Lens;
            if (opt.Stance != null) settings["stance"] = opt.Stance;
            if (opt.LowGfx) { settings["quality"] = "low"; settings["shadows"] = false; settings["treeDensity"] = 0.3; settings["forestDensity"] = 0.35; settings["pixelRatio"] = 1.0; }
            rideActions = Instantiate(actions);
            menu = new MainMenu(Info(pack, shot, $"Starts at {startRun}", packs.Local().Count));
            menu.Ride += OnRide;
            menu.Map += OnMenuMap;
            menu.ResetStart += () => { Spawn.Reset(saves, packSlug); SetSpawn(null); };
            SetSpawn(Spawn.Load(saves, packSlug));
            map = BuildMap(pack);
            picker = new ResortPicker(packs, saves, packSlug, SwitchResort);
            menu.el.Add(picker.el);
            menu.ChangeResort += picker.Toggle;
            menu.OpenSettings += cat =>
            {
                // TS blurs the menu behind the screen; UI Toolkit has no blur, so the menu steps out while it is open
                menu.el.style.visibility = Visibility.Hidden;
                settingsScreen.Open(new SettingsOpen { overGame = false, onChange = OnSetting, cat = cat, onClose = () => menu.el.style.visibility = Visibility.Visible });
            };
            menu.DisciplineChanged += d => { settings["discipline"] = d; OnSetting("save"); OnSetting("discipline"); };
            var root = Panel();
            hud = new Hud { onRetry = () => { mode.End(ride); Place(); }, onExit = () => { mode.End(ride); mode = new FreeRide(); } };
            settingsScreen = new SettingsScreen(settings)
            {
                exportSaves = () => SavesIO.Export(saves, System.IO.Path.Combine(Application.persistentDataPath, "exports")),
                importSaves = p => SavesIO.Import(p, saves),
                pickFile = SavesIO.PickFile,
            };
            pause = new PauseMenu(settings, OnSetting, () => Time.realtimeSinceStartup) { onAction = OnPause };
            pause.openSettings = () => OpenSettingsOverGame();
            settingsScreen.peeked += on => pause.el.style.opacity = on ? 0 : 1;
            root.Add(hud.el);
            root.Add(menu.el);
            root.Add(map.el);
            root.Add(pause.el);
            root.Add(settingsScreen.el);
            var toasts = new ToastStack();
            root.Add(toasts.el);
            releases = new ReleaseToasts(packs, toasts, saves, () => packSlug, SwitchResort);
            _ = releases.CheckStale();
            ApplySettings("init");

            EnterMenu();
        }

        /// <summary>the UI root, styled by Theme.uss</summary>
        VisualElement Panel()
        {
            var doc = gameObject.AddComponent<UIDocument>();
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            // CSS px times the device pixel ratio, as the TS menu: Screen.dpi / 96 (Windows display scaling, Retina);
            // 1 for the menu, map, HUD and UI stills, which compare against TS at a ratio of 1. Settings > UI scale multiplies this.
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            dpr = stillPath == null && mapStillDir == null && hudStill == null && uiStill == null && Screen.dpi > 0 ? Screen.dpi / 96f : 1;
            panel.scale = dpr;
            doc.panelSettings = panel;
            return doc.rootVisualElement;
        }

        /// <summary>FEAT-487: no resort to load (`error` says why a picked one did not): the first-run screen over the plain background</summary>
        void OpenFirstRun(string error)
        {
            state = State.FirstRun;
            new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            firstRun = new FirstRun(packs, saves, SwitchResort, error);
            // first run ignores Settings > UI scale, as TS Game.ts shows it before applyUiScale
            Panel().Add(firstRun.el);
            firstRun.Load();
        }

        /// <summary>the title, facts and the resort card's line, as TS MainMenu builds them (imperial, the TS default)</summary>
        static MenuInfo Info(SnowboardAnywhere.Pack.PackReader pack, AttractShot shot, string startLabel, int built)
        {
            var n = ResortNumbers.Count(pack.Features);
            string H(double m) => Units.Height(m, false);
            var facts = new List<string>();
            if (shot.elev != null) facts.Add($"Elev. {H(shot.elev.Value)} {shot.elevWhere}");
            if (n.runs > 0) facts.Add($"{n.runs} runs");
            if (n.lifts > 0) facts.Add($"{n.lifts} lifts");
            if (n.vertical != null) facts.Add($"{H(n.vertical.Value)} vertical");
            var meta = new List<string>();
            if (n.top != null) meta.Add($"top {H(n.top.Value)}");
            if (n.vertical != null) meta.Add($"{H(n.vertical.Value)} vertical");
            if (n.runs > 0) meta.Add($"{n.runs} runs");
            if (n.lifts > 0) meta.Add($"{n.lifts} lifts");
            return new MenuInfo
            {
                place = shot.place, region = shot.region, facts = string.Join(" · ", facts),
                resortName = pack.Meta.Name ?? pack.Meta.Slug, resortMeta = string.Join(" · ", meta), start = startLabel, built = built,
            };
        }

        void OnDestroy()
        {
            controls?.Dispose();
            menu?.Dispose();
            firstRun?.picker.Close(); // its MenuNav screen must not outlive the scene
            if (panel != null) Destroy(panel);
            GraphicsApply.Restore();
            if (rideActions != null) Destroy(rideActions);
            // a scene reload (SwitchResort) builds a new library and toasts: the old ones must not install or ride on
            releases?.Stop();
            packs?.CancelAll();
        }

        /// <summary>the named run whose top is highest, or null</summary>
        static string TopRun(SnowboardAnywhere.Pack.Features f) => f.Runs
            .Where(r => !r.Area && !string.IsNullOrEmpty(r.Name) && r.Points != null && r.Points.Length >= 2)
            .OrderByDescending(r => r.Points.Max(p => p.Length > 2 ? p[2] : 0)).FirstOrDefault()?.Name;

        /// <summary>ride another resort: the scene reloads into it</summary>
        public void SwitchResort(string slug)
        {
            nextPack = slug;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---------------------------------------------------------------- FEAT-455 (U-72): settings and the pause menu

        /// <summary>a setting changed (TS onChange): "save" writes them, anything else applies them</summary>
        void OnSetting(string what)
        {
            if (what == "save") { if (!defaultSettings) settings.Save(saves); }
            else ApplySettings(what);
        }

        /// <summary>
        /// The settings onto the systems the Unity version has (TS Session applySettings): UI scale, the rider's feel and
        /// stance, the trial's jump mode, the controls' bindings, dead zones and invert steer, the field of view (Chase) and
        /// the graphics (GraphicsApply). Units and the input display are read by the HUD each frame, Outrun's options when
        /// a chase starts, the volumes by the audio (U-76: settings.num("sfx"), num("music"), on("mute")). The rest is
        /// saved for the card named in SettingsScreen.Waiting.
        /// </summary>
        public void ApplySettings(string what)
        {
            panel.scale = dpr * settings.uiScale;
            if (ride != null)
            {
                var r = ride.Rider;
                r.pressMode = (PressMode)Enum.Parse(typeof(PressMode), settings.str("pressBalance") ?? "on");
                r.goofy = settings.str("stance") == "goofy";
                r.fallLine = Settings.FALL_LINE(settings.str("fallLine"));
                r.jumpMode = jumpMode;
                r.discipline = settings.str("discipline") == "ski" ? Discipline.ski : Discipline.board;
            }
            trialMode?.trial.setMode(jumpMode);
            if (controls != null) { controls.Dead = (float)settings.num("padDead"); controls.TrigDead = (float)settings.num("padTrigDead"); controls.InvertSteer = settings.on("invertSteer"); }
            if (what == "init" || what == "keys" || what == "padKeys" || what == "reset") Bindings.Apply(rideActions, settings);
            if (what == "init" || what == "discipline" || what == "reset") menu.SetDiscipline(settings.str("discipline"));
            GraphicsApply.Apply(settings, sun);
        }

        JumpMode jumpMode => settings.str("jumpMode") == "arcade" ? JumpMode.arcade : JumpMode.real;

        OutrunConfig OutrunOptions()
        {
            var o = settings.obj("outrun");
            return new OutrunConfig
            {
                difficulty = (OutrunDifficulty)Enum.Parse(typeof(OutrunDifficulty), o["difficulty"] as string ?? "normal"),
                escape = o["escape"] as string == "endless" ? Escape.endless : Escape.@base,
                gentle = o["gentle"] is bool g && g,
            };
        }

        /// <summary>Settings from the pause menu: over the live game, with the frame rate and Peek</summary>
        internal void OpenSettingsOverGame(string cat = null)
        {
            pause.Behind(true);
            settingsScreen.Open(new SettingsOpen { overGame = true, onChange = OnSetting, fps = () => fps, cat = cat, onClose = () => { pause.Behind(false); pause.Refresh(); } });
        }

        public void OpenPause() => Pause();

        /// <summary>Esc or Options / Start while riding: the pause menu over the ride, which stands still (TS PauseInfo)</summary>
        void Pause()
        {
            var s = ride.Rider;
            var info = new PauseInfo
            {
                resort = stream.Reader.Meta.Name ?? packSlug, place = runStats.placeAt(s.x, s.y), metric = metric,
                run = runStats.active ? (runStats.time, runStats.distance, runStats.vertical, runStats.topSpeed) : ((double, double, double, double)?)null,
                dayRuns = runStats.day?.runs ?? 0, dayVertical = runStats.day?.vertical ?? 0,
                mode = mode is TrialMode ? Mode.trial : mode is OutrunMode ? Mode.outrun : Mode.free, course = (mode as TrialMode)?.course?.id,
                replayBlocked = "Not ported yet",
            };
            var trial = TrialFor().trial;
            trial.setMode(jumpMode);
            foreach (var c in courses) info.courses.Add(new PauseCourse { id = c.id, name = c.name, length = c.length, best = trial.loadBest(c)?.time });
            pause.Show(info);
        }

        void OnPause(PauseAction a, string arg)
        {
            unpausedFrame = Time.frameCount;
            switch (a)
            {
                case PauseAction.restart: mode.End(ride); Place(); break;
                case PauseAction.quit: BackToMenu(); break;
                case PauseAction.freeride: case PauseAction.outrunStop: mode.End(ride); mode = new FreeRide(); break;
                case PauseAction.trial: mode.End(ride); mode = TrialFor(); trialMode.Pick(arg); Place(); break;
                case PauseAction.outrunStart: mode.End(ride); mode = OutrunFor(); Place(); break;
            }
        }

        TrialMode TrialFor() => trialMode ??= new TrialMode(packSlug, courses ??= Courses.buildCourses(stream.Reader.Features), startRun, saves, hud.OnTrialEvent);
        OutrunMode OutrunFor() => outrunMode ??= new OutrunMode(Ride(), packSlug, saves, e => { if (e.kind == OutrunEventKind.second) hud.Toast(HudText.Second, HudText.SecondMs); }, OutrunOptions, outrunSeed);

        /// <summary>RIDE: the ride in the mode on the cards</summary>
        void OnRide(Mode m)
        {
            Ride();
            mode = m == Mode.trial ? TrialFor() : m == Mode.outrun ? OutrunFor()
                : (RideMode)new FreeRide();
            EnterRide();
        }

        /// <summary>the ride, made on the first one, with the HUD's side of the news (TS HudEvents): toasts and the after-run card</summary>
        RideSession Ride()
        {
            if (ride != null) return ride;
            ride = new RideSession(stream);
            people = new StaticPeople(stream.Reader, ride.Ground, ride.Colliders);
            var r = ride.Rider;
            r.onTrick = n => hud.Toast(n, HudText.TrickMs);
            r.onWashout = side => hud.Toast(HudText.Washout(side), HudText.TrickMs);
            r.onPress = (how, dir, time, dist, sw, from) => hud.Toast(HudText.PressToast(how, dir, time, dist, sw, from, metric, saves, packSlug), HudText.PressMs);
            runStats = new RunStats(stream.Reader.Features, saves) { onRunEnd = s => hud.ShowRunCard(s, metric) };
            return ride;
        }

        /// <summary>TS OutrunMode.start's toast</summary>
        void OutrunToast() => hud.Toast(outrun.baseMissing ? "Outrun: no base on this pack, so it is endless" : outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive", 3000);

        /// <summary>"or drop in from the map": the ride in that mode with the map open over it; an Outrun starts once it closes</summary>
        void OnMenuMap(Mode m)
        {
            outrunAfterMap = m == Mode.outrun;
            if (outrunAfterMap) OutrunFor();
            OnRide(outrunAfterMap ? Mode.free : m);
            OpenMap();
        }

        /// <summary>Esc while riding (and the play mode test): end the mode and go back to the menu</summary>
        public void BackToMenu()
        {
            pause.Hide();
            outrunAfterMap = false;
            map.Close();
            mode?.End(ride);
            mode = null;
            runStats?.end();
            EnterMenu();
        }

        void EnterMenu()
        {
            state = State.Menu;
            controls?.Dispose();
            controls = null;
            rider.visible = false;
            ghosts.visible = true;
            hud.Hide();
            menu.Show();
            MenuNav.Push(menu.nav);
            t = 0;
            PlaceEye();
            if (menu.ready) ghosts.Restart(cam);
        }

        void EnterRide()
        {
            state = State.Ride;
            menu.Hide();
            picker.Close();
            MenuNav.Pop(menu.nav);
            ghosts.visible = false;
            controls = new RideControls(rideActions);
            ApplySettings("ride");
            rider.visible = true;
            Place();
            Chase(0);
        }

        /// <summary>the rider at the ride's start: the map drop-in if there is one, else the top of the start run</summary>
        void Place()
        {
            runStats.end(); // a restart closes the run (it counts if it was a real one)
            hud.HideOutrunCard();
            var at = spawn != null ? new StartPoint { x = spawn[0], y = spawn[1], heading = spawn[2] } : new StartPoint { x = start.X, y = start.Y, heading = start.Heading, groomed = start.Groomed };
            mode.Begin(ride, at);
            if (mode is OutrunMode) OutrunToast();
            rider.Pose(ride.Pose.Position, ride.Pose.Rotation, ride.Pose.Board);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            MenuNav.Frame(Time.unscaledDeltaTime); // first run too: its picker is the top screen
            if (state == State.FirstRun) { t += dt; Still(); return; } // none of the menu, settings or ride exist
            settingsScreen.Tick(Time.unscaledDeltaTime);
            if (uiStill != null && menu.ready) uiStill.Frame(this, Time.unscaledDeltaTime);
            if (state == State.Menu) MenuFrame(dt);
            else if (state == State.Map) MapFrame(dt);
            else RideFrame(dt);
        }

        // ---------------------------------------------------------------- U-70: the map
        MapScreen BuildMap(SnowboardAnywhere.Pack.PackReader pack)
        {
            var lifts = DropZones.Lifts(pack.Features);
            double Ground(double x, double y) => pack.DemHeight(x, y);
            var parts = new MountainParts
            {
                pack = pack, cam = cam, lifts = lifts, zones = DropZones.Build(pack, lifts, Courses.buildCourses(pack.Features)), ground = Ground,
                busy = () => !terrain.Settled, metric = () => this.metric, // Settings > Units
                rider = () => ride == null ? Vector3.zero : new Vector3((float)ride.Rider.x, (float)ride.Rider.y, (float)ride.Rider.z),
                spot = DropSpot,
            };
            var screen = new MapScreen(new ResortMap(pack, Ground, s => stream.Request(s, pack.Meta.Bounds.MinX, pack.Meta.Bounds.MinY, pack.Meta.Bounds.MaxX, pack.Meta.Bounds.MaxY)), parts, Downhill);
            screen.Dropped += OnDrop;
            screen.Closed += OnMapClosed;
            screen.blocked = () => mode is OutrunMode && outrun.active ? "during Outrun" : null;
            return screen;
        }

        /// <summary>where a zone drops the rider: the ground and the trees there brought in, then TS LiftRide's spot</summary>
        double[] DropSpot(DropZone z)
        {
            Ride();
            dropSpots ??= new LiftRide(ride.Ground, stream.Reader.Features.Buildings, null, ride.Colliders.Collider.blocked);
            ride.Surround(z.x, z.y);
            return DropZones.Spot(z, dropSpots);
        }

        /// <summary>
        /// TS pickHandler: the 2D map's drop faces downhill there. The fine ground there is read in first, so the heading is
        /// the fine ground's (TS reads whatever set is loaded at the click, often a coarser one, and fetches fine after)
        /// </summary>
        double Downhill(double x, double y)
        {
            ride.Surround(x, y);
            var n = ride.Ground.groundNormal(x, y, new double[3]);
            return Js.hypot(n[0], n[1]) > 0.02 ? Math.Atan2(n[0], n[1]) : 0;
        }

        /// <summary>M while riding, or "or drop in from the map" on the menu (which rides first, as TS Modes.fromMenu)</summary>
        public void OpenMap()
        {
            if (state != State.Ride) return;
            state = State.Map;
            var m = map.map;
            m.riderX = ride.Rider.x; m.riderY = ride.Rider.y;
            m.metric = metric;
            m.spawnPos = spawn != null ? new[] { spawn[0], spawn[1] } : new[] { start.X, start.Y };
            m.courseStarts.Clear();
            if (mode is TrialMode tm) foreach (var c in tm.all) m.courseStarts.Add((c.start[0], c.start[1], c.name));
            map.Open();
            justOpened = true;
        }

        bool justOpened;

        void MapFrame(float dt)
        {
            // the key that opened the map is not its close key this frame
            if (justOpened) justOpened = false;
            else map.Update(dt);
            // the 2D map hides the world under its dark wash; the chase camera stays put behind the rider (held still)
            if (state == State.Map && !map.mountain.on) Chase(0);
        }

        /// <summary>a drop-in: the rider there, the new start saved (spawn:&lt;slug&gt;); a trial start rides that course</summary>
        void OnDrop(double x, double y, double h, DropZone z)
        {
            SetSpawn(new[] { x, y, h });
            Spawn.Save(saves, packSlug, x, y, h);
            if (z?.course != null)
            {
                // a flag drop wins: the trial for that course, and an Outrun picked from the menu no longer starts
                // once the map closes (TS Modes.rideCourse ends the Outrun before it starts the trial)
                outrunAfterMap = false;
                mode.End(ride);
                mode = TrialFor();
                trialMode.Pick(z.course.id);
                mode.Begin(ride, new StartPoint { x = x, y = y, heading = h });
            }
            else
            {
                if (mode is TrialMode tm && tm.trial.state != TrialState.idle) tm.trial.cancel("Moved"); // TS modes.interrupt
                ride.Place(x, y, h, false);
            }
            rider.Pose(ride.Pose.Position, ride.Pose.Rotation, ride.Pose.Board);
        }

        /// <summary>`-mapStill dir`: the 2D map from the menu's link, then the mountain view's overview once the terrain has settled</summary>
        System.Collections.IEnumerator MapStills()
        {
            OnMenuMap(Mode.free);
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(mapStillDir, "unity-map2d.png"));
            for (int i = 0; i < 3; i++) yield return null;
            map.Toggle3d();
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 2 || (!terrain.Settled && Time.realtimeSinceStartup - t0 < 120);) yield return null;
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(mapStillDir, "unity-mountain.png"));
            Debug.Log($"App: map stills in {mapStillDir}");
            for (int i = 0; i < 3; i++) yield return null;
            Application.Quit();
        }

        void OnMapClosed()
        {
            state = State.Ride;
            Chase(0);
            if (!outrunAfterMap) return;
            outrunAfterMap = false;
            outrunMode.StartHere(ride);
            mode = outrunMode;
            OutrunToast();
        }

        void SetSpawn(double[] s)
        {
            spawn = s;
            menu.SetStart($"Starts at {startRun}", s != null);
        }

        void MenuFrame(float dt)
        {
            if (!menu.ready)
            {
                menu.SetProgress(terrain.Selected == 0 ? 0 : 1 - (float)terrain.Unbuilt / terrain.Selected, "Loading the resort");
                if (!terrain.Settled) return;
                // live: the shot and the ghosts from their start (TS AttractState.restart)
                t = 0;
                PlaceEye();
                ghosts.Restart(cam);
                menu.SetReady();
                if (mapStillDir != null) StartCoroutine(MapStills());
                if (stillPicker) picker.Open();
                if (hudStill != null) { menu.Pick(hudStill.mode); OnRide(hudStill.mode); }
                return;
            }
            t += dt;
            PlaceEye();
            ghosts.Update(dt);
            Still();
        }

        /// <summary>-menuStill: the screen once the menu (or the first-run screen) has been up `stillAt` seconds, then quit</summary>
        void Still()
        {
            if (stillPath == null) return;
            if (stillFrames < 0 && t >= stillAt)
            {
                ScreenCapture.CaptureScreenshot(stillPath);
                Debug.Log($"App: {state} still {stillPath} at {t:F1} s" + (ghosts != null ? $", {ghosts.shown} of {ghosts.count} ghosts out" : ""));
                stillFrames = 0;
            }
            else if (stillFrames >= 0 && ++stillFrames > 3) Application.Quit();
        }

        void PlaceEye() => EyeCamera.Place(cam, shot.Pose(t), stream.GroundNow);

        void RideFrame(float dt)
        {
            var pad = Gamepad.current;
            bool start = pad != null && pad.startButton.wasPressedThisFrame;
            hud.el.style.visibility = paused ? Visibility.Hidden : Visibility.Visible; // the HUD steps back behind the menu (TS body.paused)
            if (paused)
            {
                if (start && !settingsScreen.isOpen) { pause.Hide(); unpausedFrame = Time.frameCount; }
                return; // the ride stands still behind the menu
            }
            if ((start || Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) && Time.frameCount != unpausedFrame) { Pause(); return; }
            // U-70: M, or D-pad right on a pad (README), opens the map
            if ((Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame) || (pad != null && pad.dpad.right.wasPressedThisFrame)) { OpenMap(); return; }
            if (controls.RestartPressed) { mode.End(ride); Place(); Chase(dt); }
            else
            {
                var input = controls.Read(ride.Rider);
                hudStill?.Drive(input);
                Step(dt, input);
            }
            HudFrame(dt);
            hudStill?.Frame(this, dt);
        }

        /// <summary>
        /// One ride frame with this input (the play mode tests call it with scripted input): the mode first, then the
        /// rider's steps, as TS RideFrame runs modes.update before rider.update; then the run stats, the people round the
        /// rider (TS people.maintain), the rider drawn and the camera. While the mode holds the rider (Outrun's eat
        /// sequence), it draws the rider and the camera and the rider takes no steps.
        /// </summary>
        public void Step(double dt, Sim.Input input)
        {
            mode.Frame(ride, dt, input.tuck);
            if (mode.Holds(rider, cam, (float)dt)) return;
            ride.Tick(dt, input);
            if (!(mode is OutrunMode)) runStats.update(dt, ride.Rider, false); // TS Modes.countsRunStats
            people.Maintain(ride.Rider.x, ride.Rider.y);
            rider.visible = true;
            rider.Pose(ride.Pose.Position, ride.Pose.Rotation, ride.Pose.Board);
            Chase((float)dt);
        }

        /// <summary>the HUD after the frame (TS RideFrame.draw's hudLine, the modes' hud(), the input display)</summary>
        void HudFrame(float dt)
        {
            rideT += dt;
            if (dt > 0) fps += (1 / dt - fps) * Math.Min(1, dt * 2);
            hud.Tick(dt);
            hud.Line(ride.Rider, runStats, metric, rideT, new HudStats { fps = fps, chunks = terrain.Selected, triangles = terrain.Triangles, trees = 0, camMode = "chase" });
            var trial = mode is TrialMode ? trialMode.trial : null;
            var f = trial?.course?.finish;
            hud.Trial(dt, trial, metric, cam, f == null ? default : WorldFrame.ToUnity(f[0], f[1], ride.Ground.groundHeight(f[0], f[1]) + 6));
            var o = mode is OutrunMode ? outrunMode.outrun : null;
            hud.Outrun(o, metric, "F");
            // the end card: TS shows EATEN once the eat sequence is done, ESCAPED 2.5 s in (OutrunMode.card)
            if (o != null && !hud.outrunCardOpen && outrunMode.card != null)
                hud.ShowOutrunCard(o, o.phase == OutrunPhase.caught);
            hud.input.Update(inputView, controls.Input, Gamepad.current);
        }

        /// <summary>a plain chase camera behind the rider, swung to the direction of travel (the spike's; U-59 replaces it)</summary>
        void Chase(float dt)
        {
            const float Distance = 7, Height = 2.6f, LookAhead = 4, Follow = 4, Clearance = 1.8f;
            var s = ride.Rider;
            float want = s.speed > 1.5 ? Mathf.Atan2((float)s.vx, (float)s.vy) * Mathf.Rad2Deg : WorldFrame.Yaw(s.heading);
            chaseYaw = dt > 0 ? Mathf.LerpAngle(chaseYaw, want, 1 - Mathf.Exp(-Follow * dt)) : want;
            var target = ride.Pose.Position;
            var back = Quaternion.Euler(0, chaseYaw, 0) * Vector3.forward;
            var pos = target - back * Distance + Vector3.up * Height;
            var (px, py, _) = WorldFrame.ToPack(pos);
            pos.y = Mathf.Max(pos.y, WorldFrame.ToUnity(px, py, stream.Reader.DemHeight(px, py) + Clearance).y);
            cam.transform.position = pos;
            cam.transform.LookAt(target + back * LookAhead + Vector3.up * 0.8f);
            cam.fieldOfView = (float)settings.num("fov"); // Settings > Camera > Field of view
            cam.nearClipPlane = 0.1f;
        }
    }
}
