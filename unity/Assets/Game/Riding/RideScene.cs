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
        /// <summary>the replay viewer or the rewind: the recording on the rider, the camera without its keys (C is the viewer's)</summary>
        Replay,
        /// <summary>the gear room: the mountain stands still behind it, drawn by nothing</summary>
        Room,
    }

    /// <summary>
    /// FEAT-478: the production ride scene (TS session/World.ts and states/RideFrame.ts): the resort drawn round the one
    /// camera, and the rider who rides it. <see cref="Build"/> makes each part in a named step, with what it needs passed
    /// in; App makes it once at start (the menu shows the same resort) and calls it each frame:
    /// <see cref="Ride"/> from Update while riding (the wells, the sim step, then what follows the rider on the render pose)
    /// and <see cref="LateFrame"/> from LateUpdate in every state (the camera, then the lens, tree fade and canopy light
    /// that read it, then the world kept round the rider, or the camera when it is detached or on the menu). The terrain,
    /// trees, roads, bridges, sky clouds and falling snow stream round the camera in their own updates.
    /// The lifts are ridden through the session's LiftRide (E in the gold ring), seated in the rider's own chair
    /// (RideScene.Lifts.cs). The conditions drawn are in RideScene.Conditions.cs.
    /// </summary>
    public sealed partial class RideScene : MonoBehaviour
    {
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
        /// <summary>the music and its Next track key</summary>
        public MusicPlayer Music => _music;
        /// <summary>the ride's sound effects</summary>
        public RideSounds Sounds => _sounds;
        /// <summary>the Outrun chase sounds (the monster, the stages and the war drums)</summary>
        public ChaseSounds Chase => _chase;
        /// <summary>a time trial run has started: its sound (the flash and the rumble are the HUD's and the pad's)</summary>
        public void TrialStartCue() => _sounds?.StartCue();
        /// <summary>the piste lines are drawn (P while riding; the mountain view shows them); false if they failed to build</summary>
        public bool PisteLines
        {
            get => _runs != null && _runs.Visible;
            set { if (_runs != null && _runs.Visible != value) _runs.Toggle(); }
        }
        /// <summary>the rider's body, for a mode that draws the rider itself (Outrun's eat sequence)</summary>
        public Transform RiderBody => _view.Group;
        /// <summary>the player's drawn body (the ghosts have their own)</summary>
        public RiderView PlayerView => _view;
        /// <summary>the rider's board's material, for the board the monster spits out</summary>
        public Material RiderBoard => _view.Rig.mats[(int)RiderRig.M.Board];
        /// <summary>the Outrun bursts (the monsters' snow, the eat's confetti, the yeti's exit cloud)</summary>
        public PuffRing Puffs => _vfx.Puffs.Ring;
        /// <summary>the time trial's gates, route and ghost (null if they failed to build)</summary>
        public TrialWorld Trial { get; private set; }
        /// <summary>the boundary rope the out of bounds dice read (null: the pack has none, or the props failed to build)</summary>
        public Boundary Boundary => _props?.rope?.boundary;
        /// <summary>the rope is drawn (TS BoundaryRope.visible: hidden, the out of bounds yeti is off with it)</summary>
        public bool RopeVisible => _props?.rope != null && _props.rope.Visible;
        /// <summary>the pack's landmarks (none if the props failed to build)</summary>
        public IReadOnlyList<Landmark> Landmarks => (IReadOnlyList<Landmark>)_props?.landmarks.list ?? Array.Empty<Landmark>();
        /// <summary>the rider passed through a named landmark (once a session each, never on the menu): its name</summary>
        public event Action<string> LandmarkPassed;
        /// <summary>degrees on the camera's field of view (Outrun's boost, TS Modes.fovBoost)</summary>
        public float FovBoost { get; set; }
        /// <summary>the replay viewer's zoom (deg added to the field of view), 0 when it is closed</summary>
        public float PhotoFov { get; set; }
        /// <summary>the share of the picture's height the HUD's gauge wants under the rider's board, 0 for none</summary>
        public float GaugeRoom { get; set; }
        /// <summary>
        /// places the camera instead of the rig in <see cref="RideView.Replay"/> (the viewer's trackside camera), or null;
        /// first person and free fly win over it
        /// </summary>
        public Action CameraOverride { get; set; }
        /// <summary>
        /// after the rig in <see cref="RideView.Riding"/>, the ride mode's own camera (Outrun's eat sequence, TS
        /// Modes.afterCamera), or null; true when it placed the camera
        /// </summary>
        public Func<bool> ModeCamera { get; set; }
        /// <summary>the lifts (null if they failed to build): the lift ride and Outrun ride them</summary>
        public LiftNetwork Lifts => _lifts;
        /// <summary>the stand's generated stems that are solid round the rider</summary>
        public StemColliders Stems => _stems;
        /// <summary>how many times faster the tracks and prints fill in now (the weather)</summary>
        public float TrackFillRate => _tracks.fillRate;
        /// <summary>the track sections laid this session and not yet cleared or overwritten</summary>
        public int TrackSections => _tracks.Sections;
        /// <summary>the snow's tracks: the player's, and the other riders' laid through LayCrowd</summary>
        public SnowTracks Tracks => _tracks;

        /// <summary>the profiler markers of the scene's own render passes: the sky and clouds, the lens, the snow effects</summary>
        public static IEnumerable<string> PassMarkers =>
            AtmospherePass.Markers.Append(SnowGlarePass.Marker).Concat(LensPass.Samplers.Select(s => s.name))
                .Append(SnowVfxPass.Sampler.name);

        GameOptions _options;
        LoadLog _load;
        /// <summary>the settings last applied, which the live options sit over</summary>
        Settings _settings;
        Camera _cam;
        RiderView _view;
        Bridges _bridges;
        Roads.Roads _roads;
        RunsOverlay _runs;
        LiftNetwork _lifts;
        LiftLines _liftLines;
        WorldProps _props;
        Buildings.Buildings _buildings;
        SnowVfx _vfx;
        TreeSnowShed _shed;
        StemColliders _stems;
        SnowDeform _deform;
        SnowTracks _tracks;
        BootTrail _prints;
        RideSounds _sounds;
        RiderSounds _riderSounds;
        MusicPlayer _music;
        ChaseSounds _chase;
        GoggleLens _lens;
        readonly TreeFade _fade = new TreeFade();
        bool _seeThroughTrees = true, _speedFov, _camShake, _grindCam;
        float _fov = 68, _fpShake;
        double _elapsed;
        /// <summary>the frame <see cref="EndFrame"/> last stepped the sounds in (LateFrame steps them on frames without one)</summary>
        int _soundsFrame = -1;

        /// <summary>
        /// The scene for this pack round <paramref name="cam"/> (the main camera, which the menu's eye camera also moves),
        /// drawn with <paramref name="assets"/>, under the command-line <paramref name="options"/>. Call
        /// <see cref="ApplySettings"/> with "init" before the first frame. Each part is timed into <paramref name="load"/>
        /// (none: a log of its own that nothing reads).
        /// </summary>
        public static RideScene Build(PackStream stream, Camera cam, RideAssets assets, GameOptions options, LoadLog load = null)
        {
            var scene = new GameObject("Ride scene").AddComponent<RideScene>();
            scene._load = load ?? new LoadLog(0);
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
            Optional("parks", () => BuildParks(pack));
            Optional("test pipe", () => BuildTestPipe(pack));
            Step("rocks and shrubs", () => BuildRocksAndShrubs(stream));
            Optional("piste lines", () => BuildRuns(assets.RunLines));
            Optional("buildings", () => BuildBuildings(pack));
            Optional("lifts", () => BuildLifts(stream));
            _resortTop = DaySnow.ResortTop(_lifts?.All.Select(l => l.top[2]), Session.Pack.Meta.ZMax);
            Optional("props", () => BuildProps(pack));
            Step("snow", () => BuildSnow(assets));
            Step("mountain shade", () => BuildMountainShade(pack));
            Step("tree snow", BuildTreeSnow);
            Step("rider", BuildRider);
            Optional("rider chair", BuildChair);
            Step("camera", BuildCamera);
            Step("sound", BuildSound);
            Optional("time trial", BuildTrial); // after the sound: the ghost pass whooshes
            TerrainLod.SetMogulDebug(_options.DebugMoguls);
            TerrainRelief.SetFarRock(WinterRockMap.Parse(_options.FarRock));
            _options.Changed += OnOption;
        }

        /// <summary>a part the ride needs: its failure names it and stops the build</summary>
        void Step(string part, Action build)
        {
            try { _load.Timed(part, build); }
            catch (Exception e) { throw new InvalidOperationException($"the ride scene's {part} failed to build", e); }
        }

        /// <summary>scenery the ride works without: a failure is logged and the resort comes up without it</summary>
        void Optional(string part, Action build)
        {
            try { _load.Timed(part, build); }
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
            RiderView.Flutter = Knobs("wind", _options.Wind, WindTune.Parse, WindTune.Default); // the clothes', with the other boot knobs
            Terrain = Child<TerrainLod>("Terrain");
            Terrain.material = material;
            Terrain.focus = _cam.transform;
            var moguls = Knobs("mogulShape", _options.MogulShape, MogulShape.Parse, MogulShape.Default);
            Terrain.Init(stream, !_options.NoTreeLines, moguls); // TS Pack.treeLines: the worn lines' moguls go with them
        }

        /// <summary>a boot option's knobs, or <paramref name="fallback"/> when it is absent or does not parse</summary>
        static T Knobs<T>(string name, string text, Func<string, T> parse, T fallback)
        {
            try { return parse(text); }
            catch (FormatException e)
            {
                Debug.LogWarning($"-{name} ignored: {e.Message}");
                return fallback;
            }
        }

        /// <summary>U-45: the forest for this camera; U-48: the wells in the terrain from its cells</summary>
        void BuildTrees(SnowboardAnywhere.Pack.PackReader pack, RideAssets assets)
        {
            Trees = Child<TreeRenderer>("Trees");
            Trees.cull = assets.TreeCull;
            Trees.nearShader = assets.TreeNear;
            Trees.farShader = assets.TreeFar;
            Trees.clumpShader = assets.Clumps;
            Trees.clumpBakeShader = assets.ClumpBake;
            Trees.rockShader = assets.Rocks;
            Trees.terrainMaterial = assets.Terrain;
            Trees.targetCamera = _cam;
            Trees.GroundReady = Terrain.GroundReady; // the tree and rock cells wait for the terrain under them
            Trees.knobs = new ForestKnobs // TS World.ts and Game.ts: read once, when the world is built
            {
                TreeLines = !_options.NoTreeLines, StemClumps = !_options.EvenStems, Trim = !_options.NoTrim,
                SnowBurial = !_options.NoBurial,
                Impostors = !_options.NoImpostors, Clumps = !_options.NoClumps, ClumpFar = _options.ClumpFar ?? Clumps.FarMin,
                Lod0Reach = _options.Lod0,
            };
            Trees.shadeSize = _options.LowGfx ? 1024 : 2048; // TS World.ts: the tree shade map's layers, px a side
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
            _bridges.focus = _cam.transform;
            _bridges.Init(pack, _options.BridgeGuess);
            _roads = Child<Roads.Roads>("Roads");
            _roads.shader = shader;
            _roads.focus = _cam.transform;
            _roads.decks = _bridges.Decks;
            _roads.Init(Terrain, _options.RoadsOnSnow);
        }

        /// <summary>the piste lines draped on the terrain, hidden until P</summary>
        void BuildRuns(Shader shader)
        {
            _runs = Child<RunsOverlay>("Piste lines");
            _runs.shader = shader;
            _runs.Init(Terrain);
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

        /// <summary>U-53: the buildings, solid; each cell shown once the terrain under it is real</summary>
        void BuildBuildings(SnowboardAnywhere.Pack.PackReader pack)
        {
            _buildings = Child<Buildings.Buildings>("Buildings");
            _buildings.GroundReady = Terrain.GroundReady;
            _buildings.Build(pack.Features, pack.Meta.Slug, Session.Colliders);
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
            // the view steps the one gait the bootprints are pressed from, so the drawn boots land on them
            _view = new RiderView(Driver.transform)
            {
                Bumps = new PackBumps(Session.Ground), Ground = Session.Ground, Steps = _prints.steps,
            };
            _view.OnPlant = p => _prints.prints.Add(p, Session.Rider.Sink);
            ApplyLead();
            Driver.EyeSource = _view.Eye;
            Driver.BumpAbsorb = _view.Absorb;
            ShowRider(false);
        }

        /// <summary>the time trial's world on the rider's ground, off until the Time trial mode rides</summary>
        void BuildTrial()
        {
            Trial = new TrialWorld(transform, Session.RiderGround, _props?.gates, _tracks, _sounds);
            Trial.SetEnabled(false);
        }

        Framing CloseCamOption() => FramingOption("closeCam", _options.CloseCam, ChaseCamera.Close);
        Framing GrindCamOption() => FramingOption("grindCam", _options.GrindCam, ChaseCamera.OnRail);

        /// <summary>a framing option over its camera's framing, or the framing alone when it is absent or does not parse</summary>
        static Framing FramingOption(string name, string text, Framing over)
        {
            try { return Framing.Parse(text, over); }
            catch (FormatException e)
            {
                Debug.LogWarning($"-{name} ignored: {e.Message}");
                return over;
            }
        }

        /// <summary>-lead's knobs on the player's body (TS tunes only the session's view); the ghosts keep the defaults</summary>
        void ApplyLead() => _view.SetLead(Knobs("lead", _options.Lead, LeadTune.Parse, LeadTune.Default));

        /// <summary>U-59: the ride camera on the driver, run by <see cref="LateFrame"/>; U-58: the goggle lens on it</summary>
        void BuildCamera()
        {
            RideCamera = _cam.gameObject.AddComponent<RideCamera>();
            RideCamera.Target = Driver;
            RideCamera.HostDriven = true;
            RideCamera.CloseView = CloseCamOption();
            RideCamera.GrindView = GrindCamOption();
            _lens = _cam.gameObject.AddComponent<GoggleLens>();
            _lens.ThroughGoggles = false;
        }

        /// <summary>U-76: the ride sounds on the rider; U-77: the music; the chase sounds over it; the forest's sounds</summary>
        void BuildSound()
        {
            _riderSounds = new RiderSounds(Session.Rider);
            _sounds = Child<RideSounds>("Ride sounds");
            _sounds.sounds = _riderSounds;
            _sounds.HostDriven = true; // stepped by EndFrame or LateFrame, so they hear a hit before it is cleared
            var music = new GameObject("Music", typeof(AudioSource));
            music.transform.SetParent(transform, false);
            _music = music.AddComponent<MusicPlayer>();
            _chase = Child<ChaseSounds>("Chase sounds");
            _chase.Init(_music);
            BuildForest();
        }

        T Child<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.AddComponent<T>();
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
            UnloadFrame(Driver.Brush, RecordingClock?.Invoke() ?? double.NaN, live: true);
            SnowTrail.Frame(_tracks, _deform, r, (float)dt, _prints, seated);
            _riderSounds.tuck = input.Tuck;
            _riderSounds.treeThump = thump;
            _riderSounds.onLift = Session.OnLift;
            _riderSounds.chairPassed = Session.OnLift && Session.Lift.passedTower;
        }

        /// <summary>
        /// A replay or rewind frame, the recording already on the rider (TS RideFrame's `recording` drive): no sim step,
        /// no lift, no tracks or prints; the body and the spray drawn there, the trees shaken without taking their snow,
        /// and the ride sounds hearing the replayed rider. <paramref name="tuck"/> is the recorded tuck, <paramref name="at"/>
        /// the replay clock shown (NaN for none: no tree lets go by itself).
        /// </summary>
        public void Replayed(double dt, bool tuck, double at = double.NaN)
        {
            var r = Session.Rider;
            bool detached = Detached;
            Driver.Detached = detached;
            var (fx, fy) = Focus(detached);
            Terrain.Wells.Follow(fx, fy);
            Driver.Show(new Sim.Input { Tuck = tuck });
            ShowRider(true);
            DrawRider((float)dt, tuck, false, false);
            _vfx.Ride(r, Session.Pose.Position, (float)dt, false);
            double thump = _shed.Step(Driver.Brush, dt, Driver.Brushing, live: false);
            UnloadFrame(Driver.Brush, at, live: false);
            _riderSounds.tuck = tuck;
            _riderSounds.treeThump = thump;
            _riderSounds.onLift = false;
            _riderSounds.chairPassed = false;
        }

        /// <summary>
        /// The end of a ride frame, after the mode's (TS RideFrame.update): the ride sounds hear this frame's hits, then the
        /// hits are cleared, so a frame without a step (paused, the map, held) hears none.
        /// </summary>
        public void EndFrame(double dt)
        {
            _riderSounds.listenerCanopy = Trees.Canopy;
            _sounds.Step(dt);
            _soundsFrame = Time.frameCount;
            var r = Session.Rider;
            r.LastHit = ""; r.HitSpeed = 0;
        }

        /// <summary>the rider placed (a start, a restart, a drop-in): the body there, the camera behind it, the old spray and puffs gone (TS BUG-147; TS makes new puffs per world)</summary>
        public void OnPlaced()
        {
            DrawRider(0, false, false, false);
            _vfx.Spray.Clear();
            _vfx.Puffs.Ring.Clear();
            Rig?.Snap();
        }

        /// <summary>
        /// After every Update (App's LateUpdate): the camera (riding), the lens, tree fade and canopy light that read it, then
        /// the lifts, lift lines and props kept round the streaming focus.
        /// </summary>
        public void LateFrame(float dt, RideView view)
        {
            if (view == RideView.Room) { RoomFrame(dt); return; }
            if (view == RideView.Menu) ShowRider(false);
            if (view != RideView.Paused) SeatRider(view);
            using (FrameMarks.Of("ride sounds"))
                if (_soundsFrame != Time.frameCount) _sounds.Step(dt);
            _sounds.Paused = _music.Paused = view == RideView.Paused; // TS PausedState's duck: effects off, the music at 0.3
            _vfx.PuffsHeld = view == RideView.Paused;
            var rig = Rig;
            if (rig != null)
            {
                // Settings > Camera: the rig is made on the first ride frame, so these go on each frame
                rig.baseFov = _fov + FovBoost + PhotoFov;
                rig.speedFov = _speedFov;
                rig.camShake = _camShake;
                rig.fpShake = _fpShake;
                rig.grindCam = _grindCam;
                rig.gaugeRoom = GaugeRoom;
            }
            bool modeCamera = false;
            if (view == RideView.Riding)
            {
                RideCamera.Frame(dt);
                modeCamera = ModeCamera?.Invoke() == true;
                // the held rider is seen whole from the mode's camera (TS draws the eat's own copy of the rider)
                if (modeCamera) _view.FirstPerson = false;
            }
            else if (view == RideView.Replay)
            {
                if (CameraOverride != null && rig != null && !rig.FirstPerson && !rig.Detached) CameraOverride();
                else RideCamera.Frame(dt, keys: false);
            }
            rig = Rig;
            bool onRider = view != RideView.Menu && rig != null;
            // U-58: through the goggles in first person only; the helmet cam is a GoPro, untinted (TS cam.mode === 'fp')
            _lens.ThroughGoggles = onRider && rig.mode == CameraMode.fp && !modeCamera;
            var r = Session.Rider;
            // FEAT-155: third person only
            if (onRider) _fade.Update(_cam, r.X, r.Y, r.Z, r.Vx, r.Vy, Driver.GroundHeight, dt, _seeThroughTrees && !rig.Detached && !rig.FirstPerson);
            else TreeFade.Off();
            _buildings?.Follow(_cam.transform.position);
            DayFrame(view, dt);
            _view.SetLens(WornLens); // every frame: Auto changes with the weather and the hour, and -lens from the console
            // FEAT-330: the light under the canopy where the viewer is
            Sky.Light.SetCanopy(Trees.Canopy);
            Sky.Apply();
            MountainFrame(dt);
            if (view == RideView.Paused) return;
            _elapsed += dt;
            ForestFrame(dt);
            bool detached = !onRider || rig.Detached;
            var (fx, fy) = Focus(detached);
            if (detached) Terrain.Wells.Follow(fx, fy);
            var (rx, ry) = view == RideView.Menu ? (fx, fy) : (r.X, r.Y);
            LiftFrame(view, dt, fx, fy);
            Landmark passed;
            using (FrameMarks.Of("props")) passed = _props?.Maintain(dt, fx, fy, rx, ry, view != RideView.Menu);
            if (passed != null) LandmarkPassed?.Invoke(passed.name); // TS RideFrame: the HUD toasts its name
            StreamAhead(dt, fx, fy);
            GrowSnow(dt);
            ApplyDaySnow();
            // boulder tops fill three times faster than the slopes; the caps lean to the lee of the snowfall's wind
            Rocks.SetSnow(Math.Min(1, _snowCover * 3), _vfx.Snow.Wind.x, _vfx.Snow.Wind.y);
        }

        /// <summary>the chase sounds' listener at the camera, once every camera (the ride's, the eat's) has moved</summary>
        public void ListenFromCamera()
        {
            if (_chase == null) return; // before the sounds are built
            var cam = _cam.transform;
            _chase.Listen(WorldFrame.ToPack(cam.position), WorldFrame.DirToPack(cam.forward), WorldFrame.DirToPack(cam.up));
        }

        /// <summary>TS RiderView.update on the render pose, drawn for first person in the first person and helmet cams (U-60)</summary>
        void DrawRider(float dt, bool tuck, bool grab, bool seated)
        {
            var r = Session.Rider;
            _view.FirstPerson = Rig != null && Rig.FirstPerson;
            // BUG-058: in a gondola the board rides in the cabin's rack
            _view.BoardStowed = Driver.OnLift && Session.Lift.lift?.kind == LiftKind.gondola;
            r.ApplyRenderPose();
            try { _view.Update(r, dt, tuck, grab, seated); }
            finally { r.RestoreSimPose(); }
            _drawnFrame = Time.frameCount;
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

        /// <summary>the outfit's colours and pieces on the rider (TS Session's settings outfit, applied as the settings change)</summary>
        public void ApplyOutfit(Settings s)
        {
            Dress(_view, s);
            var look = RiderLook.FromOutfit(s.obj("outfit"));
            Trial?.Ghost?.View.SetLook(RiderLook.Default.WithModel(look.Model)); // the ghost wears its own outfit on the same body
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
            Mountains?.Dispose();
            _chair?.Dispose();
            TreeFade.Off();
        }
    }
}
