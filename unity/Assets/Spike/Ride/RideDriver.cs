using System;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Spike.Ride
{
    /// <summary>
    /// The spike ride (U-13) on the production ride (U-29, Game/Ride): a RideSession on the pack (DemGround, the tree
    /// colliders, the sim stepped by real dt), the rider at the top of a named run, and the stand-in drawn at the session's
    /// interpolated pose.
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

        public RideSession session { get; private set; }
        public PackReader pack => session?.Pack;
        public DemGround dem => session?.Ground;
        public Rider sim => session?.Rider;
        public RunStart start { get; private set; }
        RideControls controls;
        /// <summary>the ride sounds' view of the rider (U-76), in Play mode</summary>
        RiderSounds sounds;

        void Start()
        {
            // a missing pack or run name throws in Init: log it once and stop, instead of a null error every frame
            try { Init(); }
            catch (Exception e) { Debug.LogException(e, this); enabled = false; return; }
            controls = new RideControls(actions);
            sounds = new RiderSounds(sim);
            gameObject.AddComponent<RideSounds>().sounds = sounds;
            gameObject.AddComponent<MusicPlayer>();
        }

        void OnDestroy() => controls?.Dispose();

        void Update()
        {
            if (controls.RestartPressed) Restart();
            Tick(Time.deltaTime, controls.Read(sim));
        }

        /// <summary>Load the pack and put the rider at the run's start (Start calls it; the batchmode check calls it in edit mode).</summary>
        public void Init()
        {
            var stream = PackStream.Open(packSlug, packsDir);
            start = RunStart.Find(stream.Reader.Features, runName) ?? throw new InvalidOperationException($"{packSlug} has no run named {runName}");
            session = new RideSession(stream);
            if (ground != null) ground.Init(pack);
            Restart();
            Debug.Log($"RideDriver: {pack.Meta.Name} from {pack.Dir}, {runName} starts at ({start.X:F1}, {start.Y:F1}) heading {start.Heading * 180 / Math.PI:F1} deg, {start.Points.Count} points, groomed {start.Groomed}; {pack.Fine.LoadedCount} fine tiles, {session.Trees.CellCount} tree cells in the collider");
        }

        public void Restart()
        {
            session.Place(start.X, start.Y, start.Heading, start.Groomed);
            Draw();
        }

        /// <summary>One frame: real time dt with this frame's input, then the stand-in and the ground follow.</summary>
        public void Tick(double dt, Sim.Input input)
        {
            if (sounds != null) sounds.tuck = input.Tuck;
            session.Tick(dt, input);
            Draw();
        }

        void Draw()
        {
            var p = session.Pose;
            rider.SetPositionAndRotation(p.Position, p.Rotation);
            board.localRotation = p.Board;
            if (ground != null) ground.Follow(sim.X, sim.Y);
        }
    }
}
