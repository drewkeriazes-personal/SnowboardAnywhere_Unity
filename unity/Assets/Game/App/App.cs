using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Spike.Terrain;
using UnityEngine;
using UnityEngine.InputSystem;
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
    /// been live that long (default 8 s) and quits; `-mapStill &lt;dir&gt;` (U-70) opens the map from the menu once it is live and
    /// saves `unity-map2d.png` and, once the terrain has settled under it, the mountain view `unity-mountain.png`, then quits.
    /// Map (U-70): the full map and the mountain view over the ride (MapScreen), the rider held still. FEAT-456 (U-73): the
    /// HUD (Game/UI/Hud) rides over the Ride state, fed by RunStats, the rider's tricks and presses and the modes' news;
    /// `-inputView` turns the input display on (the TS setting, off by default, until U-72's Settings). Units are imperial,
    /// the TS default.
    /// </summary>
    public sealed class App : MonoBehaviour
    {
        /// <summary>Map: the full map over the ride (U-70, TS MapState), the rider held still</summary>
        public enum State { Menu, Ride, Map }

        [Tooltip("Folder holding the packs (packs/<slug>/meta.json). Blank: the SBA_PACKS variable, else <repo>/../packs")]
        public string packsDir = "";
        public string packSlug = "vail";
        [Tooltip("The run RIDE starts at (RunStart, the TS time trial's way)")]
        public string startRun = "Born Free";
        public Material terrainMaterial;
        [Tooltip("A URP Lit material for the stand-in rider and ghosts (their colours come from a property block)")]
        public Material figureMaterial;
        public InputActionAsset actions;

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
        /// <summary>the mode sims, made on their first RIDE (null before)</summary>
        public TimeTrial trial => trialMode?.trial;
        public Outrun outrun => outrunMode?.outrun;
        /// <summary>U-70: the full map and the mountain view</summary>
        public MapScreen map { get; private set; }
        /// <summary>U-70: the map drop-in the next ride starts at (`spawn:&lt;slug&gt;`), [x, y, heading], or null</summary>
        public double[] spawn { get; private set; }
        public ISaveStore saves { get; private set; }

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
        float chaseYaw;
        /// <summary>seconds on the shot (from the menu going live)</summary>
        double t;
        string stillPath;
        float stillAt = 8;
        int stillFrames = -1;
        string mapStillDir;
        /// <summary>the ride's clock (s, the conditions hold) and the smoothed frame rate</summary>
        double rideT, fps = 60;
        HudStill hudStill;
        PanelSettings panel;

        void Start()
        {
            stream = PackStream.Open(packSlug, packsDir);
            var pack = stream.Reader;
            start = RunStart.Find(pack.Features, startRun) ?? throw new InvalidOperationException($"{packSlug} has no run named {startRun}");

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

            menu = new MainMenu(Info(pack, shot, $"Starts at {startRun}"));
            menu.Ride += OnRide;
            menu.Map += OnMenuMap;
            menu.ResetStart += () => { Spawn.Reset(saves, packSlug); SetSpawn(null); };
            saves = FileSaveStore.inFolder(Application.persistentDataPath);
            SetSpawn(Spawn.Load(saves, packSlug));
            map = BuildMap(pack);
            var doc = gameObject.AddComponent<UIDocument>();
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-menuStill");
            if (i >= 0 && i + 1 < args.Length) stillPath = args[i + 1];
            i = Array.IndexOf(args, "-mapStill");
            if (i >= 0 && i + 1 < args.Length) mapStillDir = args[i + 1];
            hudStill = HudStill.FromArgs(args);

            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            // CSS px times the device pixel ratio, as the TS menu: Screen.dpi / 96 (Windows display scaling, Retina);
            // 1 for the menu, map and HUD stills, which compare against TS at a ratio of 1. U-72's UI scale multiplies this.
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = stillPath == null && mapStillDir == null && hudStill == null && Screen.dpi > 0 ? Screen.dpi / 96f : 1;
            doc.panelSettings = panel;
            hud = new Hud { onRetry = () => { mode.End(ride); Place(); }, onExit = () => { mode.End(ride); mode = new FreeRide(); } };
            doc.rootVisualElement.Add(hud.el);
            doc.rootVisualElement.Add(menu.el);
            doc.rootVisualElement.Add(map.el);
            i = Array.IndexOf(args, "-menuStillAt");
            if (i >= 0 && i + 1 < args.Length) stillAt = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            inputView = Array.IndexOf(args, "-inputView") >= 0;

            EnterMenu();
        }

        /// <summary>the title, facts and the resort card's line, as TS MainMenu builds them (imperial, the TS default)</summary>
        static MenuInfo Info(SnowboardAnywhere.Pack.PackReader pack, AttractShot shot, string startLabel)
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
                resortName = pack.Meta.Name ?? pack.Meta.Slug, resortMeta = string.Join(" · ", meta), start = startLabel, built = 1,
            };
        }

        void OnDestroy()
        {
            controls?.Dispose();
            menu?.Dispose();
            if (panel != null) Destroy(panel);
        }

        /// <summary>RIDE: the ride in the mode on the cards</summary>
        void OnRide(Mode m)
        {
            Ride();
            mode = m == Mode.trial ? Trials() : m == Mode.outrun ? Outruns()
                : (RideMode)new FreeRide();
            EnterRide();
        }

        /// <summary>the ride, made on the first one, with the HUD's side of the news (TS HudEvents): toasts and the after-run card</summary>
        RideSession Ride()
        {
            if (ride != null) return ride;
            ride = new RideSession(stream);
            var r = ride.sim;
            r.onTrick = n => hud.Toast(n, HudText.TrickMs);
            r.onWashout = side => hud.Toast(HudText.Washout(side), HudText.TrickMs);
            r.onPress = (how, dir, time, dist, sw, from) => hud.Toast(HudText.PressToast(how, dir, time, dist, sw, from, metric, saves, packSlug), HudText.PressMs);
            runStats = new RunStats(stream.Reader.Features, saves) { onRunEnd = s => hud.ShowRunCard(s, metric) };
            return ride;
        }

        TrialMode Trials() => trialMode ??= new TrialMode(packSlug, stream.Reader.Features, startRun, saves, hud.OnTrialEvent);

        OutrunMode Outruns() => outrunMode ??= new OutrunMode(Ride(), packSlug, saves, figureMaterial, e => { if (e.kind == OutrunEventKind.second) hud.Toast(HudText.Second, HudText.SecondMs); });

        /// <summary>TS OutrunMode.start's toast</summary>
        void OutrunToast() => hud.Toast(outrun.baseMissing ? "Outrun: no base on this pack, so it is endless" : outrun.cfg.escape == Escape.@base ? "Outrun: reach the base" : "Outrun: survive", 3000);

        /// <summary>"or drop in from the map": the ride in that mode with the map open over it; an Outrun starts once it closes</summary>
        void OnMenuMap(Mode m)
        {
            outrunAfterMap = m == Mode.outrun;
            if (outrunAfterMap) Outruns();
            OnRide(outrunAfterMap ? Mode.free : m);
            OpenMap();
        }

        /// <summary>Esc while riding (and the play mode test): end the mode and go back to the menu</summary>
        public void BackToMenu()
        {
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
            t = 0;
            PlaceEye();
            if (menu.ready) ghosts.Restart(cam);
        }

        void EnterRide()
        {
            state = State.Ride;
            menu.Hide();
            ghosts.visible = false;
            ride.sim.discipline = menu.discipline == "ski" ? Discipline.ski : Discipline.board;
            controls = new RideControls(actions);
            rider.visible = true;
            Place();
            Chase(0);
        }

        /// <summary>the rider at the ride's start: the map drop-in if there is one, else the top of the start run</summary>
        void Place()
        {
            runStats.end(); // a restart closes the run (it counts if it was a real one)
            hud.HideOutrunCard();
            var at = spawn != null ? new StartPoint { x = spawn[0], y = spawn[1], heading = spawn[2] } : new StartPoint { x = start.x, y = start.y, heading = start.heading, groomed = start.groomed };
            mode.Begin(ride, at);
            if (mode is OutrunMode) OutrunToast();
            rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
        }

        void Update()
        {
            float dt = Time.deltaTime;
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
                busy = () => !terrain.Settled, metric = () => false, // imperial, the TS default, until U-72's Units setting
                rider = () => ride == null ? Vector3.zero : new Vector3((float)ride.sim.x, (float)ride.sim.y, (float)ride.sim.z),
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
            dropSpots ??= new LiftRide(ride.ground, stream.Reader.Features.Buildings, null, ride.colliders.collider.blocked);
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
            var n = ride.ground.groundNormal(x, y, new double[3]);
            return Js.hypot(n[0], n[1]) > 0.02 ? Math.Atan2(n[0], n[1]) : 0;
        }

        /// <summary>M while riding, or "or drop in from the map" on the menu (which rides first, as TS Modes.fromMenu)</summary>
        public void OpenMap()
        {
            if (state != State.Ride) return;
            state = State.Map;
            var m = map.map;
            m.riderX = ride.sim.x; m.riderY = ride.sim.y;
            m.spawnPos = spawn != null ? new[] { spawn[0], spawn[1] } : new[] { start.x, start.y };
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
                Trials().Use(z.course.id);
                mode = trialMode;
                mode.Begin(ride, new StartPoint { x = x, y = y, heading = h });
            }
            else
            {
                if (mode is TrialMode tm && tm.trial.state != TrialState.idle) tm.trial.cancel("Moved"); // TS modes.interrupt
                ride.Place(x, y, h, false);
            }
            rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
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
                if (hudStill != null) { menu.Pick(hudStill.mode); OnRide(hudStill.mode); }
                return;
            }
            t += dt;
            PlaceEye();
            ghosts.Update(dt);
            if (stillPath == null) return;
            if (stillFrames < 0 && t >= stillAt)
            {
                ScreenCapture.CaptureScreenshot(stillPath);
                Debug.Log($"App: menu still {stillPath} at {t:F1} s, {ghosts.shown} of {ghosts.count} ghosts out");
                stillFrames = 0;
            }
            else if (stillFrames >= 0 && ++stillFrames > 3) Application.Quit();
        }

        void PlaceEye() => EyeCamera.Place(cam, shot.Pose(t), stream.GroundNow);

        void RideFrame(float dt)
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { BackToMenu(); return; }
            // U-70: M, or D-pad right on a pad (README), opens the map
            if ((Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame) || (Gamepad.current != null && Gamepad.current.dpad.right.wasPressedThisFrame)) { OpenMap(); return; }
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
