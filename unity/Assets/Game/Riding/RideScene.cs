using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Roads;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.Vfx;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>What the scene shows this frame, which says what moves (TS RideFrame's FramePlan.drive).</summary>
    public enum RideView
    {
        /// <summary>the menu's eye camera on the resort; the rider hidden</summary>
        Menu,
        /// <summary>riding: the ride camera follows the rider</summary>
        Riding,
        /// <summary>the map is open: the rider held, the lifts run on, the camera stays (the map moves it in the mountain view)</summary>
        Held,
        /// <summary>the pause menu: nothing moves</summary>
        Paused,
    }

    /// <summary>
    /// FEAT-478: the production ride scene (TS session/World.ts and states/RideFrame.ts): the resort drawn round the one
    /// camera, and the rider who rides it. <see cref="Build"/> makes each part in a named step, with what it needs passed
    /// in; App makes it once at start (the menu shows the same resort) and calls it each frame:
    /// <see cref="Ride"/> from Update while riding (the wells, the sim step, then what follows the rider on the render pose)
    /// and <see cref="LateFrame"/> from LateUpdate in every state (the camera, then the lens, tree fade and canopy light
    /// that read it, then the world kept round the rider, or the camera when it is detached or on the menu). The terrain,
    /// trees, roads, bridges, sky clouds and falling snow stream round the camera in their own updates.
    /// The lifts are ridden through the session's LiftRide (E in the gold ring). Not here yet: the rider's own chair and the
    /// seated pose (#470), and (#173) the storm's growing new snow, the trees' snow of the day (TS treeSnowState), the
    /// landmark toast.
    /// </summary>
    public sealed class RideScene : MonoBehaviour
    {
        /// <summary>TS Session NEW_SNOW: the New snow setting as the snow cover 0..1 (FEAT-105)</summary>
        static readonly Dictionary<string, double> NewSnowCover = new Dictionary<string, double> { ["none"] = 0, ["dusting"] = 0.25, ["6in"] = 0.6, ["powder"] = 1 };

        public RideSession Session { get; private set; }
        public RideDriver Driver { get; private set; }
        public TerrainLod Terrain { get; private set; }
        public TreeRenderer Trees { get; private set; }
        public Rocks Rocks { get; private set; }
        public Shrubs Shrubs { get; private set; }
        public SkyRig Sky { get; private set; }
        public RideCamera RideCamera { get; private set; }
        /// <summary>null until the first ride frame</summary>
        public CameraRig Rig => RideCamera.Rig;
        /// <summary>the free camera is off the rider (TS RideFrame.detached): the rider stands still and the world follows the camera</summary>
        public bool Detached => Rig != null && Rig.Detached;
        /// <summary>the weather drawn is a storm (the horizon's names hide in it)</summary>
        public bool Storm => _cover == Cover.Storm;
        /// <summary>the rider's body, for a mode that draws the rider itself (Outrun's eat sequence)</summary>
        public Transform RiderBody => _view.Group;
        /// <summary>the time trial's gates, route and ghost (null if they failed to build)</summary>
        public TrialWorld Trial { get; private set; }
        /// <summary>the boundary rope the out of bounds dice read (null: the pack has none, or the props failed to build)</summary>
        public Boundary Boundary => _props?.rope?.boundary;
        /// <summary>the rope is drawn (TS BoundaryRope.visible: hidden, the out of bounds yeti is off with it)</summary>
        public bool RopeVisible => _props?.rope != null && _props.rope.Visible;
        /// <summary>degrees on the camera's field of view (Outrun's boost, TS Modes.fovBoost)</summary>
        public float FovBoost { get; set; }
        /// <summary>the lifts (null if they failed to build): the lift ride and Outrun ride them</summary>
        public LiftNetwork Lifts => _lifts;
        /// <summary>the stand's generated stems that are solid round the rider</summary>
        public StemColliders Stems => _stems;
        /// <summary>how many times faster the tracks and prints fill in now (the weather)</summary>
        public float TrackFillRate => _tracks.fillRate;
        /// <summary>the track sections laid this session and not yet cleared or overwritten</summary>
        public int TrackSections => _tracks.Sections;

        /// <summary>the profiler markers of the scene's own render passes: the sky and clouds, the lens, the snow effects</summary>
        public static IEnumerable<string> PassMarkers =>
            AtmospherePass.Markers.Concat(LensPass.Samplers.Select(s => s.name)).Append(SnowVfxPass.Sampler.name);

        GameOptions _options;
        /// <summary>the settings last applied, which the live options sit over</summary>
        Settings _settings;
        Camera _cam;
        RiderView _view;
        Bridges _bridges;
        Roads.Roads _roads;
        LiftNetwork _lifts;
        LiftLines _liftLines;
        WorldProps _props;
        SnowVfx _vfx;
        TreeSnowShed _shed;
        StemColliders _stems;
        SnowDeform _deform;
        SnowTracks _tracks;
        BootTrail _prints;
        RideSounds _sounds;
        RiderSounds _riderSounds;
        MusicPlayer _music;
        GoggleLens _lens;
        readonly TreeFade _fade = new TreeFade();
        bool _seeThroughTrees = true, _speedFov, _camShake;
        float _fov = 68, _fpShake;
        double _snowCover, _elapsed;
        /// <summary>the top of the resort (m) for the rider's snow, fixed once the lifts are built</summary>
        double _resortTop;
        Cover _cover = Cover.Scattered;
        SnowDay _day = SnowDay.mid;
        /// <summary>the frame <see cref="EndFrame"/> last stepped the sounds in (LateFrame steps them on frames without one)</summary>
        int _soundsFrame = -1;

        /// <summary>
        /// The scene for this pack round <paramref name="cam"/> (the main camera, which the menu's eye camera also moves),
        /// drawn with <paramref name="assets"/>, under the command-line <paramref name="options"/>. Call
        /// <see cref="ApplySettings"/> with "init" before the first frame.
        /// </summary>
        public static RideScene Build(PackStream stream, Camera cam, RideAssets assets, GameOptions options)
        {
            var scene = new GameObject("Ride scene").AddComponent<RideScene>();
            scene.Init(stream, cam, assets, options);
            return scene;
        }

        void Init(PackStream stream, Camera cam, RideAssets assets, GameOptions options)
        {
            _options = options;
            _cam = cam;
            var pack = stream.Reader;
            Step("sky", () => BuildSky(pack));
            Step("terrain", () => BuildTerrain(stream, assets.Terrain));
            Step("trees", () => BuildTrees(pack, assets));
            Step("bridges and roads", () => BuildBridgesAndRoads(pack, assets.Roads));
            Step("rider session", () => BuildRide(stream));
            Step("rocks and shrubs", () => BuildRocksAndShrubs(stream));
            Optional("buildings", () => BuildBuildings(pack, assets.Buildings));
            Optional("lifts", () => BuildLifts(stream));
            _resortTop = DaySnow.ResortTop(_lifts?.All.Select(l => l.top[2]), Session.Pack.Meta.ZMax);
            Optional("props", () => BuildProps(pack));
            Step("snow", () => BuildSnow(assets));
            Step("tree snow", BuildTreeSnow);
            Step("rider", BuildRider);
            Optional("time trial", BuildTrial);
            Step("camera", BuildCamera);
            Step("sound", BuildSound);
            TerrainLod.SetMogulDebug(_options.DebugMoguls);
            _options.Changed += OnOption;
        }

        /// <summary>a part the ride needs: its failure names it and stops the build</summary>
        static void Step(string part, Action build)
        {
            try { build(); }
            catch (Exception e) { throw new InvalidOperationException($"the ride scene's {part} failed to build", e); }
        }

        /// <summary>scenery the ride works without: a failure is logged and the resort comes up without it</summary>
        static void Optional(string part, Action build)
        {
            try { build(); }
            catch (Exception e) { Debug.LogError($"RideScene: the {part} failed to build; the resort comes up without them.\n{e}"); }
        }

        // ---------------------------------------------------------------- setup steps (the lead notes on #91)

        /// <summary>U-56: the sky once per session; the ride camera without URP post-processing (the atmosphere pass tone maps)</summary>
        void BuildSky(SnowboardAnywhere.Pack.PackReader pack)
        {
            Sky = SkyRig.Create(pack.Meta, _options.TimeNow, _options.Hour);
            Sky.transform.SetParent(transform, false);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        }

        /// <summary>U-41: the terrain round the camera, with the mogul season (U-43); the wells come with the trees</summary>
        void BuildTerrain(PackStream stream, Material material)
        {
            Sim.Moguls.Shape = MogulShapeOption();
            Terrain = Child<TerrainLod>("Terrain");
            Terrain.material = material;
            Terrain.focus = _cam.transform;
            Terrain.Init(stream);
        }

        /// <summary>-mogulShape, or the ported field when it is absent or does not parse</summary>
        MogulShape MogulShapeOption()
        {
            try { return MogulShape.Parse(_options.MogulShape); }
            catch (FormatException e)
            {
                Debug.LogWarning($"-mogulShape ignored: {e.Message}");
                return MogulShape.Ported;
            }
        }

        /// <summary>U-45: the forest for this camera; U-48: the wells in the terrain from its cells</summary>
        void BuildTrees(SnowboardAnywhere.Pack.PackReader pack, RideAssets assets)
        {
            Trees = Child<TreeRenderer>("Trees");
            Trees.cull = assets.TreeCull;
            Trees.nearShader = assets.TreeNear;
            Trees.farShader = assets.TreeFar;
            Trees.bakeShader = assets.TreeBake;
            Trees.clumpShader = assets.Clumps;
            Trees.clumpBakeShader = assets.ClumpBake;
            Trees.rockShader = assets.Rocks;
            Trees.terrainMaterial = assets.Terrain;
            Trees.targetCamera = _cam;
            Trees.Init(pack);
            Terrain.SetTrees(new TreeCellSource(pack, () => Trees.Stream?.Cells));
        }

        /// <summary>the rocks and the shrubs: drawn by the forest's renderer, hit and brushed through the rider's collider</summary>
        void BuildRocksAndShrubs(PackStream stream)
        {
            var ground = Terrain.Moguls.Ground;
            Rocks = new Rocks(stream, ground, Trees, Session.Colliders);
            Shrubs = new Shrubs(stream.Reader, ground, Trees, Session.Colliders);
            _stems = new StemColliders(() => Trees.Stream?.Cells, Session.Colliders);
        }

        /// <summary>U-54: the bridges (their decks are ridden) and the roads draped on the terrain</summary>
        void BuildBridgesAndRoads(SnowboardAnywhere.Pack.PackReader pack, Shader shader)
        {
            _bridges = Child<Bridges>("Bridges");
            _bridges.shader = shader;
            _bridges.focus = _cam.transform;
            _bridges.Init(pack, _options.BridgeGuess);
            _roads = Child<Roads.Roads>("Roads");
            _roads.shader = shader;
            _roads.focus = _cam.transform;
            _roads.decks = _bridges.Decks;
            _roads.Init(Terrain, _options.RoadsOnSnow);
        }

        /// <summary>
        /// U-29: the rider on the terrain's ground (the trench, moguls and wells, U-48) with the bridge decks over it (U-54,
        /// TS Pack.groundHeight); the bridge railings go into its collider
        /// </summary>
        void BuildRide(PackStream stream)
        {
            var ground = Terrain.Moguls.Ground;
            Session = new RideSession(stream, ground, new DeckGround(ground, _bridges.Decks));
            _bridges.feed = Session.Colliders;
            Driver = Child<RideDriver>("Rider");
            Driver.Host(Session);
        }

        /// <summary>U-53: the buildings, solid; shown at once (TerrainLod has no TS groundReady for BUG-088's wait yet)</summary>
        void BuildBuildings(SnowboardAnywhere.Pack.PackReader pack, Material material)
        {
            // shortcut: no GroundReady, so the buildings show before the ground under them is real (TS BUG-088); revisit when TerrainLod has groundReady, #173
            var buildings = Child<Buildings.Buildings>("Buildings");
            buildings.material = material;
            buildings.Build(pack.Features, Session.Colliders);
        }

        /// <summary>
        /// U-52: the lifts and the lift lines, whose ropes are walls the setting switches; the session's lift ride on them,
        /// its boarding zone the gold ring (-boardRange sets both, TS Session.ts) and a maze's corral (TS FEAT-073)
        /// </summary>
        void BuildLifts(PackStream stream)
        {
            var feed = Session.Colliders;
            double range = _options.BoardRange ?? LiftRide.BOARD_RANGE;
            _lifts = new LiftNetwork(stream, transform, range);
            _liftLines = new LiftLines(stream, _lifts.All, new LiftLineColliders { Wall = feed.Wall, SetWall = feed.SetWall, Blocked = feed.Collider.blocked }, transform);
            var buildings = stream.Reader.Features.Buildings;
            var ride = new LiftRide(Session.RiderGround, buildings, _lifts, feed.Collider.blocked) { boardRange = range };
            ride.gate = (l, x, y) => _liftLines.InGate((LiftRuntime)l, x, y);
            Session.Lift = ride;
        }

        /// <summary>SLOW signs, landmarks, the boundary rope, trial gates; posts are solid</summary>
        void BuildProps(SnowboardAnywhere.Pack.PackReader pack)
        {
            _props = new WorldProps(pack, Session.Colliders);
            _props.root.transform.SetParent(transform, false);
        }

        /// <summary>U-50: the spray, the landing burst and the falling snow, lit by the sky; U-49 and U-51: the tracks and prints</summary>
        void BuildSnow(RideAssets assets)
        {
            _vfx = SnowVfx.Create(Sky, (x, y) => Terrain.SurfaceHeight(x, y));
            _vfx.transform.SetParent(transform, false);
            _deform = new SnowDeform();
            _tracks = new SnowTracks(Session.Ground, new Material(assets.Tracks), new Material(assets.TrackStamp), _deform, transform);
            _prints = new BootTrail(Session.Ground, assets.Bootprints, assets.PrintStamp, _deform, transform);
        }

        /// <summary>U-47: snow off the trees the rider brushes, into U-50's spray; stepped by <see cref="Ride"/>, not its own LateUpdate</summary>
        void BuildTreeSnow()
        {
            _shed = Child<TreeSnowShed>("Tree snow");
            _shed.trees = Trees;
            _shed.Puffs = TreeSnowShed.Unity(_vfx.Spray.Emit, _vfx.Spray.Commit);
            _shed.enabled = false;
        }

        /// <summary>
        /// U-61: the rider's body, its eyes the cameras' (first person and the helmet cam on the head bone); the skating boot
        /// stands on the pack's snow and leaves a print with the boot sink each time it comes down (TS footPlant)
        /// </summary>
        void BuildRider()
        {
            _view = new RiderView(Driver.transform) { Bumps = new PackBumps(Session.Ground), Ground = Session.Ground };
            _view.OnPlant = p => _prints.prints.Add(p, Session.Rider.Sink);
            Driver.EyeSource = _view.Eye;
            Driver.BumpAbsorb = _view.Absorb;
            ShowRider(false);
        }

        /// <summary>the time trial's world on the rider's ground, off until the Time trial mode rides</summary>
        void BuildTrial()
        {
            Trial = new TrialWorld(transform, Session.RiderGround, _props?.gates, _tracks);
            Trial.SetEnabled(false);
        }

        /// <summary>U-59: the ride camera on the driver, run by <see cref="LateFrame"/>; U-58: the goggle lens on it</summary>
        void BuildCamera()
        {
            RideCamera = _cam.gameObject.AddComponent<RideCamera>();
            RideCamera.Target = Driver;
            RideCamera.HostDriven = true;
            _lens = _cam.gameObject.AddComponent<GoggleLens>();
            _lens.ThroughGoggles = false;
        }

        /// <summary>U-76: the ride sounds on the rider; U-77: the music</summary>
        void BuildSound()
        {
            _riderSounds = new RiderSounds(Session.Rider);
            _sounds = Child<RideSounds>("Ride sounds");
            _sounds.sounds = _riderSounds;
            _sounds.HostDriven = true; // stepped by EndFrame or LateFrame, so they hear a hit before it is cleared
            var music = new GameObject("Music", typeof(AudioSource));
            music.transform.SetParent(transform, false);
            _music = music.AddComponent<MusicPlayer>();
        }

        T Child<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.AddComponent<T>();
        }

        // ---------------------------------------------------------------- settings (the ride's half of TS Session applySettings)

        /// <summary>the settings onto the scene: "init" once, then the name of each setting that changed</summary>
        public void ApplySettings(Settings s, string what)
        {
            bool all = what == "init" || what == "reset";
            _settings = s;
            // picking the setting ends the option laid over it (TS Session.ts clears ?weather on a Weather pick; ?lens is
            // TS's boot-time Goggle lens, so a later pick wins); the reset re-applies through OnOption, then below
            if (what == "clouds") _options.Reset("weather");
            if (what == "goggleLens" || what == "outfit" || what == "reset") _options.Reset("lens");
            if (all) RideCamera.StartMode = StartCamera(s);
            _fov = (float)s.num("fov");
            _speedFov = s.on("speedFov");
            _camShake = s.on("camShake") && !s.on("reduceMotion"); // Reduce motion: no shakes (and no speed lines, RideOverlays)
            _fpShake = s.on("reduceMotion") ? 0 : (float)s.num("fpShake");
            (RideCamera.LookSpeed, RideCamera.InvertLookY) = ((float)s.num("lookSens"), s.on("invertLookY"));
            _seeThroughTrees = s.on("seeThroughTrees");
            _lens.Setting = LensSetting(s);
            _lens.Strength = (float)s.num("lensStrength");
            Trees.density = Mathf.Clamp((float)s.num("treeDensity"), 0.25f, 1);
            Trees.forest = Mathf.Clamp01((float)s.num("forestDensity"));
            Trees.castShadows = s.on("shadows");
            _deform.enabled = DeformOn(s);
            // the software-GPU runs: LOD1 cones from the camera out on the Low preset, no LOD0 cards
            Trees.lod0 = !(_options.LowGfx && s.str("quality") == "low");
            _vfx.Flakes = s.str("quality") == "high" ? FallingSnow.High : s.str("quality") == "medium" ? FallingSnow.Medium : FallingSnow.Low;
            _roads.SetOnSnow(s.on("roadsOnSnow") || _options.RoadsOnSnow);
            _liftLines?.SetEnabled(s.on("liftLines"));
            _lifts?.Markers.SetActive(s.on("showMarkers"));
            // shortcut: the storm's new snow does not grow as you ride, and the trees keep TreeRenderer's default snow (TS treeSnowState), #173
            if (all || what == "newSnow") _snowCover = NewSnowCover.TryGetValue(s.str("newSnow") ?? "none", out var c) ? c : 0;
            ApplyConditions(s);
            _sounds.SetVolume(s.SfxVolume, s.Muted);
            _music.Apply(s.MusicVolume, s.Muted, s.str("musicSource"), s.str("playlist"));
        }

        /// <summary>-cam fp over Settings > Camera (TS Session.ts)</summary>
        CameraMode StartCamera(Settings s) =>
            _options.Cam == CamOption.FirstPerson ? CameraMode.fp : Enum.TryParse(s.str("camera"), out CameraMode m) ? m : CameraMode.chase;

        string LensSetting(Settings s) => _options.Lens ?? s.str("goggleLens") ?? "rose";

        bool DeformOn(Settings s) => s.on("snowDeform") && s.str("quality") != "low" && !_options.NoDeform;

        /// <summary>a live option set or reset from the dev console (or a settings pick): the scene takes it now</summary>
        void OnOption(string name)
        {
            if (_settings == null) return; // before the first ApplySettings, which reads them all
            switch (name)
            {
                case "time":
                    Sky.Clock.SetTime(_options.TimeNow, _options.Hour);
                    ApplyConditions(_settings);
                    break;
                case "weather":
                case "valleyfog":
                    ApplyConditions(_settings);
                    break;
                case "lens": _lens.Setting = LensSetting(_settings); break;
                case "nodeform": _deform.enabled = DeformOn(_settings); break;
                case "debug": TerrainLod.SetMogulDebug(_options.DebugMoguls); break;
                case "cam": RideCamera.SetMode(StartCamera(_settings)); break;
            }
        }

        /// <summary>
        /// The conditions drawn (TS applySun, the weather and RideFrame.snowDay): the sun's hour and month, the weather (the
        /// command line's -weather and -valleyfog over the setting), the snow of the day under the board, on the rock and
        /// groomers, in the mogul fields and tree wells, and how fast old tracks fill in.
        /// </summary>
        void ApplyConditions(Settings s)
        {
            var clock = Sky.Clock;
            object tod = s["timeOfDay"];
            clock.Setting = tod is double hour ? SkyClock.Mode.Hour : tod as string == "now" ? SkyClock.Mode.Now : SkyClock.Mode.Pack;
            if (tod is double h) clock.SettingHour = h;
            int month = (int)s.num("month");
            clock.Month = month >= 1 && month <= 12 ? month : 2;
            var cover = _cover = Weather.Parse(_options.Cover ?? s.str("clouds") ?? "scattered") ?? Cover.Scattered;
            Sky.SetWeather(cover, s.on("valleyFog") || _options.ValleyFog); // applies the clock too
            _lens.Weather = Weather.Names[(int)cover];
            _tracks.fillRate = DaySnow.TrackFillRate(cover);

            var day = _day = Enum.TryParse(s.str("snowDay"), out SnowDay d) ? d : SnowDay.mid;
            var now = DateTime.UtcNow;
            int seasonMonth = clock.Live ? now.Month : clock.Month;
            Terrain.SetMoguls(_options.NoMoguls ? 0 : 1 - 0.6 * _snowCover, TerrainMoguls.SeasonCreep(seasonMonth, now.Year));
            Terrain.Wells.Sim.setSnow(Snowpack.snowpackState(seasonMonth, day, _snowCover), day);
            // the shrubs sink into the season's snowpack (-snowdepth sets one depth everywhere), and far off the plants show
            // through where it is thin
            var snowpack = Snowpack.snowpackState(seasonMonth, day, _snowCover, _options.SnowDepth);
            Shrubs.SetSnowpack(snowpack);
            TerrainLook.SetSnowpack(snowpack);
            ApplyDaySnow(); // the first frame has it too
        }

        /// <summary>
        /// The day's snow, each frame (TS RideFrame.snowDay; a live clock moves the hour): under the board, burying the
        /// rock to the lee of the falling snow's wind, and the groomers skied out through the day.
        /// </summary>
        void ApplyDaySnow()
        {
            double hour = Sky.Clock.Hour(DateTime.UtcNow);
            DaySnow.SetWorld(Session.Rider.SnowWorld, hour, _cover, _snowCover, _day, Session.Pack.Meta.ZMin, _resortTop);
            TerrainLook.SetSnowCover(_snowCover, _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, _day, _snowCover), DaySnow.Spring(_day));
        }

        // ---------------------------------------------------------------- the frame, in TS RideFrame's order

        /// <summary>
        /// One ride frame with this input (App.Step, before the mode's own frame and <see cref="EndFrame"/>): the wells round the rider (the camera when
        /// detached), the sim's steps (none while the free camera is detached, as TS), then on the render pose the body, the
        /// spray (before the tree snow, which puffs into the same ring), the snow off the trees, the tracks and the sounds.
        /// </summary>
        public void Ride(double dt, Sim.Input input, bool interact = false)
        {
            var r = Session.Rider;
            bool detached = Detached;
            Driver.Detached = detached;
            var (fx, fy) = Focus(detached);
            Terrain.Wells.Follow(fx, fy);
            _stems.Update(r.X, r.Y); // before the step: a restart's stems are solid on its first step
            if (!detached) Driver.Tick(dt, input, interact);
            else Session.Hold();
            bool seated = Driver.LiftAirborne; // TS onLift && liftRide.airborneRide: on a chair or in a gondola
            ShowRider(true);
            DrawRider((float)dt, input.Tuck, input.Grab, seated);
            _vfx.Ride(r, Session.Pose.Position, (float)dt, seated);
            double thump = _shed.Step(Driver.Brush, dt, Driver.Brushing);
            SnowTrail.Frame(_tracks, _deform, r, (float)dt, _prints, seated);
            _riderSounds.tuck = input.Tuck;
            _riderSounds.treeThump = thump;
            _riderSounds.onLift = Session.OnLift;
            _riderSounds.chairPassed = Session.OnLift && Session.Lift.passedTower;
        }

        /// <summary>
        /// The end of a ride frame, after the mode's (TS RideFrame.update): the ride sounds hear this frame's hits, then the
        /// hits are cleared, so a frame without a step (paused, the map, held) hears none.
        /// </summary>
        public void EndFrame(double dt)
        {
            _sounds.Step(dt);
            _soundsFrame = Time.frameCount;
            var r = Session.Rider;
            r.LastHit = ""; r.HitSpeed = 0;
        }

        /// <summary>the rider placed (a start, a restart, a drop-in): the body there, the camera behind it, the old spray gone (TS BUG-147)</summary>
        public void OnPlaced()
        {
            DrawRider(0, false, false, false);
            _vfx.Spray.Clear();
            Rig?.Snap();
        }

        /// <summary>
        /// After every Update (App's LateUpdate): the camera (riding), the lens, tree fade and canopy light that read it, then
        /// the lifts, lift lines and props kept round the streaming focus.
        /// </summary>
        public void LateFrame(float dt, RideView view)
        {
            if (view == RideView.Menu) ShowRider(false);
            if (_soundsFrame != Time.frameCount) _sounds.Step(dt);
            _sounds.Paused = _music.Paused = view == RideView.Paused; // TS PausedState's duck: effects off, the music at 0.3
            var rig = Rig;
            if (rig != null)
            {
                rig.baseFov = _fov + FovBoost; // Settings > Camera: the rig is made on the first ride frame, so these go on each frame
                rig.speedFov = _speedFov;
                rig.camShake = _camShake;
                rig.fpShake = _fpShake;
            }
            if (view == RideView.Riding) RideCamera.Frame(dt);
            rig = Rig;
            bool onRider = view != RideView.Menu && rig != null;
            // U-58: through the goggles in first person only; the helmet cam is a GoPro, untinted (TS cam.mode === 'fp')
            _lens.ThroughGoggles = onRider && rig.mode == CameraMode.fp;
            var r = Session.Rider;
            // FEAT-155: third person only
            if (onRider) _fade.Update(_cam, r.X, r.Y, r.Z, r.Vx, r.Vy, Driver.GroundHeight, dt, _seeThroughTrees && !rig.Detached && !rig.FirstPerson);
            else TreeFade.Off();
            // FEAT-330: the light under the canopy where the viewer is
            Sky.Light.SetCanopy(Trees.Canopy);
            Sky.Apply();
            if (view == RideView.Paused) return;
            _elapsed += dt;
            bool detached = !onRider || rig.Detached;
            var (fx, fy) = Focus(detached);
            if (detached) Terrain.Wells.Follow(fx, fy);
            var (rx, ry) = view == RideView.Menu ? (fx, fy) : (r.X, r.Y);
            // BUG-058: the carried lift's carriers keep step with the rider. shortcut: the network's own carrier stands in
            // for the rider's chair (nothing hidden) until the rider's own chair and seated pose land, #470
            var lift = view == RideView.Riding && Driver.LiftAirborne ? (LiftRuntime)Session.Lift.lift : null;
            _lifts?.Update(_elapsed, null, lift, lift != null ? Session.Lift.up : 0);
            _lifts?.Maintain(dt, fx, fy);
            _liftLines?.Maintain(fx, fy);
            _props?.Maintain(dt, fx, fy, rx, ry); // shortcut: the landmark it returns gets no HUD toast yet, #173
            var (cx, cy, _) = WorldFrame.ToPack(_cam.transform.position);
            // shortcut: no prefetch point ahead of the rider, the cells stream round the focus and the camera, #399
            Rocks.Update(fx, fy, cx, cy);
            ApplyDaySnow();
            // boulder tops fill three times faster than the slopes; the caps lean to the lee of the snowfall's wind
            Rocks.SetSnow(Math.Min(1, _snowCover * 3), _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
            Shrubs.NearRadius = Trees.NearRadius;
            Shrubs.Update(cx, cy, fx, fy);
        }

        /// <summary>the streaming focus (TS RideFrame fx, fy): the rider, or the camera when it is off the rider</summary>
        (double x, double y) Focus(bool onCamera)
        {
            if (!onCamera) return (Session.Rider.X, Session.Rider.Y);
            var (x, y, _) = WorldFrame.ToPack(_cam.transform.position);
            return (x, y);
        }

        /// <summary>TS RiderView.update on the render pose, drawn for first person in the first person and helmet cams (U-60)</summary>
        void DrawRider(float dt, bool tuck, bool grab, bool seated)
        {
            var r = Session.Rider;
            _view.FirstPerson = Rig != null && Rig.FirstPerson;
            r.ApplyRenderPose();
            try { _view.Update(r, dt, tuck, grab, seated); }
            finally { r.RestoreSimPose(); }
        }

        /// <summary>
        /// FEAT-152 (TS RideFrame): the snow wall kept ahead of the player's board set down in powder, every ride frame;
        /// none while the rider is hidden or `held` (being eaten)
        /// </summary>
        public void HoldPowder(bool held)
        {
            var h = _view.PowderHold;
            SnowDeform.SetHold(h.x, h.y, h.fx, h.fy, !held && _view.Group.gameObject.activeSelf ? h.k : 0);
        }

        /// <summary>the outfit's colours on the rider (TS Session's settings outfit, applied as the settings change)</summary>
        public void ApplyOutfit(Settings s)
        {
            var o = s.obj("outfit");
            string C(string k) => o != null && o.TryGetValue(k, out var v) ? v as string : null;
            _view.SetOutfit(C("jacket"), C("pants"), C("helmet"), C("board"), C("gloves"));
        }

        public void ShowRider(bool on)
        {
            if (_view.Group.gameObject.activeSelf != on) _view.Group.gameObject.SetActive(on);
        }

        void OnDestroy()
        {
            _options.Changed -= OnOption; // the options outlive a scene reload (another resort)
            _view?.Destroy();
            Trial?.Destroy();
            _tracks?.Dispose();
            _prints?.Dispose();
            _deform?.Dispose();
            _lifts?.Dispose();
            TreeFade.Off();
        }
    }
}
