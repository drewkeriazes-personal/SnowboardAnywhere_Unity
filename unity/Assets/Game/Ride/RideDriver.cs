using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: the production ride. Start opens the pack and drops the rider at the top of a named run; each Update reads
    /// keyboard and pad (RideControls) and runs one RideSession frame on Time.deltaTime; `Posed` hands the interpolated
    /// pose to whatever draws the rider.
    /// </summary>
    public sealed class RideDriver : MonoBehaviour
    {
        [Tooltip("Folder holding the packs (packs/<slug>/meta.json). Blank: the SBA_PACKS variable, else <repo>/../packs")]
        public string packsDir = "";
        public string packSlug = "vail";
        public string runName = "Born Free";
        public InputActionAsset actions;

        public RideSession session { get; private set; }
        public RunStart start { get; private set; }
        /// <summary>after every frame (and a Place), with the pose to draw</summary>
        public event Action<RidePose> Posed;
        /// <summary>the input of the last Tick (null before the first), for what the sim does not keep: the rider view's tuck and grab, the ride sounds' tuck</summary>
        public Sim.Input input { get; private set; }
        RideControls controls;

        void Start()
        {
            // a missing pack or run throws: log it once and stop, instead of a null error every frame
            try
            {
                Open(PackStream.Open(packSlug, packsDir));
                start = RunStart.Find(session.pack.Features, runName) ?? throw new InvalidOperationException($"{packSlug} has no run named {runName}");
                Restart();
            }
            catch (Exception e) { Debug.LogException(e, this); enabled = false; return; }
            controls = new RideControls(actions);
        }

        void OnDestroy() => controls?.Dispose();

        void Update()
        {
            if (controls.restartPressed) Restart();
            Tick(Time.deltaTime, controls.Read(session.sim));
        }

        /// <summary>ride this pack (Start calls it; a test calls it with its own pack)</summary>
        public void Open(PackStream stream) => session = new RideSession(stream);

        public void Restart() => Place(start.x, start.y, start.heading, start.groomed);

        public void Place(double x, double y, double heading, bool groomed)
        {
            session.Place(x, y, heading, groomed);
            Posed?.Invoke(session.pose);
        }

        /// <summary>one frame: real time dt with this frame's input</summary>
        public void Tick(double dt, Sim.Input input)
        {
            this.input = input;
            session.Tick(dt, input);
            Posed?.Invoke(session.pose);
        }
    }
}
