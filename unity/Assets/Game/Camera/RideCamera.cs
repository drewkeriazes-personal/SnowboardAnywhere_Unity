using UnityEngine;
using UnityEngine.Serialization;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-448 (U-59): the ride's camera. Each LateUpdate (after the driver's Update has stepped the sim) it reads the
    /// camera keys and runs one <see cref="CameraRig.Frame"/> on the target. A click in free fly or first person locks the
    /// cursor so the mouse looks round (TS pointer lock); Esc in the Editor frees it. A host that keeps the frame order
    /// itself (the production ride scene, FEAT-478) sets <see cref="HostDriven"/> and calls <see cref="Frame"/>.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class RideCamera : MonoBehaviour
    {
        [Tooltip("The ride: a component that implements ICameraTarget (U-29's driver, or the camera harness)")]
        [SerializeField, FormerlySerializedAs("target")] MonoBehaviour _target;
        [SerializeField, FormerlySerializedAs("startMode")] CameraMode _startMode = CameraMode.chase;

        public MonoBehaviour Target { get => _target; set => _target = value; }
        /// <summary>the camera the rig starts in (TS settings.camera)</summary>
        public CameraMode StartMode { get => _startMode; set => _startMode = value; }
        /// <summary>LateUpdate does nothing; the host calls Frame</summary>
        public bool HostDriven { get; set; }

        /// <summary>Settings > Look speed and Invert look Y, onto the right stick</summary>
        public float LookSpeed { get; set; } = 1;
        public bool InvertLookY { get; set; }
        /// <summary>the close camera's framing, handed to the rig each frame (the dev console's -closeCam)</summary>
        public Framing CloseView { get; set; } = ChaseCamera.Close;
        /// <summary>the grind camera's framing, handed over the same way (-grindCam)</summary>
        public Framing GrindView { get; set; } = ChaseCamera.OnRail;
        /// <summary>the DualSense's tilt and swipe for the next <see cref="Frame"/> (the host sets it each ride frame; used once)</summary>
        public PadLook Pad { get; set; }

        /// <summary>a tool's hands on the camera in place of the player's, each frame until it is null again</summary>
        public CameraInput? Scripted { get; set; }

        /// <summary>null until the target has a rider</summary>
        public CameraRig Rig { get; private set; }
        CameraControls _controls;
        CameraBindings _bindings = CameraBindings.Default;

        /// <summary>Settings > Controls' camera keys; kept here, since each OnEnable makes new controls from them</summary>
        public CameraBindings Bindings
        {
            get => _bindings;
            set
            {
                _bindings = value ?? CameraBindings.Default;
                if (_controls == null) return;
                _controls.Dispose();
                _controls = new CameraControls(_bindings);
            }
        }

        void OnEnable() => _controls = new CameraControls(_bindings);

        void OnDisable()
        {
            _controls.Dispose();
            _controls = null;
        }

        void LateUpdate()
        {
            using var mark = FrameMarks.Of("ride camera");
            if (!HostDriven) Frame(Time.deltaTime);
        }

        /// <summary>the start camera, and the rig's camera now when it is made (the dev console's -cam)</summary>
        public void SetMode(CameraMode mode)
        {
            _startMode = mode;
            if (Rig == null) return;
            Rig.mode = mode;
            Rig.home = mode == CameraMode.free ? CameraMode.chase : mode;
            if (mode == CameraMode.free) Rig.EnterFree(); // the free pose starts at the camera, as on every other way into free
        }

        /// <summary>
        /// one camera frame: the rig made (and snapped behind the rider) the first time the target has one, the keys read,
        /// the rig run; <paramref name="keys"/> false leaves out the camera cycle and free fly toggle (the replay viewer has its own)
        /// </summary>
        public void Frame(float dt, bool keys = true)
        {
            if (Rig == null)
            {
                if (!(_target is ICameraTarget t) || t.Rider == null) return;
                Rig = new CameraRig(GetComponent<Camera>(), t);
                Rig.Snap();
                SetMode(_startMode);
            }
            _controls.LookSpeed = LookSpeed;
            _controls.InvertY = InvertLookY;
            var i = Scripted ?? _controls.Read(dt, Cursor.lockState == CursorLockMode.Locked, Pad);
            Pad = default;
            if (!keys) { i.cycle = false; i.fly = false; }
            if (_controls.click.WasPressedThisFrame() && (Rig.mode == CameraMode.free || Rig.FirstPerson)) Cursor.lockState = CursorLockMode.Locked;
            Rig.closeView = CloseView;
            Rig.grindView = GrindView;
            Rig.Frame(dt, i);
        }
    }
}
