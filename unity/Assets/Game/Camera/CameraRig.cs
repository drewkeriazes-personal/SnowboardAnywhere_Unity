using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-448 (U-59): TS game/src/world/ChaseCamera.ts on a Unity camera, line for line: the four third-person framings
    /// (chase, close, far, cinematic) with their lag, lead and look-ahead, first person and the helmet cam on the head, free
    /// fly, look behind and free look in every camera, the speed FOV, the ground clearance and the trunk pull-in, the chair
    /// framing on a lift, and the rumble. <see cref="Frame"/> is TS RideFrame.cameras plus the camera keys of RidingState.
    /// Space is Unity's through <see cref="WorldFrame"/>; TS three.js (x, y, -z) is Unity (x, y, z), so a TS rotation of
    /// -a about +y is a Unity rotation of +a, and TS Euler(pitch, -yaw, roll, 'YXZ') is Unity Euler(-pitch, yaw, roll).
    /// </summary>
    public sealed class CameraRig
    {
        /// <summary>BUG-032: clearance kept from a trunk, and the closest the chase camera gets to the rider's head when pulled in</summary>
        const float CAM_PAD = 1.0f, CAM_MIN = 1.5f;
        /// <summary>first-person roll (BUG-031): per unit edge angle, the cap, and the speed (m/s) at which it is fully applied</summary>
        const float FP_ROLL_K = 0.16f, FP_ROLL_MAX = 10 * Mathf.Deg2Rad, FP_ROLL_FULL_SPEED = 8;

        /// <summary>FEAT-122: how each third-person camera frames the rider (metres); see TS FRAMING</summary>
        struct Framing
        {
            public float dist, height, clear, lookAhead, lookUp, tuckDrop, side, lead;
            public bool aimGround;
        }
        static readonly Framing Chase = new Framing { dist = 4.5f, height = 4.0f, clear = 3.6f, lookAhead = 10, lookUp = 1.0f, aimGround = true, tuckDrop = 0.3f, side = 0, lead = 1 };
        static readonly Framing Close = new Framing { dist = 2.6f, height = 1.3f, clear = 1.0f, lookAhead = 4, lookUp = 1.5f, tuckDrop = 0.25f, side = 0, lead = 1 };
        static readonly Framing Far = new Framing { dist = 11, height = 6.5f, clear = 1.2f, lookAhead = 3, lookUp = 0.6f, tuckDrop = 0.4f, side = 0, lead = 1 };
        static readonly Framing Cine = new Framing { dist = 11, height = 1.3f, clear = 1.2f, lookAhead = 0, lookUp = 1.0f, tuckDrop = 0.6f, side = 5, lead = 0 };
        /// <summary>FEAT-122: the default camera stopped or slow relaxes back to this</summary>
        const float SLOW_DIST = 5.5f, SLOW_HEIGHT = 4.2f;
        /// <summary>aimGround: the aim never drops faster than AIM_DROP (rise / run) below the rider, nor rises above it more than AIM_RISE</summary>
        const float AIM_DROP = 0.6f, AIM_RISE = 0.15f;
        /// <summary>speeds (m/s) between which the default blends from the slow framing to its at-speed one</summary>
        const float CHASE_BLEND_LO = 3, CHASE_BLEND_HI = 12;
        /// <summary>BUG-057 look behind: first person tips up FP_GLANCE_UP; the chase cameras' orbit pitch, height cap, aim and frame band</summary>
        const float FP_GLANCE_UP = 0.09f;
        const float GLANCE_PITCH = -0.05f, GLANCE_HEIGHT = 2.0f, GLANCE_AIM = 25, GLANCE_AIM_UP = 2;
        const float GLANCE_LOW = 0.2f, GLANCE_HIGH = 0.72f;
        /// <summary>BUG-051: first-person head steadying time (s) and the slope pitch easing (s)</summary>
        const float FP_STEADY = 0.12f, FP_PITCH_TAU = 0.4f;
        /// <summary>BUG-065: rate (1/s) the chase cameras turn toward the travel direction on a full mogul field</summary>
        const float BUMP_YAW_RATE = 3.3f;
        static readonly CameraMode[] Order = { CameraMode.chase, CameraMode.close, CameraMode.far, CameraMode.cine, CameraMode.fp, CameraMode.helmet, CameraMode.free };

        public readonly Camera camera;
        public readonly ICameraTarget target;
        public CameraMode mode = CameraMode.chase;
        /// <summary>the camera C last picked (TS settings.camera): free fly toggles back to it</summary>
        public CameraMode home = CameraMode.chase;
        /// <summary>base FOV for the chase cameras (TS settings.fov, default 68)</summary>
        public float baseFov = 68;
        /// <summary>FEAT-045 toggles, TS settings defaults: Widen view with speed, Camera shake, First person shake (0..1)</summary>
        public bool speedFov, camShake;
        public float fpShake;
        /// <summary>look behind held (first person turns the head round; the chase cams orbit in FreeLook); set after each frame as TS does</summary>
        public bool glance;
        /// <summary>Outrun (FEAT-101): footfall kick 0..1 on the chase cameras, decays on its own</summary>
        public float kick;
        /// <summary>the pose the last frame (or <see cref="Snap"/>) gave the camera, in plain numbers</summary>
        public CameraPose Pose { get; private set; }

        Vector3 pos, look, desired, fwd;
        // free fly
        float yaw, pitch = -0.2f;
        Vector3 freePos;
        // first person
        float lookYaw, lookPitch, fpRoll, fpPitch, fpBob, fpDip;
        double fpZ = double.NaN, fpZv;
        Vector3 fpLook;
        // chase free look
        float orbitYaw, orbitPitch, glanceW;
        // shake
        float shake, lastShock, rumbleT;

        public CameraRig(Camera camera, ICameraTarget target)
        {
            this.camera = camera;
            this.target = target;
            camera.fieldOfView = 70;
            camera.nearClipPlane = EyeCamera.Near;
            camera.farClipPlane = EyeCamera.Far;
            camera.usePhysicalProperties = false;
        }

        /// <summary>first person or the helmet cam (both ride on the head)</summary>
        public bool FirstPerson => mode == CameraMode.fp || mode == CameraMode.helmet;
        /// <summary>the camera is off the rider (free fly): TS stops stepping the rider while it is (RideFrame.detached)</summary>
        public bool Detached => mode == CameraMode.free;

        /// <summary>
        /// One frame (TS RideFrame.cameras, then the camera keys as RidingState reads them after it): the camera for the
        /// mode on the rider's render pose, then C cycles and ` toggles free fly.
        /// </summary>
        public void Frame(float dt, in CameraInput i)
        {
            var r = target.Rider;
            r.ApplyRenderPose();
            try
            {
                if (mode == CameraMode.free) UpdateFree(dt, i);
                else if (FirstPerson) UpdateFirstPerson(r, dt, target.Tuck, target.OnLift || i.looking, i.lookDx, i.lookDy, target.Eye(out var e) ? e : (Vector3?)null);
                else
                {
                    FreeLook(i.looking, dt, i.lookDx, i.lookDy, i.glance);
                    Update(r, dt, target.Tuck, target.OnLift && target.LiftAirborne);
                }
            }
            finally { r.RestoreSimPose(); }
            glance = i.glance;
            if (i.cycle)
            {
                Cycle();
                if (mode != CameraMode.free) home = mode; // FEAT-128: the camera you cycle to is the one you come back to
            }
            if (i.fly)
            {
                mode = mode == CameraMode.free ? home : CameraMode.free;
                if (mode == CameraMode.free) EnterFree();
            }
        }

        /// <summary>behind the rider at the slow chase framing, looking at the head (a restart, a drop in)</summary>
        public void Snap()
        {
            var r = target.Rider;
            fwd = HeadingDir(r.Heading);
            pos = WorldFrame.ToUnity(r.X, r.Y, r.Z) - fwd * SLOW_DIST + Vector3.up * SLOW_HEIGHT;
            look = WorldFrame.ToUnity(r.X, r.Y, r.Z + 1.2);
            camera.transform.position = pos;
            camera.transform.LookAt(look);
            Pose = new CameraPose { Aim = CameraAim.LookAt, Position = pos.ToFloat3(), Target = look.ToFloat3(), Fov = camera.fieldOfView };
            rumbleT = 0; // BUG-147: the rumble starts over too, so a still after a snap is the same every run
        }

        public void Cycle()
        {
            mode = Order[(Array.IndexOf(Order, mode) + 1) % Order.Length];
            if (mode == CameraMode.free) EnterFree();
        }

        /// <summary>start free fly from the current camera pose</summary>
        public void EnterFree()
        {
            mode = CameraMode.free;
            freePos = camera.transform.position;
            var d = camera.transform.forward;
            yaw = Mathf.Atan2(d.x, d.z);
            pitch = Mathf.Asin(Mathf.Clamp(d.y, -1, 1));
        }

        /// <summary>free fly: mouse turns, W / S along the view, A / D sideways, Q / E down / up, Shift fast; never under 1.5 m over the snow</summary>
        void UpdateFree(float dt, in CameraInput i)
        {
            yaw += i.lookDx * 0.003f;
            pitch = Mathf.Clamp(pitch - i.lookDy * 0.003f, -1.5f, 1.5f);
            var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
            float speed = (i.flyFast ? 400 : 60) * dt;
            freePos += dir * (speed * i.flyForward) + right * (speed * i.flySide);
            freePos.y += speed * i.flyRise;
            float ground = Ground(freePos) + 1.5f;
            if (freePos.y < ground) freePos.y = ground;
            camera.transform.position = freePos;
            camera.transform.LookAt(freePos + dir);
            camera.fieldOfView = 70;
            Pose = new CameraPose { Aim = CameraAim.LookAt, Position = freePos.ToFloat3(), Target = (freePos + dir).ToFloat3(), Fov = 70 };
        }

        /// <summary>
        /// FEAT-045: camera rumble from the snow under the board (none on corduroy, more off-piste, most on rock and scree,
        /// growing with speed) plus the landing shake; sums of sines. A small offset (m) in camera x, y and a roll (rad).
        /// </summary>
        (float x, float y, float roll) Rumble(Rider r, float dt, float scale, float landScale)
        {
            float ls = (float)r.LandingShock;
            if (ls > lastShock + 0.2f && ls > 0.4f) shake = Mathf.Min(1, ls);
            lastShock = ls;
            shake *= Mathf.Exp(-dt * 7);
            if (!camShake) return (0, 0, 0);
            var s = r.Surface;
            var sn = r.Snow;
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            float rough = r.OnGround && !r.IsOnFoot
                ? (float)((1 - 0.8 * s.Groomed) * (1 + 1.5 * Math.Min(1, s.Rock + s.Scree)) * Math.Max(0.15, 1 + 1.0 * sn.jolt + 0.6 * r.Chop - 0.7 * sn.powder - 0.6 * sn.ice)) * Mathf.Min(1, spd / 25)
                : 0;
            rumbleT += dt * (6 + spd * 0.6f);
            float t = rumbleT, a = rough * 0.03f * scale, sk = shake * shake * 0.12f * landScale;
            return (
                a * (Mathf.Sin(t * 1.7f) + 0.5f * Mathf.Sin(t * 4.3f)) + sk * Mathf.Sin(t * 23),
                a * (Mathf.Sin(t * 2.3f + 1) + 0.5f * Mathf.Sin(t * 5.1f)) + sk * Mathf.Sin(t * 29 + 2),
                a * 0.4f * Mathf.Sin(t * 1.3f + 2) + sk * 0.3f * Mathf.Sin(t * 17));
        }

        /// <summary>
        /// First person: the eye at the posed head (or a fixed helmet height without one), looking along the velocity with a
        /// little lag, rolled into carves, the height steadied, the slope pitch eased; the helmet cam sits on top and back.
        /// `onLift` (a lift, or free look held) lets the mouse look round. Look behind turns the head round and a little up.
        /// </summary>
        void UpdateFirstPerson(Rider r, float dt, bool tuck, bool onLift, float dx, float dy, Vector3? eye)
        {
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            // heading to look along: velocity when moving, board heading when slow or airborne
            float hx = (float)Math.Sin(r.Heading), hy = (float)Math.Cos(r.Heading);
            float fx = hx, fy = hy;
            if (r.OnGround && spd > 3 && !onLift)
            {
                float b = Mathf.Min(1, (spd - 3) / 6);
                fx = hx * (1 - b) + (float)r.Vx / spd * b;
                fy = hy * (1 - b) + (float)r.Vy / spd * b;
            }
            float fl = Mathf.Sqrt(fx * fx + fy * fy);
            if (fl == 0) fl = 1;
            var aim = new Vector3(fx / fl, 0, fy / fl);
            if (fpLook.sqrMagnitude == 0) fpLook = aim;
            fpLook = Vector3.LerpUnclamped(fpLook, aim, 1 - Mathf.Exp(-dt * (onLift ? 3 : 9))).normalized;
            if (onLift)
            {
                lookYaw = Mathf.Clamp(lookYaw + dx * 0.003f, -2.1f, 2.1f);
                lookPitch = Mathf.Clamp(lookPitch - dy * 0.003f, -1.0f, 1.0f);
            }
            else if (glance)
            {
                // FEAT-124: look back over the shoulder, a little up so the run above is in frame (BUG-057)
                float k = Mathf.Min(1, dt * 10);
                lookYaw += (Mathf.PI * 0.95f - lookYaw) * k;
                lookPitch += (FP_GLANCE_UP - lookPitch) * k;
            }
            else
            {
                lookYaw *= Mathf.Exp(-dt * 6);
                lookPitch *= Mathf.Exp(-dt * 6);
            }
            float crouch = (tuck ? 0.45f : 0) + (float)r.LandingShock * 0.5f + (float)r.JumpCharge * 0.3f;
            fpDip += (crouch - fpDip) * Mathf.Min(1, dt * 8);
            // BUG-051: no stride bob on the board; a small one walking
            float bobAmp = r.OnGround && !onLift && r.IsOnFoot ? Mathf.Min(0.03f, spd * 0.01f) : 0;
            // BUG-051: an alpha-beta filter on the rider's height follows a steady descent with no lag but not the ripples
            if (double.IsNaN(fpZ) || Math.Abs(r.Z - fpZ) > 3 || onLift) { fpZ = r.Z; fpZv = r.Vz; }
            else
            {
                double pz = fpZ + fpZv * dt, res = r.Z - pz;
                double al = 1 - Math.Exp(-dt / FP_STEADY), be = al * al / (2 - al);
                fpZ = pz + al * res;
                fpZv += be * res / Math.Max(dt, 1e-4);
            }
            float steady = (float)(fpZ - r.Z);
            fpBob += dt * (4 + spd * 0.3f);
            float bob = Mathf.Sin(fpBob) * bobAmp;
            // the ground normal tilt, blended toward world up, so the head stays upright-ish relative to the slope
            var n = new Vector3((float)r.Normal[0] * 0.35f, 1, (float)r.Normal[1] * 0.35f).normalized;
            Vector3 p;
            if (eye.HasValue)
            {
                // the posed head already crouches, tucks and compresses; 0.12 m forward keeps the helmet behind the eye
                p = eye.Value + n * bob + fpLook * 0.12f;
                p.y += steady;
            }
            else
            {
                float h = 1.6f - fpDip * 0.5f + bob + (onLift ? 0.2f : 0);
                p = WorldFrame.ToUnity(r.X, r.Y, fpZ) + n * h + fpLook * 0.15f;
            }
            // FEAT-045 helmet cam: a GoPro on top of the helmet, a little back, wide and level
            bool helmet = mode == CameraMode.helmet;
            if (helmet) p += n * 0.2f - fpLook * 0.2f;
            float sh = fpShake * (helmet ? 2 : 1);
            var (rx, ry, rr) = Rumble(r, dt, sh * 1.1f, Mathf.Min(1, fpShake * 3));
            float jx = rr * 0.5f;
            p += new Vector3(fpLook.z, 0, -fpLook.x) * rx; // along the view's right
            p.y += ry;
            // roll into carves (BUG-031): a body lean that grows with speed, at most FP_ROLL_MAX
            float rollT = r.OnGround && !onLift
                ? Mathf.Clamp(-(float)r.EdgeAngle * FP_ROLL_K * Mathf.Min(1, spd / FP_ROLL_FULL_SPEED), -FP_ROLL_MAX, FP_ROLL_MAX)
                : 0;
            fpRoll += (rollT - fpRoll) * Mathf.Min(1, dt * 6);
            // pitch: a quarter of the slope down it, eased over FP_PITCH_TAU (BUG-051)
            float slopePitch = r.OnGround ? Mathf.Atan2(-(float)(r.Vx * r.Normal[0] + r.Vy * r.Normal[1]), Mathf.Max(0.3f, spd)) * 0.25f : 0;
            fpPitch += (slopePitch - fpPitch) * (1 - Mathf.Exp(-dt / FP_PITCH_TAU));
            // BUG-057: turned round, the slope tilt flips, so looking back you look up the run
            float pch = Mathf.Clamp((fpPitch - (tuck ? 0.06f : 0)) * Mathf.Cos(lookYaw) + lookPitch, -1.2f, 1.2f);
            float yw = Mathf.Atan2(fpLook.x, fpLook.z) + lookYaw;
            var t = camera.transform;
            t.SetPositionAndRotation(p, Quaternion.Euler(-pch * Mathf.Rad2Deg, yw * Mathf.Rad2Deg, (fpRoll + jx) * Mathf.Rad2Deg));
            // keep the eye out of the snow
            float ground = Ground(p);
            if (p.y < ground + 0.6f) t.position = new Vector3(p.x, ground + 0.6f, p.z);
            // the helmet cam is a fixed wide lens; first person opens with speed
            float fov = helmet ? baseFov + 40 : baseFov + 30 + (speedFov ? Mathf.Min(14, (float)r.Speed * 0.4f) + (tuck ? 3 : 0) : 0) - (float)r.LandingShock * 6;
            camera.fieldOfView += (fov - camera.fieldOfView) * Mathf.Min(1, dt * 5);
            var euler = new Float3(-pch * Mathf.Rad2Deg, yw * Mathf.Rad2Deg, (fpRoll + jx) * Mathf.Rad2Deg);
            Pose = new CameraPose { Aim = CameraAim.Euler, Position = t.position.ToFloat3(), Euler = euler, Fov = camera.fieldOfView };
        }

        /// <summary>chase-camera orbit while free look is held (radians), eased back on release; `glance` swings it round behind</summary>
        void FreeLook(bool held, float dt, float dx, float dy, bool glance)
        {
            glanceW = glance ? glanceW + (1 - glanceW) * (1 - Mathf.Exp(-dt * 10)) : glanceW * Mathf.Exp(-dt * 5);
            if (glance)
            {
                float k = 1 - Mathf.Exp(-dt * 10);
                float to = orbitYaw < 0 ? -Mathf.PI : Mathf.PI;
                // BUG-057: low on the downhill side
                orbitYaw += (to - orbitYaw) * k;
                orbitPitch += (GLANCE_PITCH - orbitPitch) * k;
            }
            else if (held)
            {
                orbitYaw += dx * 0.004f;
                orbitPitch = Mathf.Clamp(orbitPitch + dy * 0.003f, -0.35f, 1.2f);
            }
            else
            {
                float k = Mathf.Exp(-dt * 5);
                orbitYaw = Mathf.Atan2(Mathf.Sin(orbitYaw), Mathf.Cos(orbitYaw)) * k;
                orbitPitch *= k;
            }
        }

        /// <summary>the third-person cameras (chase, close, far, cine), or behind the seat on an airborne lift</summary>
        void Update(Rider r, float dt, bool tuck, bool onLift)
        {
            var t = camera.transform;
            bool orbiting = Mathf.Abs(orbitYaw) > 0.02f || Mathf.Abs(orbitPitch) > 0.02f;
            var orbit = Quaternion.AngleAxis(orbitYaw * Mathf.Rad2Deg, Vector3.up);
            float cp = Mathf.Cos(orbitPitch), sp = Mathf.Sin(orbitPitch);
            if (onLift)
            {
                // chair: behind and a little above the seat, looking up the line
                float ls = (float)Geom2D.Length(r.Vx, r.Vy);
                if (ls == 0) ls = 1;
                fwd = new Vector3((float)r.Vx / ls, 0, (float)r.Vy / ls);
                var seat = WorldFrame.ToUnity(r.X, r.Y, r.Z);
                var lb = orbit * fwd;
                desired = seat - lb * (6.5f * cp) + Vector3.up * (2.2f + 6.5f * sp);
                float lg = Ground(desired);
                if (desired.y < lg + 1.5f) desired.y = lg + 1.5f;
                pos = Vector3.LerpUnclamped(pos, desired, 1 - Mathf.Exp(-dt * (orbiting ? 12 : 4)));
                look = Vector3.LerpUnclamped(look, seat + lb * (orbiting ? 0 : 6) + Vector3.up * 0.5f, 1 - Mathf.Exp(-dt * (orbiting ? 12 : 6)));
                t.position = pos;
                t.LookAt(look);
                camera.fieldOfView += (baseFov - camera.fieldOfView) * Mathf.Min(1, dt * 4);
                Pose = new CameraPose { Aim = CameraAim.LookAt, Position = pos.ToFloat3(), Target = look.ToFloat3(), Fov = camera.fieldOfView };
                return;
            }
            bool cine = mode == CameraMode.cine;
            var f = mode == CameraMode.close ? Close : mode == CameraMode.far ? Far : cine ? Cine : Chase;
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            float dist = f.dist, height = f.height;
            if (mode == CameraMode.chase)
            {
                // FEAT-122: relaxes back a little when slow or stopped
                float b = (float)Geom2D.SmoothStep(spd, CHASE_BLEND_LO, CHASE_BLEND_HI);
                dist = SLOW_DIST + (f.dist - SLOW_DIST) * b;
                height = SLOW_HEIGHT + (f.height - SLOW_HEIGHT) * b;
            }
            // BUG-057: looking behind, come down near the rider's height
            float g = glanceW;
            height += (Mathf.Min(height, GLANCE_HEIGHT) - height) * g;
            // BUG-065: on a mogul field follow the smoothed ground and ease the heading
            bool ab = target.Absorb(r.X, r.Y, out double abZ, out double abVz, out double abW);
            float bw = ab ? (float)abW : 0;
            if (spd > 2.5f && !r.IsOnFoot)
            {
                var v = new Vector3((float)r.Vx / spd, 0, (float)r.Vy / spd);
                fwd = bw > 0.001f ? Vector3.LerpUnclamped(fwd, v, 1 - Mathf.Exp(-dt * (BUMP_YAW_RATE + (1 - bw) * 30))).normalized : v;
            }
            else fwd = Vector3.LerpUnclamped(fwd, HeadingDir(r.Heading), Mathf.Min(1, dt * 2)).normalized; // on foot: behind where you face
            var riderPos = WorldFrame.ToUnity(r.X, r.Y, ab ? abZ : r.Z);
            // free look: swing the camera around the rider (yaw) and up over them (pitch)
            var back = orbit * fwd;
            desired = riderPos - back * (dist * cp) + Vector3.up * (height - (tuck ? f.tuckDrop : 0) + dist * sp);
            if (f.side != 0) desired += new Vector3(back.z, 0, -back.x) * f.side;
            // keep the camera above the snow
            float ground = Ground(desired);
            if (desired.y < ground + f.clear) desired.y = ground + f.clear;
            // BUG-032: a trunk, rock or wall between the rider and the camera pulls the camera in front of it, quickly
            bool blocked = PullIn(r, ref desired);
            float k = 1 - Mathf.Exp(-dt * (blocked ? 20 : orbiting ? 12 : cine ? 1.6f : r.OnGround ? 5 : 3));
            // FEAT-122: lead the target by the steady-state lag so the camera holds its distance at speed
            float vz = r.OnGround ? (float)(ab ? abVz : r.Vz) : 0;
            float lead = f.lead * LagTime(dt, k);
            var vel = new Vector3((float)r.Vx, vz, (float)r.Vy);
            pos = Vector3.LerpUnclamped(pos, desired + vel * lead, k);
            // a transient (crest, a lead that just changed) must not dip the lens into the snow
            float under = Ground(pos) + 0.8f;
            if (pos.y < under) pos.y = under;
            float ahead = orbiting ? 0 : f.lookAhead;
            var aim = riderPos + back * ahead;
            if (f.aimGround && !orbiting)
            {
                // over the head at the snow ahead, within AIM_DROP / AIM_RISE of the rider; on bumps, under the bumps
                var (ax, ay, _) = WorldFrame.ToPack(aim);
                double ga = target.GroundHeight(ax, ay) - (bw > 0.001f ? bw * target.BumpAt(ax, ay) : 0);
                float gy = double.IsNaN(ga) || double.IsInfinity(ga) ? riderPos.y : (float)(ga - WorldFrame.Origin.z);
                aim.y = Mathf.Clamp(gy, riderPos.y - ahead * AIM_DROP, riderPos.y + ahead * AIM_RISE) + f.lookUp;
            }
            else aim.y += orbiting ? 1.0f : f.lookUp;
            if (g > 0.001f) aim = Vector3.LerpUnclamped(aim, GlanceAim(r, back), g);
            float kl = 1 - Mathf.Exp(-dt * 8);
            aim += vel * (f.lead * LagTime(dt, kl));
            look = Vector3.LerpUnclamped(look, aim, kl);
            t.position = pos;
            var placed = pos;
            if (kick > 0.001f)
            {
                float s = kick * 0.25f;
                t.position += new Vector3(UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f) * s;
                placed = t.position;
                kick *= Mathf.Exp(-dt * 9);
            }
            t.LookAt(look);
            // FEAT-045: rumble from the snow and landings, in the camera's own frame
            var (rx, ry, rr) = Rumble(r, dt, cine ? 0.5f : 1, cine ? 0.5f : 1);
            t.Translate(rx, ry, 0, Space.Self);
            t.Rotate(0, 0, rr * 0.5f * Mathf.Rad2Deg, Space.Self);
            // the FOV opens with speed (about +15 deg at 25 m/s) and a little more in a tuck
            float fov = (cine ? baseFov - 22 : baseFov) + (speedFov ? Mathf.Min(22, (float)r.Speed * 0.6f) + (tuck ? 4 : 0) : 0);
            camera.fieldOfView += (fov - camera.fieldOfView) * Mathf.Min(1, dt * 4);
            Pose = new CameraPose
            {
                Aim = CameraAim.LookAtShaken, Position = placed.ToFloat3(), Target = look.ToFloat3(),
                ShakeX = rx, ShakeY = ry, ShakeRoll = rr * 0.5f * Mathf.Rad2Deg, Fov = camera.fieldOfView,
            };
        }

        /// <summary>
        /// BUG-057: where the chase cameras look while looking behind: GLANCE_AIM m back up the travel line, GLANCE_AIM_UP over
        /// the snow there, its pitch held so the rider stays in the lower part of the frame.
        /// </summary>
        Vector3 GlanceAim(Rider r, Vector3 back)
        {
            var rider = WorldFrame.ToUnity(r.X, r.Y, r.Z);
            var a = rider + back * GLANCE_AIM;
            var (px, py, _) = WorldFrame.ToPack(a);
            double ga = target.GroundHeight(px, py);
            float ay = (float)((double.IsNaN(ga) || double.IsInfinity(ga) ? r.Z : ga) - WorldFrame.Origin.z) + GLANCE_AIM_UP;
            float hd = Flat(a - pos), rd = Flat(rider - pos);
            if (hd == 0) hd = 1;
            if (rd == 0) rd = 1;
            float toRider = Mathf.Atan2(rider.y + 1 - pos.y, rd), half = camera.fieldOfView * Mathf.PI / 360;
            float p = Mathf.Clamp(Mathf.Atan2(ay - pos.y, hd), toRider + GLANCE_LOW * half, toRider + GLANCE_HIGH * half);
            return new Vector3(a.x, pos.y + Mathf.Tan(p) * hd, a.z);
        }

        /// <summary>move `want` toward the rider's head until the line to it clears the trunks, rocks and walls; true when it moved</summary>
        bool PullIn(Rider r, ref Vector3 want)
        {
            if (!(r.Collider is Sim.Collider c)) return false;
            var head = WorldFrame.ToUnity(r.X, r.Y, r.Z + 1.2);
            var (wx, wy, wz) = WorldFrame.ToPack(want);
            double hit = c.segmentHit(r.X, r.Y, r.Z + 1.2, wx, wy, wz, CAM_PAD);
            if (hit >= 1) return false;
            float len = (want - head).magnitude;
            if (len == 0) len = 1;
            float f = Mathf.Max(CAM_MIN / len, (float)hit); // stop where the line enters the padded trunk, never closer than CAM_MIN
            want = head + (want - head) * f;
            return true;
        }

        /// <summary>the drawn snow under a Unity point, as a Unity y (NaN where the pack has none)</summary>
        float Ground(Vector3 p)
        {
            var (x, y, _) = WorldFrame.ToPack(p);
            return (float)(target.GroundHeight(x, y) - WorldFrame.Origin.z);
        }

        static Vector3 HeadingDir(double heading) => new Vector3((float)Math.Sin(heading), 0, (float)Math.Cos(heading));

        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        /// <summary>FEAT-122: for p += (target - p) * kf each frame of dt, the time to lead a steady target by so p lands on it</summary>
        static float LagTime(float dt, float kf) => kf > 1e-6f ? dt * (1 - kf) / kf : 0;
    }
}
