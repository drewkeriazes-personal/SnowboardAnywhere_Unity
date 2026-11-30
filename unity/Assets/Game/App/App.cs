using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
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
    /// been live that long (default 8 s) and quits.
    /// </summary>
    public sealed class App : MonoBehaviour
    {
        public enum State { Menu, Ride }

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
        /// <summary>made on the first RIDE, kept for the next</summary>
        public RideSession ride { get; private set; }
        /// <summary>the mode sims, made on their first RIDE (null before)</summary>
        public TimeTrial trial => trialMode?.trial;
        public Outrun outrun => outrunMode?.outrun;
        /// <summary>Outrun's monsters, its eat sequence and the end card's line (null before its first RIDE; the card null until the end)</summary>
        public Monsters monsters => outrunMode?.monsters;
        public MonsterEat eat => outrunMode?.eat;
        public string outrunCard => outrunMode?.card;
        /// <summary>fixes every Outrun run's seed (tests, `-outrunSeed n`); null: a fresh seed each run, as TS</summary>
        public uint? outrunSeed;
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
        ISaveStore saves;
        Figure rider;
        float chaseYaw;
        /// <summary>seconds on the shot (from the menu going live)</summary>
        double t;
        string stillPath;
        float stillAt = 8;
        int stillFrames = -1;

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
            var doc = gameObject.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize; // CSS px, as the TS menu at a device pixel ratio of 1
            doc.panelSettings = ps;
            doc.rootVisualElement.Add(menu.el);

            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-menuStill");
            if (i >= 0 && i + 1 < args.Length) stillPath = args[i + 1];
            i = Array.IndexOf(args, "-menuStillAt");
            if (i >= 0 && i + 1 < args.Length) stillAt = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            i = Array.IndexOf(args, "-outrunSeed");
            if (i >= 0 && i + 1 < args.Length) outrunSeed = uint.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);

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

        void OnDestroy() => controls?.Dispose();

        /// <summary>RIDE: the ride in the mode on the cards</summary>
        void OnRide(Mode m)
        {
            ride ??= new RideSession(stream);
            people ??= new StaticPeople(stream.Reader, ride.ground, ride.colliders);
            saves ??= FileSaveStore.inFolder(Application.persistentDataPath);
            mode = m == Mode.trial ? trialMode ??= new TrialMode(packSlug, stream.Reader.Features, startRun, saves)
                : m == Mode.outrun ? outrunMode ??= new OutrunMode(ride, packSlug, saves, outrunSeed)
                : (RideMode)new FreeRide();
            EnterRide();
        }

        /// <summary>Esc while riding (and the play mode test): end the mode and go back to the menu</summary>
        public void BackToMenu()
        {
            mode?.End(ride);
            mode = null;
            EnterMenu();
        }

        void EnterMenu()
        {
            state = State.Menu;
            controls?.Dispose();
            controls = null;
            rider.visible = false;
            ghosts.visible = true;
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

        void Place()
        {
            mode.Begin(ride, start);
            rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
        }

        void Update()
        {
            float dt = Time.deltaTime;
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
            if (controls.restartPressed) { mode.End(ride); Place(); Chase(dt); }
            else Step(dt, controls.Read(ride.sim));
        }

        /// <summary>
        /// One ride frame with this input (the play mode tests call it with scripted input): the mode first, then the
        /// rider's steps, as TS RideFrame runs modes.update before rider.update; then the people round the rider (TS
        /// people.maintain), the rider drawn and the camera. While the mode holds the rider (Outrun's eat sequence), it
        /// draws the rider and the camera and the rider takes no steps.
        /// </summary>
        public void Step(double dt, Sim.Input input)
        {
            mode.Frame(ride, dt, input.tuck);
            if (mode.Holds(rider, cam, (float)dt)) return;
            ride.Tick(dt, input);
            people.Maintain(ride.sim.x, ride.sim.y);
            rider.visible = true;
            rider.Pose(ride.pose.position, ride.pose.rotation, ride.pose.board);
            Chase((float)dt);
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
