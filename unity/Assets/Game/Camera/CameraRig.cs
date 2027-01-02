using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// The ride cameras on a Unity camera: <see cref="ChaseCamera"/> does the math, and this puts its pose on the camera
    /// with the native calls (LookAt, Euler, Translate and Rotate in the camera's own frame). <see cref="Frame"/> is TS
    /// RideFrame.cameras plus the camera keys of RidingState. TS three.js (x, y, -z) is Unity (x, y, z), so a TS rotation
    /// of -a about +y is a Unity rotation of +a, and TS Euler(pitch, -yaw, roll, 'YXZ') is Unity Euler(-pitch, yaw, roll).
    /// </summary>
    public sealed class CameraRig
    {
        /// <summary>
        /// The near plane in first person and the helmet cam (m). The eye comes within 5 cm of the sleeves' tops in the air
        /// and 5.5 cm tucked (FirstPersonViewTests), and a mesh the near plane cuts shows its inside; TS's body pass used
        /// 0.05, which just cut them. The depth buffer is 32-bit float with reversed Z on Windows and Mac, so one pass from
        /// here to the far plane keeps its precision.
        /// </summary>
        public const float FirstPersonNear = 0.03f;

        public readonly Camera camera;
        public readonly ICameraTarget target;
        readonly ChaseCamera _core;

        public CameraRig(Camera camera, ICameraTarget target)
        {
            this.camera = camera;
            this.target = target;
            _core = new ChaseCamera(new TargetSubject(target), () => UnityEngine.Random.value);
            camera.fieldOfView = 70;
            camera.nearClipPlane = EyeCamera.Near;
            camera.farClipPlane = EyeCamera.Far;
            camera.usePhysicalProperties = false;
        }

        public CameraMode mode { get => _core.Mode; set => _core.Mode = value; }
        /// <summary>the close camera's framing (-closeCam's knobs over ChaseCamera.Close)</summary>
        public Framing closeView { get => _core.CloseView; set => _core.CloseView = value; }
        /// <summary>the camera C last picked (TS settings.camera): free fly toggles back to it</summary>
        public CameraMode home { get => _core.Home; set => _core.Home = value; }
        /// <summary>base FOV for the chase cameras (TS settings.fov, default 68)</summary>
        public float baseFov { get => _core.BaseFov; set => _core.BaseFov = value; }
        /// <summary>first person's own FOV, vertical degrees (Unity's: TS has the chase setting + 30)</summary>
        public float fpFov { get => _core.FpFov; set => _core.FpFov = value; }
        /// <summary>TS settings: Widen view with speed, Camera shake, First person shake (0..1)</summary>
        public bool speedFov { get => _core.SpeedFov; set => _core.SpeedFov = value; }
        public bool camShake { get => _core.CamShake; set => _core.CamShake = value; }
        public float fpShake { get => _core.FpShake; set => _core.FpShake = value; }
        /// <summary>the grind camera on, its framing (-grindCam's knobs over ChaseCamera.OnRail) and the time scale it asks for</summary>
        public bool grindCam { get => _core.GrindCam; set => _core.GrindCam = value; }
        public Framing grindView { get => _core.GrindView; set => _core.GrindView = value; }
        public double timeScale => _core.TimeScale;
        /// <summary>the share of the picture's height the board stays over, for the gauge round the speed (0 none)</summary>
        public float gaugeRoom { get => _core.GaugeRoom; set => _core.GaugeRoom = value; }
        /// <summary>look behind held (first person turns the head round; the chase cams orbit); set after each frame as TS does</summary>
        public bool glance { get => _core.Glance; set => _core.Glance = value; }
        /// <summary>Outrun: footfall kick 0..1 on the chase cameras, decays on its own</summary>
        public float kick { get => _core.Kick; set => _core.Kick = value; }
        /// <summary>the pose the last frame (or <see cref="Snap"/>) gave the camera, in plain numbers</summary>
        public CameraPose Pose { get; private set; }

        /// <summary>first person or the helmet cam (both ride on the head)</summary>
        public bool FirstPerson => _core.FirstPerson;
        /// <summary>the camera is off the rider (free fly): TS stops stepping the rider while it is (RideFrame.detached)</summary>
        public bool Detached => _core.Detached;

        /// <summary>One frame: the camera for the mode on the rider's render pose, then C cycles and ` toggles free fly.</summary>
        public void Frame(float dt, in CameraInput i)
        {
            Apply(_core.Update(dt, i, camera.fieldOfView));
            var t = camera.transform;
            _core.Keys(i, t.position.ToFloat3(), t.forward.ToFloat3());
        }

        /// <summary>behind the rider at the slow chase framing, looking at the head (a restart, a drop in)</summary>
        public void Snap() => Apply(_core.Snap(camera.fieldOfView));

        public void Cycle()
        {
            var t = camera.transform;
            _core.Cycle(t.position.ToFloat3(), t.forward.ToFloat3());
        }

        /// <summary>start free fly from the current camera pose</summary>
        public void EnterFree()
        {
            var t = camera.transform;
            _core.EnterFree(t.position.ToFloat3(), t.forward.ToFloat3());
        }

        /// <summary>the pose on the camera, with the same native calls in the same order the math used to make itself</summary>
        void Apply(in CameraPose p)
        {
            Pose = p;
            var t = camera.transform;
            if (p.Aim == CameraAim.Euler)
                t.SetPositionAndRotation(p.Position.ToVector3(), Quaternion.Euler(p.Euler.X, p.Euler.Y, p.Euler.Z));
            else
            {
                t.position = p.Position.ToVector3();
                t.LookAt(p.Target.ToVector3());
            }
            if (p.Aim == CameraAim.LookAtShaken)
            {
                t.Translate(p.ShakeX, p.ShakeY, 0, Space.Self);
                t.Rotate(0, 0, p.ShakeRoll, Space.Self);
            }
            camera.fieldOfView = p.Fov;
            camera.nearClipPlane = FirstPerson ? FirstPersonNear : EyeCamera.Near;
        }

        /// <summary>the target as the engine-free camera reads it: the eye as a Float3</summary>
        sealed class TargetSubject : ICameraSubject
        {
            readonly ICameraTarget _target;

            public TargetSubject(ICameraTarget target) => _target = target;

            public Rider Rider => _target.Rider;
            public bool Tuck => _target.Tuck;
            public bool OnLift => _target.OnLift;
            public bool LiftAirborne => _target.LiftAirborne;

            public bool Eye(out Float3 eye)
            {
                bool has = _target.Eye(out var e);
                eye = e.ToFloat3();
                return has;
            }

            public double GroundHeight(double x, double y) => _target.GroundHeight(x, y);
            public double BumpAt(double x, double y) => _target.BumpAt(x, y);
            public bool Absorb(double x, double y, out double z, out double vz, out double weight) =>
                _target.Absorb(x, y, out z, out vz, out weight);

            public Float3 TurnAboutUp(float degrees, Float3 v) => Float3Unity.TurnAboutUp(degrees, v);
        }
    }
}
