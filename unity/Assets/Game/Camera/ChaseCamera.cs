using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// The ride cameras' math without UnityEngine: the four third-person framings with their lag, lead and look-ahead,
    /// first person and the helmet cam, free fly, look behind and free look, the speed FOV, the ground clearance and the
    /// trunk pull-in, the chair framing and the rumble. Each frame gives a <see cref="CameraPose"/> that
    /// <see cref="CameraRig"/> puts on the Unity camera. The float math copies Unity's (Float3, UnityMath, and Mono's
    /// double evaluation of a float formula, see UnityMath) so its bits match the rig it came out of under Mono and .NET
    /// alike; the camera golden holds it to them. Port of
    /// game/src/world/ChaseCamera.ts.
    /// </summary>
    public sealed partial class ChaseCamera
    {
        /// <summary>clearance kept from a trunk, and the closest the chase camera gets to the rider's head when pulled in</summary>
        const float CamPad = 1.0f, CamMin = 1.5f;
        /// <summary>first-person roll: per unit edge angle, the cap, and the speed (m/s) at which it is fully applied</summary>
        const float FpRollK = 0.16f, FpRollMax = 10 * UnityMath.Deg2Rad, FpRollFullSpeed = 8;
        /// <summary>the default camera stopped or slow relaxes back to this</summary>
        const float SlowDist = 5.5f, SlowHeight = 4.2f;
        /// <summary>aiming at the ground: never more than AimDrop (rise / run) below the rider, nor AimRise above</summary>
        const float AimDrop = 0.6f, AimRise = 0.15f;
        /// <summary>speeds (m/s) between which the default blends from the slow framing to its at-speed one</summary>
        const float ChaseBlendLo = 3, ChaseBlendHi = 12;
        /// <summary>look behind: first person tips up FpGlanceUp; the chase cameras' orbit pitch, height cap, aim and frame band</summary>
        const float FpGlanceUp = 0.09f;
        const float GlancePitch = -0.05f, GlanceHeight = 2.0f, GlanceAimBack = 25, GlanceAimUp = 2;
        const float GlanceLow = 0.2f, GlanceHigh = 0.72f;
        /// <summary>
        /// the close camera's height cap looking behind: so near the rider, from GlanceHeight the view that keeps them in
        /// frame meets the snow just behind them, not the run above
        /// </summary>
        const float CloseGlanceHeight = 1.3f;
        /// <summary>first-person head steadying time (s) and the slope pitch easing (s)</summary>
        const float FpSteady = 0.12f, FpPitchTau = 0.4f;
        /// <summary>rate (1/s) the first person view rights itself once a flip is back on the snow (the fp roll's rate)</summary>
        const float FpFlipSettle = 6;
        /// <summary>rate (1/s) the chase cameras turn toward the travel direction on a full mogul field</summary>
        const float BumpYawRate = 3.3f;
        /// <summary>
        /// the slope a framing's Sight reads: the fall over SightAhead m ahead, at most SightFall m per m (45 degrees), eased
        /// over SightTau s so a bump or a crest does not bob the camera
        /// </summary>
        const float SightAhead = 8, SightFall = 1, SightTau = 0.4f;
        /// <summary>
        /// the trunk pull-in lets the camera back out only once the line to it has been clear PullHold s, then at
        /// PullRelease (1/s), so a glade's trunks one after another hold it in rather than pump it in and out
        /// </summary>
        const float PullHold = 0.5f, PullRelease = 1.5f;
        static readonly CameraMode[] Order =
            { CameraMode.chase, CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet, CameraMode.free };

        readonly ICameraSubject _subject;
        readonly Func<float> _random;

        Float3 _pos, _look, _desired, _fwd;
        // free fly
        float _yaw, _pitch = -0.2f;
        Float3 _freePos;
        // first person
        float _lookYaw, _lookPitch, _fpRoll, _fpPitch, _fpBob, _fpDip, _fpFlip;
        double _fpZ = double.NaN, _fpZv;
        Float3 _fpLook;
        // chase free look
        float _orbitYaw, _orbitPitch, _glanceW;
        // shake
        float _shake, _lastShock, _rumbleT;
        // the slope Sight reads (NaN until measured); the share of the offset the trunk pull-in leaves, and how long clear
        float _fall = float.NaN, _pull = 1, _pullClear;

        /// <param name="random">a value in [0, 1] for the footfall kick's jitter (UnityEngine.Random.value in the game)</param>
        public ChaseCamera(ICameraSubject subject, Func<float> random)
        {
            _subject = subject;
            _random = random;
        }

        public CameraMode Mode { get; set; } = CameraMode.chase;
        /// <summary>the close camera's framing: <see cref="Close"/>, or the -closeCam knobs over it</summary>
        public Framing CloseView { get; set; } = Close;
        /// <summary>the camera C last picked: free fly toggles back to it</summary>
        public CameraMode Home { get; set; } = CameraMode.chase;
        /// <summary>base FOV for the chase cameras (degrees)</summary>
        public float BaseFov { get; set; } = 68;
        /// <summary>first person's own vertical FOV (degrees), before the speed widens it; the default is FirstPersonLens's</summary>
        public float FpFov { get; set; } = 83;
        /// <summary>Widen view with speed, Camera shake, First person shake (0..1)</summary>
        public bool SpeedFov { get; set; }
        public bool CamShake { get; set; }
        public float FpShake { get; set; }
        /// <summary>look behind held, as of the last frame's keys (first person reads it a frame late)</summary>
        public bool Glance { get; set; }
        /// <summary>Outrun's footfall kick 0..1 on the chase cameras; decays on its own</summary>
        public float Kick { get; set; }

        /// <summary>first person or the helmet cam (both ride on the head)</summary>
        public bool FirstPerson => Mode == CameraMode.fp || Mode == CameraMode.helmet;
        /// <summary>the camera is off the rider (free fly): the ride stops stepping the rider while it is</summary>
        public bool Detached => Mode == CameraMode.free;

        /// <summary>
        /// One frame's camera for the mode, on the rider's render pose (put back after, even on a throw).
        /// <paramref name="fov"/> is the camera's field of view now: other code sets it too, and the cameras ease from it.
        /// </summary>
        public CameraPose Update(float dt, in CameraInput input, float fov)
        {
            var r = _subject.Rider;
            r.ApplyRenderPose();
            try
            {
                FollowGrind(r, dt);
                if (Mode == CameraMode.free) return UpdateFree(dt, input);
                FollowPipe(r, dt);
                if (FirstPerson)
                {
                    return UpdateFirstPerson(r, dt, _subject.Tuck, _subject.OnLift || input.looking, input.lookDx, input.lookDy,
                        _subject.Eye(out var e) ? e : (Float3?)null, fov);
                }
                FreeLook(input.looking, dt, input.lookDx, input.lookDy, input.glance);
                return UpdateThirdPerson(r, dt, _subject.Tuck, _subject.OnLift && _subject.LiftAirborne, fov);
            }
            finally { r.RestoreSimPose(); }
        }

        /// <summary>
        /// The camera keys, after the frame's pose is on the camera: C cycles (the camera cycled to is the one free fly
        /// comes back to) and ` toggles free fly, which starts from the camera's position and forward.
        /// </summary>
        public void Keys(in CameraInput input, Float3 cameraPosition, Float3 cameraForward)
        {
            Glance = input.glance;
            if (input.cycle)
            {
                Cycle(cameraPosition, cameraForward);
                if (Mode != CameraMode.free) Home = Mode;
            }
            if (input.fly)
            {
                Mode = Mode == CameraMode.free ? Home : CameraMode.free;
                if (Mode == CameraMode.free) EnterFree(cameraPosition, cameraForward);
            }
        }

        /// <summary>
        /// behind the rider at the slow framing, looking at the head (a restart, a drop in); the rumble, the trunk pull-in and
        /// the slope Sight reads start over
        /// </summary>
        public CameraPose Snap(float fov)
        {
            var r = _subject.Rider;
            _fwd = HeadingDir(r.Heading);
            _pos = WorldFrame.Point(r.X, r.Y, r.Z) - _fwd * SlowDist + Float3.Up * SlowHeight;
            _look = WorldFrame.Point(r.X, r.Y, r.Z + 1.2);
            _rumbleT = 0;
            _fall = float.NaN;
            _pull = 1;
            LeavePipe();
            LeaveGrind();
            return new CameraPose { Aim = CameraAim.LookAt, Position = _pos, Target = _look, Fov = fov };
        }

        public void Cycle(Float3 cameraPosition, Float3 cameraForward)
        {
            Mode = Order[(Array.IndexOf(Order, Mode) + 1) % Order.Length];
            if (Mode == CameraMode.free) EnterFree(cameraPosition, cameraForward);
        }

        /// <summary>start free fly from the camera's pose</summary>
        public void EnterFree(Float3 cameraPosition, Float3 cameraForward)
        {
            Mode = CameraMode.free;
            _freePos = cameraPosition;
            _yaw = UnityMath.Atan2(cameraForward.X, cameraForward.Z);
            _pitch = UnityMath.Asin(UnityMath.Clamp(cameraForward.Y, -1, 1));
        }

        /// <summary>
        /// free fly: the mouse turns, W / S along the view, A / D sideways, Q / E down / up, Shift fast (a pad: the sticks,
        /// L2 / R2, L3); 1.5 m over the snow
        /// </summary>
        CameraPose UpdateFree(float dt, in CameraInput i)
        {
            _yaw = (float)(_yaw + (double)i.lookDx * 0.003f);
            _pitch = UnityMath.Clamp((float)(_pitch - (double)i.lookDy * 0.003f), -1.5f, 1.5f);
            var dir = new Float3(
                UnityMath.Sin(_yaw) * UnityMath.Cos(_pitch), UnityMath.Sin(_pitch), UnityMath.Cos(_yaw) * UnityMath.Cos(_pitch));
            var right = new Float3(UnityMath.Cos(_yaw), 0, -UnityMath.Sin(_yaw));
            float speed = (i.flyFast ? 400 : 60) * dt;
            _freePos += dir * (speed * i.flyForward) + right * (speed * i.flySide);
            _freePos.Y = (float)(_freePos.Y + (double)speed * i.flyRise);
            float ground = Ground(_freePos) + 1.5f;
            if (_freePos.Y < ground) _freePos.Y = ground;
            return new CameraPose { Aim = CameraAim.LookAt, Position = _freePos, Target = _freePos + dir, Fov = 70 };
        }

        /// <summary>
        /// The rumble from the snow under the board (none on corduroy, more off-piste, most on rock and scree, growing
        /// with speed) plus the landing shake; sums of sines. An offset (m) along the camera's x and y and a roll (rad).
        /// </summary>
        (float x, float y, float roll) Rumble(Rider r, float dt, float scale, float landScale)
        {
            float ls = (float)r.LandingShock;
            if (ls > (double)_lastShock + 0.2f && ls > 0.4f) _shake = UnityMath.Min(1, ls);
            _lastShock = ls;
            _shake *= UnityMath.Exp(-dt * 7);
            if (!CamShake) return (0, 0, 0);
            var s = r.Surface;
            var sn = r.Snow;
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            double rough = r.OnGround && !r.IsOnFoot
                ? (double)(float)((1 - 0.8 * s.Groomed) * (1 + 1.5 * Math.Min(1, s.Rock + s.Scree))
                    * Math.Max(0.15, 1 + 1.0 * sn.jolt + 0.6 * r.Chop - 0.7 * sn.powder - 0.6 * sn.ice)) * UnityMath.Min(1, spd / 25)
                : 0;
            _rumbleT = (float)(_rumbleT + (double)dt * (6 + (double)spd * 0.6f));
            float t = _rumbleT;
            float a = (float)((double)rough * 0.03f * scale), sk = (float)((double)_shake * _shake * 0.12f * landScale);
            return (
                (float)((double)a * (UnityMath.Sin(t * 1.7f) + 0.5 * UnityMath.Sin(t * 4.3f)) + (double)sk * UnityMath.Sin(t * 23)),
                (float)((double)a * (UnityMath.Sin((float)((double)t * 2.3f + 1)) + 0.5 * UnityMath.Sin(t * 5.1f))
                    + (double)sk * UnityMath.Sin((float)((double)t * 29 + 2))),
                (float)((double)a * 0.4f * UnityMath.Sin((float)((double)t * 1.3f + 2)) + (double)sk * 0.3f * UnityMath.Sin(t * 17)));
        }

        /// <summary>the drawn snow under a Unity point, as a Unity y (NaN where the pack has none)</summary>
        float Ground(Float3 p)
        {
            var (x, y, _) = WorldFrame.ToPack(p);
            return (float)(_subject.GroundHeight(x, y) - WorldFrame.Origin.z);
        }

        static Float3 HeadingDir(double heading) => new Float3((float)Math.Sin(heading), 0, (float)Math.Cos(heading));

        static float Flat(Float3 v) => UnityMath.Sqrt((float)((double)v.X * v.X + (double)v.Z * v.Z));

        /// <summary>for p += (target - p) * kf each frame of dt, the time to lead a steady target by so p lands on it</summary>
        static float LagTime(float dt, float kf) => kf > 1e-6f ? (float)((double)dt * (1 - (double)kf) / kf) : 0;
    }
}
