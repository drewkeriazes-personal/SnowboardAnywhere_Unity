using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>the cameras that follow the rider: first person and the helmet cam, and the third-person framings</summary>
    public sealed partial class ChaseCamera
    {
        static readonly Framing Chase = new Framing
        {
            Dist = 4.5f, Height = 4.0f, Clear = 3.6f, LookAhead = 10, LookUp = 1.0f, AimGround = true, TuckDrop = 0.3f, Side = 0, Lead = 1,
        };
        /// <summary>
        /// Near the rider, above and looking down and forward a little steeper than far (about 25 degrees down on the flat),
        /// so the rider is big in frame with the snow round them and downhill in view. Sight 2.4 keeps the lens that far over
        /// the slope however steep, about 0.7 m over a standing rider's head, so the run ahead never hides behind them.
        /// </summary>
        public static readonly Framing Close = new Framing
        {
            Dist = 3.2f, Height = 2.8f, Clear = 1.6f, LookAhead = 2.5f, LookUp = 0.15f, TuckDrop = 0.25f, Side = 0, Lead = 1,
            Sight = 2.4f,
        };
        static readonly Framing Far = new Framing
        {
            Dist = 11, Height = 6.5f, Clear = 1.2f, LookAhead = 3, LookUp = 0.6f, TuckDrop = 0.4f, Side = 0, Lead = 1,
        };
        static readonly Framing Cine = new Framing
        {
            Dist = 11, Height = 1.3f, Clear = 1.2f, LookAhead = 0, LookUp = 1.0f, TuckDrop = 0.6f, Side = 5, Lead = 0,
        };

        /// <summary>
        /// First person: the eye at the posed head (or a fixed helmet height without one), looking along the velocity with a
        /// little lag, rolled into carves, the height steadied, the slope pitch eased, turned over with the rider in a flip;
        /// the helmet cam sits on top and back.
        /// <paramref name="onLift"/> (a lift, or free look held) lets the mouse look round. Look behind turns the head round
        /// and a little up.
        /// </summary>
        CameraPose UpdateFirstPerson(Rider r, float dt, bool tuck, bool onLift, float dx, float dy, Float3? eye, float fovNow)
        {
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            // velocity when moving, board heading when slow or airborne
            float hx = (float)Math.Sin(r.Heading), hy = (float)Math.Cos(r.Heading);
            float fx = hx, fy = hy;
            if (r.OnGround && spd > 3 && !onLift)
            {
                float b = UnityMath.Min(1, (float)(((double)spd - 3) / 6));
                fx = (float)((double)hx * (1 - (double)b) + (double)(float)r.Vx / spd * b);
                fy = (float)((double)hy * (1 - (double)b) + (double)(float)r.Vy / spd * b);
            }
            float fl = UnityMath.Sqrt((float)((double)fx * fx + (double)fy * fy));
            if (fl == 0) fl = 1;
            var aim = new Float3(fx / fl, 0, fy / fl);
            if (_pipeW > 0) aim = Float3.LerpUnclamped(aim, _pipeAim, _pipeW);
            if (_fpLook.SqrMagnitude == 0) _fpLook = aim;
            _fpLook = Float3.LerpUnclamped(_fpLook, aim, 1 - UnityMath.Exp(-dt * (onLift ? 3 : 9))).Normalized;
            if (onLift)
            {
                _lookYaw = UnityMath.Clamp((float)(_lookYaw + (double)dx * 0.003f), -2.1f, 2.1f);
                _lookPitch = UnityMath.Clamp((float)(_lookPitch - (double)dy * 0.003f), -1.0f, 1.0f);
            }
            else if (Glance)
            {
                // over the shoulder, a little up so the run above is in frame
                float k = UnityMath.Min(1, dt * 10);
                _lookYaw = (float)(_lookYaw + ((double)(UnityMath.PI * 0.95f) - _lookYaw) * k);
                _lookPitch = (float)(_lookPitch + ((double)FpGlanceUp - _lookPitch) * k);
            }
            else
            {
                _lookYaw *= UnityMath.Exp(-dt * 6);
                _lookPitch *= UnityMath.Exp(-dt * 6);
            }
            float crouch = (float)((tuck ? 0.45f : 0) + (double)(float)r.LandingShock * 0.5f + (double)(float)r.JumpCharge * 0.3f);
            _fpDip = (float)(_fpDip + ((double)crouch - _fpDip) * UnityMath.Min(1, dt * 8));
            // no stride bob on the board; a small one walking
            float bobAmp = r.OnGround && !onLift && r.IsOnFoot ? UnityMath.Min(0.03f, spd * 0.01f) : 0;
            // an alpha-beta filter on the rider's height follows a steady descent with no lag but not the ripples
            if (double.IsNaN(_fpZ) || Math.Abs(r.Z - _fpZ) > 3 || onLift) { _fpZ = r.Z; _fpZv = r.Vz; }
            else
            {
                double pz = _fpZ + _fpZv * dt, res = r.Z - pz;
                double al = 1 - Math.Exp(-(double)dt / FpSteady), be = al * al / (2 - al);
                _fpZ = pz + al * res;
                _fpZv += be * res / Math.Max(dt, 1e-4);
            }
            if (_pipeW > 0) _fpZ += (r.Z - _fpZ) * _pipeW; // up a wall the steadying would leave the head behind
            float steady = (float)(_fpZ - r.Z);
            _fpBob = (float)(_fpBob + (double)dt * (4 + (double)spd * 0.3f));
            float bob = UnityMath.Sin(_fpBob) * bobAmp;
            // the ground normal tilted toward world up, so the head stays upright-ish relative to the slope
            var n = new Float3((float)r.Normal[0] * 0.35f, 1, (float)r.Normal[1] * 0.35f).Normalized;
            FollowFlip(r, dt);
            // the offsets from the head turn over with it in a flip
            Float3 fwd = _fpLook, up = n;
            if (_fpFlip != 0) (fwd, up) = (TurnOver(_fpLook), TurnOver(n));
            Float3 p;
            if (eye.HasValue)
            {
                // the posed head already crouches, tucks and compresses; 0.12 m forward keeps the helmet behind the eye
                p = eye.Value + n * bob + fwd * 0.12f;
                p.Y += steady;
            }
            else
            {
                float h = (float)(1.6f - (double)_fpDip * 0.5f + bob + (onLift ? 0.2f : 0));
                p = WorldFrame.Point(r.X, r.Y, _fpZ) + n * h + _fpLook * 0.15f;
            }
            // the helmet cam: a GoPro on top of the helmet, a little back, wide and level
            bool helmet = Mode == CameraMode.helmet;
            if (helmet) p += up * 0.2f - fwd * 0.2f;
            float sh = FpShake * (helmet ? 2 : 1);
            var (rx, ry, rr) = Rumble(r, dt, sh * 1.1f, UnityMath.Min(1, FpShake * 3));
            float jx = rr * 0.5f;
            p += new Float3(_fpLook.Z, 0, -_fpLook.X) * rx; // along the view's right
            p.Y += ry;
            // roll into carves: a body lean that grows with speed, at most FpRollMax
            float rollT = r.OnGround && !onLift
                ? UnityMath.Clamp(
                    (float)(-(double)(float)r.EdgeAngle * FpRollK * UnityMath.Min(1, spd / FpRollFullSpeed)), -FpRollMax, FpRollMax)
                : 0;
            rollT = PipeOver(rollT, _pipeRoll);
            _fpRoll = (float)(_fpRoll + ((double)rollT - _fpRoll) * UnityMath.Min(1, dt * 6));
            // pitch: a quarter of the slope down it, eased over FpPitchTau
            float slopePitch = r.OnGround
                ? UnityMath.Atan2(-(float)(r.Vx * r.Normal[0] + r.Vy * r.Normal[1]), UnityMath.Max(0.3f, spd)) * 0.25f
                : 0;
            _fpPitch = (float)(_fpPitch + ((double)slopePitch - _fpPitch) * (1 - (double)UnityMath.Exp(-dt / FpPitchTau)));
            // turned round, the slope tilt flips, so looking back you look up the run
            double lookPitch = (double)_fpPitch - (tuck ? 0.06f : 0);
            if (_pipeW > 0) lookPitch += (_pipePitch - lookPitch) * _pipeW;
            float pch = UnityMath.Clamp(
                (float)(lookPitch * UnityMath.Cos(_lookYaw) + _lookPitch), -1.2f, 1.2f);
            // a flip turns the view about the heading's side axis, which in the air is the view's right; it is past the
            // clamp so the view goes all the way over, and reverses looking behind as the slope tilt does
            if (_fpFlip != 0) pch -= _fpFlip * UnityMath.Cos(_lookYaw);
            float yw = UnityMath.Atan2(_fpLook.X, _fpLook.Z) + _lookYaw;
            var euler = new Float3(-pch * UnityMath.Rad2Deg, yw * UnityMath.Rad2Deg, (float)(((double)_fpRoll + jx) * UnityMath.Rad2Deg));
            // keep the eye out of the snow
            float ground = Ground(p);
            if (p.Y < (double)ground + 0.6f) p = new Float3(p.X, ground + 0.6f, p.Z);
            // the helmet cam is a fixed wide lens; first person opens with speed
            float fov = helmet
                ? BaseFov + 40
                : (float)((double)BaseFov + 30 + (SpeedFov ? (double)UnityMath.Min(14, (float)r.Speed * 0.4f) + (tuck ? 3 : 0) : 0)
                    - (double)(float)r.LandingShock * 6);
            fovNow = (float)(fovNow + ((double)fov - fovNow) * UnityMath.Min(1, dt * 5));
            return new CameraPose { Aim = CameraAim.Euler, Position = p, Euler = euler, Fov = fovNow };
        }

        /// <summary>
        /// The view's flip: in the air it is the rider's, with no lag, because the eye is on the posed head and the body
        /// turns over rigidly (RiderSnow.AirFlip). On the snow, on foot or on a lift it eases to upright from the nearest
        /// whole turn, so a landed flip (whose Flip the landing zeroes) settles without unwinding.
        /// </summary>
        void FollowFlip(Rider r, float dt)
        {
            if (!r.OnGround && !r.IsOnFoot && !_subject.OnLift)
            {
                _fpFlip = (float)r.Flip;
                return;
            }
            if (_fpFlip == 0) return;
            _fpFlip = (float)RiderMath.Wrap(_fpFlip) * UnityMath.Exp(-dt * FpFlipSettle);
            if (Math.Abs(_fpFlip) < 1e-4f) _fpFlip = 0;
        }

        /// <summary>
        /// <paramref name="v"/> turned with the view's flip about the view's right: a front flip (+) tips forward down and up
        /// forward. The view's forward is level, so its right is level too.
        /// </summary>
        Float3 TurnOver(Float3 v)
        {
            float c = UnityMath.Cos(_fpFlip), s = UnityMath.Sin(_fpFlip);
            var f = _fpLook;
            float along = v.X * f.X + v.Z * f.Z, rise = v.Y;
            var side = v - f * along - Float3.Up * rise;
            return side + (f * c - Float3.Up * s) * along + (Float3.Up * c + f * s) * rise;
        }

        /// <summary>the chase cameras' orbit (radians) while free look is held, eased back after; look behind swings it round</summary>
        void FreeLook(bool held, float dt, float dx, float dy, bool glance)
        {
            _glanceW = glance
                ? (float)(_glanceW + (1 - (double)_glanceW) * (1 - (double)UnityMath.Exp(-dt * 10)))
                : _glanceW * UnityMath.Exp(-dt * 5);
            if (glance)
            {
                float k = 1 - UnityMath.Exp(-dt * 10);
                float to = _orbitYaw < 0 ? -UnityMath.PI : UnityMath.PI;
                // low on the downhill side
                _orbitYaw = (float)(_orbitYaw + ((double)to - _orbitYaw) * k);
                _orbitPitch = (float)(_orbitPitch + ((double)GlancePitch - _orbitPitch) * k);
            }
            else if (held)
            {
                _orbitYaw = (float)(_orbitYaw + (double)dx * 0.004f);
                _orbitPitch = UnityMath.Clamp((float)(_orbitPitch + (double)dy * 0.003f), -0.35f, 1.2f);
            }
            else
            {
                float k = UnityMath.Exp(-dt * 5);
                _orbitYaw = UnityMath.Atan2(UnityMath.Sin(_orbitYaw), UnityMath.Cos(_orbitYaw)) * k;
                _orbitPitch *= k;
            }
        }

        /// <summary>the third-person cameras (chase, close, far, cine), or behind the seat on an airborne lift</summary>
        CameraPose UpdateThirdPerson(Rider r, float dt, bool tuck, bool onLift, float fovNow)
        {
            bool orbiting = Math.Abs(_orbitYaw) > 0.02f || Math.Abs(_orbitPitch) > 0.02f;
            float orbitDeg = _orbitYaw * UnityMath.Rad2Deg;
            float cp = UnityMath.Cos(_orbitPitch), sp = UnityMath.Sin(_orbitPitch);
            if (onLift) return UpdateLift(r, dt, orbiting, orbitDeg, cp, sp, fovNow);
            bool cine = Mode == CameraMode.cine;
            var f = Mode == CameraMode.close ? CloseView : Mode == CameraMode.far ? Far : cine ? Cine : Chase;
            float spd = (float)Geom2D.Length(r.Vx, r.Vy);
            float dist = f.Dist, height = f.Height;
            if (Mode == CameraMode.chase)
            {
                // relaxes back a little when slow or stopped
                float b = (float)Geom2D.SmoothStep(spd, ChaseBlendLo, ChaseBlendHi);
                dist = (float)(SlowDist + ((double)f.Dist - SlowDist) * b);
                height = (float)(SlowHeight + ((double)f.Height - SlowHeight) * b);
            }
            float g = _glanceW, rail = GrindW;
            // on a mogul field follow the smoothed ground and ease the heading
            bool ab = _subject.Absorb(r.X, r.Y, out double abZ, out double abVz, out double abW);
            float bw = ab ? (float)abW : 0;
            if (spd > 2.5f && !r.IsOnFoot)
            {
                var v = new Float3((float)r.Vx / spd, 0, (float)r.Vy / spd);
                _fwd = bw > 0.001f
                    ? Float3.LerpUnclamped(_fwd, v, 1 - UnityMath.Exp((float)(-(double)dt * (BumpYawRate + (1 - (double)bw) * 30))))
                        .Normalized
                    : v;
            }
            // on foot: behind where you face
            else _fwd = Float3.LerpUnclamped(_fwd, HeadingDir(r.Heading), UnityMath.Min(1, dt * 2)).Normalized;
            var riderPos = WorldFrame.Point(r.X, r.Y, ab ? abZ : r.Z);
            float fall = FallAhead(r, bw);
            _fall = float.IsNaN(_fall) ? fall : (float)(_fall + ((double)fall - _fall) * (1 - (double)UnityMath.Exp(-dt / SightTau)));
            if (f.Sight > 0 && _pipeW < 1)
            {
                // swung up over the rider on a slope so the run ahead stays over their head; looking behind lets it go
                var (sb, sh) = Framing.SeeOver(dist, height, _fall, f.Sight);
                dist = (float)(dist + ((double)sb - dist) * (1 - (double)g) * (1 - (double)_pipeW));
                height = (float)(height + ((double)sh - height) * (1 - (double)g) * (1 - (double)_pipeW));
            }
            if (rail > 0) f = OntoRail(r, f, rail, ref dist, ref height);
            // looking behind, come down near the rider's height
            float low = Mode == CameraMode.close ? CloseGlanceHeight : GlanceHeight;
            height = (float)(height + ((double)UnityMath.Min(height, low) - height) * g);
            // free look: swing the camera around the rider (yaw) and up over them (pitch)
            var back = _subject.TurnAboutUp(orbitDeg, PipeForward(_fwd));
            _desired = riderPos - back * (dist * cp) + Float3.Up * (float)((double)height - (tuck ? f.TuckDrop : 0) + (double)dist * sp);
            if (f.Side != 0) _desired += new Float3(back.Z, 0, -back.X) * f.Side;
            _desired = PipeKeepInside(_desired);
            // keep the camera above the snow
            float ground = Ground(_desired), clear = PipeOver(f.Clear, PipeClear);
            if (_desired.Y < (double)ground + clear) _desired.Y = ground + clear;
            // the FOV opens with speed (about +15 deg at 25 m/s) and a little more in a tuck
            float fov = (float)((cine ? BaseFov - 22 * (1 - (double)rail) : BaseFov)
                + (SpeedFov ? (double)UnityMath.Min(22, (float)r.Speed * 0.6f) + (tuck ? 4 : 0) : 0));
            var aim = AimAhead(f, riderPos, back, orbiting, bw);
            float room = RoomW(orbiting);
            var stand = room > 0 ? StandBack(_desired, riderPos, back, aim, fov) * room : Float3.Zero;
            _desired += stand;
            // a trunk, rock or wall between the rider and the camera pulls the camera in front of it, quickly
            bool blocked = PullIn(r, dt, ref _desired);
            float follow = GrindOver(PipeOver(cine ? 1.6f : r.OnGround ? 5 : 3, 5), GrindFollow);
            float k = 1 - UnityMath.Exp(-dt * (blocked ? 20 : orbiting ? 12 : follow));
            // lead the target by the steady-state lag so the camera holds its distance at speed
            float vz = r.OnGround ? (float)(ab ? abVz : r.Vz) : 0;
            vz = GrindOver(PipeOver(vz, (float)r.Vz), (float)r.Vz);
            float lead = f.Lead * LagTime(dt, k);
            var vel = new Float3((float)r.Vx, vz, (float)r.Vy) * _ran;
            _pos = Float3.LerpUnclamped(_pos, _desired + vel * lead, k);
            // a transient (crest, a lead that just changed) must not dip the lens into the snow
            float under = Ground(_pos) + 0.8f;
            if (_pos.Y < under) _pos.Y = under;
            if (room > 0) aim = LookLower(aim + stand, riderPos, back, fov, room);
            if (_pipeW > 0 && !orbiting) aim = Float3.LerpUnclamped(aim, PipeAim(r, riderPos, back), _pipeW);
            if (rail > 0 && !orbiting) aim = Float3.LerpUnclamped(aim, RailAhead(r, riderPos, back), rail);
            if (g > 0.001f) aim = Float3.LerpUnclamped(aim, GlanceAim(r, back, fovNow), g);
            float kl = 1 - UnityMath.Exp(-dt * 8);
            aim += vel * (f.Lead * LagTime(dt, kl));
            _look = Float3.LerpUnclamped(_look, aim, kl);
            var placed = _pos;
            if (Kick > 0.001f)
            {
                float s = Kick * 0.25f;
                placed += new Float3(_random() - 0.5f, _random() - 0.5f, _random() - 0.5f) * s;
                Kick *= UnityMath.Exp(-dt * 9);
            }
            // the rumble from the snow and landings, in the camera's own frame
            var (rx, ry, rr) = Rumble(r, dt, cine ? 0.5f : 1, cine ? 0.5f : 1);
            fovNow = (float)(fovNow + ((double)fov - fovNow) * UnityMath.Min(1, dt * 4));
            return new CameraPose
            {
                Aim = CameraAim.LookAtShaken, Position = placed, Target = _look,
                ShakeX = rx, ShakeY = ry, ShakeRoll = (float)((double)rr * 0.5f * UnityMath.Rad2Deg), Fov = fovNow,
            };
        }

        /// <summary>where a framing looks: ahead of the rider, or over him in free look</summary>
        Float3 AimAhead(in Framing f, Float3 riderPos, Float3 back, bool orbiting, float bw)
        {
            float ahead = orbiting ? 0 : f.LookAhead;
            var aim = riderPos + back * ahead;
            if (f.AimGround && !orbiting)
            {
                // over the head at the snow ahead, within AimDrop / AimRise of the rider; on bumps, under the bumps
                var (ax, ay, _) = WorldFrame.ToPack(aim);
                double ga = SnowUnderBumps(ax, ay, bw);
                float gy = double.IsNaN(ga) || double.IsInfinity(ga) ? riderPos.Y : (float)(ga - WorldFrame.Origin.z);
                aim.Y = UnityMath.Clamp(
                    gy, (float)(riderPos.Y - (double)ahead * AimDrop), (float)(riderPos.Y + (double)ahead * AimRise)) + f.LookUp;
            }
            else aim.Y += orbiting ? 1.0f : f.LookUp;
            return aim;
        }

        /// <summary>on an airborne lift: behind and a little above the seat, looking up the line</summary>
        CameraPose UpdateLift(Rider r, float dt, bool orbiting, float orbitDeg, float cp, float sp, float fovNow)
        {
            float ls = (float)Geom2D.Length(r.Vx, r.Vy);
            if (ls == 0) ls = 1;
            _fwd = new Float3((float)r.Vx / ls, 0, (float)r.Vy / ls);
            var seat = WorldFrame.Point(r.X, r.Y, r.Z);
            var lb = _subject.TurnAboutUp(orbitDeg, _fwd);
            _desired = seat - lb * (6.5f * cp) + Float3.Up * (float)(2.2f + 6.5 * sp);
            float lg = Ground(_desired);
            if (_desired.Y < (double)lg + 1.5f) _desired.Y = lg + 1.5f;
            _pos = Float3.LerpUnclamped(_pos, _desired, 1 - UnityMath.Exp(-dt * (orbiting ? 12 : 4)));
            _look = Float3.LerpUnclamped(
                _look, seat + lb * (orbiting ? 0 : 6) + Float3.Up * 0.5f, 1 - UnityMath.Exp(-dt * (orbiting ? 12 : 6)));
            fovNow = (float)(fovNow + ((double)BaseFov - fovNow) * UnityMath.Min(1, dt * 4));
            return new CameraPose { Aim = CameraAim.LookAt, Position = _pos, Target = _look, Fov = fovNow };
        }

        /// <summary>
        /// Where the chase cameras look while looking behind: GlanceAimBack m back up the travel line, GlanceAimUp over the
        /// snow there, its pitch held so the rider stays in the lower part of the frame.
        /// </summary>
        Float3 GlanceAim(Rider r, Float3 back, float fovNow)
        {
            var rider = WorldFrame.Point(r.X, r.Y, r.Z);
            var a = rider + back * GlanceAimBack;
            var (px, py, _) = WorldFrame.ToPack(a);
            double ga = _subject.GroundHeight(px, py);
            float ay = (float)((double.IsNaN(ga) || double.IsInfinity(ga) ? r.Z : ga) - WorldFrame.Origin.z) + GlanceAimUp;
            float hd = Flat(a - _pos), rd = Flat(rider - _pos);
            if (hd == 0) hd = 1;
            if (rd == 0) rd = 1;
            float toRider = UnityMath.Atan2((float)((double)rider.Y + 1 - _pos.Y), rd), half = (float)((double)fovNow * UnityMath.PI / 360);
            float p = UnityMath.Clamp(UnityMath.Atan2(ay - _pos.Y, hd),
                (float)(toRider + (double)GlanceLow * half), (float)(toRider + (double)GlanceHigh * half));
            return new Float3(a.X, (float)(_pos.Y + (double)UnityMath.Tan(p) * hd), a.Z);
        }

        /// <summary>the snow at pack (x, y), under the mogul bumps by <paramref name="bw"/> (their weight there)</summary>
        double SnowUnderBumps(double x, double y, float bw) =>
            _subject.GroundHeight(x, y) - (bw > 0.001f ? bw * _subject.BumpAt(x, y) : 0);

        /// <summary>how far the snow falls per metre over the SightAhead m ahead of the rider, 0..SightFall (0 uphill or unknown)</summary>
        float FallAhead(Rider r, float bw)
        {
            double ax = r.X + (double)_fwd.X * SightAhead, ay = r.Y + (double)_fwd.Z * SightAhead;
            double fall = (SnowUnderBumps(r.X, r.Y, bw) - SnowUnderBumps(ax, ay, bw)) / SightAhead;
            return double.IsNaN(fall) ? 0 : (float)Math.Max(0, Math.Min(SightFall, fall));
        }

        /// <summary>
        /// Move <paramref name="want"/> toward the rider's head until the line to it clears the trunks, rocks and walls, at
        /// once, and let it back out only once the line has stayed clear PullHold s, at PullRelease; true while pulled in.
        /// </summary>
        bool PullIn(Rider r, float dt, ref Float3 want)
        {
            if (!(r.Collider is Collider c)) return false;
            var head = WorldFrame.Point(r.X, r.Y, r.Z + 1.2);
            var (wx, wy, wz) = WorldFrame.ToPack(want);
            double hit = c.segmentHit(r.X, r.Y, r.Z + 1.2, wx, wy, wz, CamPad);
            float len = (want - head).Magnitude;
            if (len == 0) len = 1;
            // where the line enters the padded trunk, never closer than CamMin
            float f = hit >= 1 ? 1 : UnityMath.Max(CamMin / len, (float)hit);
            _pullClear = f < 1 ? 0 : _pullClear + dt;
            if (f < _pull) _pull = f;
            else if (_pullClear >= PullHold)
                _pull = (float)(_pull + (1 - (double)_pull) * (1 - (double)UnityMath.Exp(-dt * PullRelease)));
            if (_pull > 0.999f) _pull = 1;
            if (_pull >= 1) return false;
            want = head + (want - head) * _pull;
            return true;
        }
    }
}
