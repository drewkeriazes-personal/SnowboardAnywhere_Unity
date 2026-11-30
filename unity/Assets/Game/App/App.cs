using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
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
    /// from Menu to Ride; Esc comes back (a stand-in for the pause menu's Quit to main menu, U-72). The resort is the U-11
    /// spike terrain until U-41; the rider and the ghosts are stand-in figures until U-61; the camera a plain chase until U-59.
    /// Command line (a player or the Editor): `-menuStill &lt;png&gt; [-menuStillAt &lt;s&gt;]` saves the screen once the menu has
    /// been live that long (default 8 s) and quits; `-menuPicker` opens Change resort first.
    /// FEAT-456 (U-73): the HUD (Game/UI/Hud) rides over the Ride state, fed by
    /// RunStats, the rider's tricks and presses and the modes' news; `-inputView` turns the input display on (the TS
    /// setting, off by default, until U-72's Settings). Units are imperial, the TS default.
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
        public enum State { FirstRun, Menu, Ride }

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
        public bool metric = false;
        public bool inputView;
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

        PackStream stream;
        ChunkTerrain terrain;
        RunStart start;
        AttractShot shot;
        Camera cam;
        RideControls controls;
        RideMode mode;
        TrialMode trialMode;
        OutrunMode outrunMode;
        ISaveStore saves;
        Figure rider;
        float chaseYaw;
        /// <summary>seconds on the shot (from the menu going live)</summary>
        double t;
        string stillPath;
        bool stillPicker;
        float stillAt = 8;
        int stillFrames = -1;
        /// <summary>the ride's clock (s, the conditions hold) and the smoothed frame rate</summary>
        double rideT, fps = 60;
        HudStill hudStill;
        PanelSettings panel;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-menuStill");
            if (i >= 0 && i + 1 < args.Length) stillPath = args[i + 1];
            i = Array.IndexOf(args, "-menuStillAt");
            if (i >= 0 && i + 1 < args.Length) stillAt = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            stillPicker = args.Contains("-menuPicker");
            hudStill = HudStill.FromArgs(args);
            inputView = Array.IndexOf(args, "-inputView") >= 0;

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
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(32, 330, 0);
            RenderSettings.sun = sun;

            terrain = new GameObject("Terrain (U-11 spike)").AddComponent<ChunkTerrain>();
            terrain.material = terrainMaterial;
            terrain.Init(stream);

            var content = AttractContent.Load(pack);
            shot = content.Shot(pack.Meta.Name ?? packSlug, start.x, start.y, start.heading);
            ghosts = new AttractGhosts(content.ghosts, figureMaterial);
            rider = new Figure("Rider", "Classic red", 0, null, figureMaterial);
            rider.visible = false;
            Debug.Log($"App: {packSlug} shot {shot.id} ({content.dir ?? "no attract folder"}), {ghosts.count} ghosts");

            menu = new MainMenu(Info(pack, shot, $"Starts at {startRun}", packs.Local().Count));
            menu.Ride += OnRide;
            picker = new ResortPicker(packs, saves, packSlug, SwitchResort);
            menu.el.Add(picker.el);
            menu.ChangeResort += picker.Toggle;
            var root = Panel();
            hud = new Hud { onRetry = () => { mode.End(ride); Place(); }, onExit = () => { mode.End(ride); mode = new FreeRide(); } };
            root.Add(hud.el);
            root.Add(menu.el);
            var toasts = new ToastStack();
            root.Add(toasts.el);
            releases = new ReleaseToasts(packs, toasts, saves, () => packSlug, SwitchResort);
            _ = releases.CheckStale();

            EnterMenu();
        }

        /// <summary>the UI root, styled by Theme.uss</summary>
        VisualElement Panel()
        {
            var doc = gameObject.AddComponent<UIDocument>();
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            // CSS px times the device pixel ratio, as the TS menu: Screen.dpi / 96 (Windows display scaling, Retina);
            // 1 for the menu and HUD stills, which compare against the TS menu at a ratio of 1. U-72's UI scale multiplies this.
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = stillPath == null && hudStill == null && Screen.dpi > 0 ? Screen.dpi / 96f : 1;
            doc.panelSettings = panel;
            return doc.rootVisualElement;
        }

        /// <summary>FEAT-487: no resort to load (`error` says why a picked one did not): the first-run screen over the plain background</summary>
        void OpenFirstRun(string error)
        {
            state = State.FirstRun;
            new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            firstRun = new FirstRun(packs, saves, SwitchResort, error);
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
            if (panel != null) Destroy(panel);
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

        /// <summary>RIDE: the ride in the mode on the cards</summary>
        void OnRide(Mode m)
        {
            if (ride == null)
            {
                ride = new RideSession(stream);
                // the HUD's side of the news (TS HudEvents): toasts and the after-run card
                var r = ride.sim;
                r.onTrick = n => hud.Toast(n, HudText.TrickMs);
                r.onWashout = side => hud.Toast(HudText.Washout(side), HudText.TrickMs);
                r.onPress = (how, dir, time, dist, sw, from) => hud.Toast(HudText.PressToast(how, dir, time, dist, sw, from, metric, saves, packSlug), HudText.PressMs);
                runStats = new RunStats(stream.Reader.Features, saves) { onRunEnd = s => hud.ShowRunCard(s, metric) };
            }
            mode = m == Mode.trial ? trialMode ??= new TrialMode(packSlug, stream.Reader.Features, startRun, saves, hud.OnTrialEvent)
                : m == Mode.outrun ? outrunMode ??= new OutrunMode(ride, packSlug, saves, figureMaterial, e => { if (e.kind == OutrunEventKind.second) hud.Toast(HudText.Second, HudText.SecondMs); })
                : (RideMode)new FreeRide();
            EnterRide();
        }

        /// <summary>Esc while riding (and the play mode test): end the mode and go back to the menu</summary>
        public void BackToMenu()
        {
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
            t = 0;
            PlaceEye();
            if (menu.ready) ghosts.Restart(cam);
        }

        void EnterRide()
        {
            state = State.Ride;
            menu.Hide();
            picker.Close();
            ghosts.visible = false;
            ride.sim.discipline = menu.discipline == "ski" ? Discipline.ski : Discipline.board;
            controls = new RideControls(actions);
            rider.visible = true;
            Place();
            Chase(0);
        }

        void Place()
        {
            runStats.end(); // a restart closes the run (it counts if it was a real one)
            hud.HideOutrunCard();
            mode.Begin(ride, start);
            if (mode is OutrunMode om)
                hud.Toast(om.outrun.baseMissing ? "Outrun: no base on this pack, so it is endless" : om.outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive", 3000);
            rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (state == State.FirstRun) { t += dt; Still(); return; }
            if (state == State.Menu) MenuFrame(dt);
            else RideFrame(dt);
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
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { BackToMenu(); return; }
            if (controls.restartPressed) { mode.End(ride); Place(); }
            else
            {
                var input = controls.Read(ride.sim);
                hudStill?.Drive(input);
                ride.Tick(dt, input);
                mode.Frame(ride, dt, input.tuck);
                if (!(mode is OutrunMode)) runStats.update(dt, ride.sim, false); // TS Modes.countsRunStats
                rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
            }
            Chase(dt);
            HudFrame(dt);
            hudStill?.Frame(this, dt);
        }

        /// <summary>the HUD after the frame (TS RideFrame.draw's hudLine, the modes' hud(), the input display)</summary>
        void HudFrame(float dt)
        {
            rideT += dt;
            if (dt > 0) fps += (1 / dt - fps) * Math.Min(1, dt * 2);
            hud.Tick(dt);
            hud.Line(ride.sim, runStats, metric, rideT, new HudStats { fps = fps, chunks = terrain.Selected, triangles = terrain.Triangles, trees = 0, camMode = "chase" });
            var trial = mode is TrialMode ? trialMode.trial : null;
            var f = trial?.course?.finish;
            hud.Trial(dt, trial, metric, cam, f == null ? default : WorldFrame.ToUnity(f[0], f[1], ride.ground.groundHeight(f[0], f[1]) + 6));
            var o = mode is OutrunMode ? outrunMode.outrun : null;
            hud.Outrun(o, metric, "F");
            // the end card: TS shows EATEN once the eat sequence is done (not ported: 1.5 s caught), ESCAPED 2.5 s in
            if (o != null && !hud.outrunCardOpen && (o.phase == OutrunPhase.caught && o.t > 1.5 || o.phase == OutrunPhase.escaped && o.t > 2.5))
                hud.ShowOutrunCard(o, o.phase == OutrunPhase.caught);
            hud.input.Update(inputView, controls.input, Gamepad.current);
        }

        /// <summary>a plain chase camera behind the rider, swung to the direction of travel (the spike's; U-59 replaces it)</summary>
        void Chase(float dt)
        {
            const float Distance = 7, Height = 2.6f, LookAhead = 4, Follow = 4, Clearance = 1.8f;
            var s = ride.sim;
            float want = s.speed > 1.5 ? Mathf.Atan2((float)s.vx, (float)s.vy) * Mathf.Rad2Deg : WorldFrame.Yaw(s.heading);
            chaseYaw = dt > 0 ? Mathf.LerpAngle(chaseYaw, want, 1 - Mathf.Exp(-Follow * dt)) : want;
            var target = ride.pose.position;
            var back = Quaternion.Euler(0, chaseYaw, 0) * Vector3.forward;
            var pos = target - back * Distance + Vector3.up * Height;
            var (px, py, _) = WorldFrame.ToPack(pos);
            pos.y = Mathf.Max(pos.y, WorldFrame.ToUnity(px, py, stream.Reader.DemHeight(px, py) + Clearance).y);
            cam.transform.position = pos;
            cam.transform.LookAt(target + back * LookAhead + Vector3.up * 0.8f);
            cam.fieldOfView = 68; // TS Settings fov
            cam.nearClipPlane = 0.1f;
        }
    }
}
