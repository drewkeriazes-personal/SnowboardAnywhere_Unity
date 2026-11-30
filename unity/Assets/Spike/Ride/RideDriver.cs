using System;
using System.IO;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// The spike ride (U-13): a pack through DemGround, the sim Rider at the top of a named run, stepped from Update. The
    /// sim owns the 1/120 s accumulator (Rider.update); the stand-in is drawn at the pose interpolated between the last two
    /// steps (applyRenderPose / restoreSimPose, as TS main does around rendering). No colliders yet (U-23, U-29).
    /// </summary>
    public sealed class RideDriver : MonoBehaviour
    {
        [Tooltip("Folder holding the packs (packs/<slug>/meta.json). Blank: the SBA_PACKS variable, else <repo>/../packs")]
        public string packsDir = "";
        public string packSlug = "vail";
        public string runName = "Born Free";
        public InputActionAsset actions;
        [Tooltip("Turned to the rider's heading and the ground normal")]
        public Transform rider;
        [Tooltip("Child of the rider: turned by the board's yaw and rolled by the edge")]
        public Transform board;
        [Tooltip("The stand-in ground; empty when another terrain draws the ground (SpikeAll, U-14)")]
        public GroundPatch ground;

        public PackReader pack { get; private set; }
        public DemGround dem { get; private set; }
        public Rider sim { get; private set; }
        public RunStart start { get; private set; }
        RideControls controls;

        void Start()
        {
            // a missing pack or run name throws in Init: log it once and stop, instead of a null error every frame
            try { Init(); }
            catch (Exception e) { Debug.LogException(e, this); enabled = false; return; }
            controls = new RideControls(actions);
        }

        void Update()
        {
            if (controls.restartPressed) Restart();
            bool balancing = !sim.onFoot && sim.onGround && sim.pressMode != PressMode.off;
            Tick(Time.deltaTime, controls.Read(balancing));
        }

        /// <summary>Load the pack and put the rider at the run's start (Start calls it; the batchmode check calls it in edit mode).</summary>
        public void Init()
        {
            string dir = Path.Combine(ResolvePacksDir(), packSlug);
            pack = PackReader.Load(dir);
            start = RunStart.Find(pack.Features, runName) ?? throw new InvalidOperationException($"{packSlug} has no run named {runName}");
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            // the fine tiles under the run and a tile round it; the rest load as the rider gets near (LoadNear)
            foreach (var p in start.points) LoadNear(p[0], p[1]);
            dem = new DemGround(pack);
            sim = new Rider(dem, null);
            Restart();
            if (ground != null) ground.Init(pack);
            Draw();
            Debug.Log($"RideDriver: {pack.Meta.Name} from {dir}, {runName} starts at ({start.x:F1}, {start.y:F1}) heading {start.heading * 180 / Math.PI:F1} deg, {start.points.Count} points, groomed {start.groomed}; {pack.Fine.LoadedCount} fine tiles loaded");
        }

        public void Restart()
        {
            sim.reset(start.x, start.y, start.heading);
            sim.surface.groomed = start.groomed ? 1 : 0;
        }

        /// <summary>One frame: real time dt with this frame's input, then the stand-in and the ground follow.</summary>
        public void Tick(double dt, Sim.Input input)
        {
            LoadNear(sim.x, sim.y);
            sim.update(dt, input);
            Draw();
        }

        void Draw()
        {
            sim.applyRenderPose();
            try
            {
                var up = PackFrame.Dir(sim.normal);
                var fwd = Quaternion.Euler(0, PackFrame.Yaw(sim.heading), 0) * Vector3.forward;
                rider.SetPositionAndRotation(PackFrame.ToUnity(sim.x, sim.y, sim.z), Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, up), up));
                board.localRotation = Quaternion.Euler(0, PackFrame.Yaw(sim.boardYaw - sim.heading), (float)(-sim.edge * 180 / Math.PI));
                if (ground != null) ground.Follow(sim.x, sim.y);
            }
            finally { sim.restoreSimPose(); }
        }

        /// <summary>the fine tiles within one tile of (x, y), read now if they are not in (a hitch: the spike has no streaming)</summary>
        void LoadNear(double x, double y)
        {
            var m = pack.Fine.Meta;
            int tx = (int)Math.Floor((x - m.MinX) / pack.Fine.Size), ty = (int)Math.Floor((y - m.MinY) / pack.Fine.Size);
            for (int j = ty - 1; j <= ty + 1; j++)
                for (int i = tx - 1; i <= tx + 1; i++)
                    if (i >= 0 && j >= 0 && i < m.TilesX && j < m.TilesY && !pack.Fine.IsLoaded(i, j)) pack.Fine.LoadTile(i, j);
        }

        string ResolvePacksDir()
        {
            if (!string.IsNullOrEmpty(packsDir)) return packsDir;
            string env = Environment.GetEnvironmentVariable("SBA_PACKS");
            if (!string.IsNullOrEmpty(env)) return env;
            // Application.dataPath is <repo>/unity/Assets; the shared packs folder sits beside the checkouts
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "packs"));
        }
    }
}
