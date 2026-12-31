using System;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: the rider's driver. On its own (a test, a tool) Start opens the pack and drops the rider at the top of a named
    /// run, and each Update reads keyboard and pad (RideControls) and runs one RideSession frame on Time.deltaTime. Hosted
    /// (<see cref="Host"/>: the production scene, FEAT-478) it reads nothing itself and the host calls <see cref="Tick"/>
    /// and <see cref="Place"/>. `Posed` hands the interpolated pose to whatever draws the rider.
    /// It is what the cameras follow (U-59's <see cref="ICameraTarget"/>: the eye from <see cref="EyeSource"/>, U-61's head
    /// bone) and the trees' <see cref="ITreeSnowRide"/> (U-47): a brushed crown or a trunk hit this frame shakes snow off them.
    /// </summary>
    public sealed class RideDriver : MonoBehaviour, ITreeSnowRide, ICameraTarget
    {
        [Tooltip("Folder holding the packs (packs/<slug>/meta.json). Blank: the SBA_PACKS variable, else <repo>/../packs")]
        [SerializeField, FormerlySerializedAs("packsDir")] string _packsDir = "";
        [SerializeField, FormerlySerializedAs("packSlug")] string _packSlug = "vail";
        [SerializeField, FormerlySerializedAs("runName")] string _runName = "Born Free";
        [SerializeField, FormerlySerializedAs("actions")] InputActionAsset _actions;

        public string PacksDir { get => _packsDir; set => _packsDir = value; }
        public string PackSlug { get => _packSlug; set => _packSlug = value; }
        public string RunName { get => _runName; set => _runName = value; }
        public InputActionAsset Actions { get => _actions; set => _actions = value; }

        public RideSession Session { get; private set; }
        /// <summary>the run Start drops the rider at (null when hosted)</summary>
        public RunStart RunStart { get; private set; }
        /// <summary>after every frame (and a Place), with the pose to draw</summary>
        public event Action<RidePose> Posed;
        /// <summary>the input of the last Tick (null before the first), for what the sim does not keep: the rider view's tuck and grab, the ride sounds' tuck</summary>
        public Sim.Input LastInput { get; private set; }
        /// <summary>the posed eyes in Unity world (U-61 RiderView.Eye), or null with no rider body: first person then sits a helmet height over the board</summary>
        public Func<Vector3> EyeSource { get; set; }
        /// <summary>the drawn rider's bump absorb (U-61's RiderView.Absorb), or null with no rider body</summary>
        public BumpAbsorb BumpAbsorb { get; set; }
        /// <summary>the free camera is off the rider (TS RideFrame.detached): the host does not step the sim and nothing is brushed</summary>
        public bool Detached { get; set; }

        RideControls _controls;
        bool _hosted;

        /// <summary>U-47: the rider at the render pose with this frame's collision (lastHit, hitSpeed: cleared at each Tick); pack (0, 0) before a ride opens</summary>
        public BrushRider Brush => Session != null ? BrushRider.Of(Session.Rider) : new BrushRider { LastHit = "" };
        /// <summary>
        /// U-47: whether the rider can brush a tree: a ride is open, the camera is on the rider and no lift carries them (TS
        /// RideFrame !onLift)
        /// </summary>
        public bool Brushing => Session != null && (enabled || _hosted) && !Detached && !OnLift;

        /// <summary>drive this session from outside: no pack opened, no input read; the host calls Tick and Place</summary>
        public void Host(RideSession session)
        {
            Session = session;
            _hosted = true;
        }

        void Start()
        {
            if (_hosted) return;
            // a missing pack or run throws: log it once and stop, instead of a null error every frame
            try
            {
                Open(PackStream.Open(_packSlug, _packsDir));
                RunStart = RunStart.Find(Session.Pack.Features, _runName) ?? throw new InvalidOperationException($"{_packSlug} has no run named {_runName}");
                Restart();
            }
            catch (Exception e) { Debug.LogException(e, this); enabled = false; return; }
            _controls = new RideControls(_actions);
            Session.Steps.Reading = share => _controls.Step(share, Session.Rider);
        }

        void OnDestroy() => _controls?.Dispose();

        void Update()
        {
            using var mark = FrameMarks.Of("rider driver");
            if (_controls == null) return; // hosted, or Start failed
            if (_controls.RestartPressed) Restart();
            Tick(Time.deltaTime, _controls.Read());
        }

        /// <summary>ride this pack, on a field of <paramref name="mogulShape"/> (null: the default; Start calls it; a test calls
        /// it with its own pack)</summary>
        public void Open(PackStream stream, MogulShape mogulShape = null) => Session = new RideSession(stream, mogulShape);

        public void Restart() => Place(RunStart.X, RunStart.Y, RunStart.Heading, RunStart.Groomed);

        public void Place(double x, double y, double heading, bool groomed)
        {
            Session.Place(x, y, heading, groomed);
            Posed?.Invoke(Session.Pose);
        }

        /// <summary>one frame: real time dt with this frame's input; <paramref name="interact"/> is E (board or skip a lift)</summary>
        public void Tick(double dt, Sim.Input input, bool interact = false)
        {
            LastInput = input;
            Session.Tick(dt, input, interact);
            Posed?.Invoke(Session.Pose);
        }

        /// <summary>a frame behind the map: the lift ride carries on, no physics step (RideSession.Carry)</summary>
        public void Carry(double dt)
        {
            Session.Carry(dt);
            Posed?.Invoke(Session.Pose);
        }

        /// <summary>a frame with no sim step (a replay on the rider): this input for the body and cameras, the pose as it is</summary>
        public void Show(Sim.Input input)
        {
            LastInput = input;
            Session.Repose();
            Posed?.Invoke(Session.Pose);
        }

        // ---------------------------------------------------------------- ICameraTarget (U-59)

        public Rider Rider => Session?.Rider;
        public bool Tuck => LastInput != null && LastInput.Tuck;
        public bool Grab => LastInput != null && LastInput.Grab;
        public bool OnLift => Session != null && Session.OnLift;
        public bool LiftAirborne => OnLift && Session.Lift.airborneRide;

        public bool Eye(out Vector3 eye)
        {
            eye = EyeSource != null ? EyeSource() : default;
            return EyeSource != null;
        }

        public double GroundHeight(double x, double y) => Session.RiderGround.groundHeight(x, y);
        public double BumpAt(double x, double y) => Session.Ground.bumpAt(x, y);

        /// <summary>the rider view's bump absorb if it is this frame's at (x, y): the chase cameras follow it on a mogul field</summary>
        public bool Absorb(double x, double y, out double z, out double vz, out double weight)
        {
            var ab = BumpAbsorb;
            bool current = ab != null && ab.Current(x, y);
            z = current ? ab.Z : 0;
            vz = current ? ab.Vz : 0;
            weight = current ? ab.Weight : 0;
            return current;
        }
    }
}
