using System;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>FEAT-067: what the gait reads from the rider each frame (TS world/Gait.ts GaitInput), pack coordinates</summary>
    public sealed class GaitInput
    {
        public double x, y, z, heading, vx, vy;
        public bool onGround;
        /// <summary>slipping down the snow: both feet stay down and skid with the body (no steps, no prints)</summary>
        public bool sliding;
        /// <summary>boot sink (m)</summary>
        public double sink;
        /// <summary>FEAT-152: the share of the sink the sole sits down by (0.6; all of it in deep powder)</summary>
        public double soleShare = 0.6;
        /// <summary>smear for prints laid this frame (m, pack x/y): downhill when slipping or climbing steep snow</summary>
        public double smearX, smearY;
    }

    /// <summary>one foot coming down: sole centre (pack x, y), the boot's yaw (heading convention), and the print's kick and smear</summary>
    public struct Plant { public int side; public double x, y, yaw, speed, kick, smearX, smearY; }

    /// <summary>
    /// FEAT-067 (U-51): the procedural walk and run cycle of the on-foot rider, TS game/src/world/Gait.ts line for line, in
    /// pack coordinates (x east, y north, z up). Each foot is planted (fixed while the body moves over it) or swinging along
    /// an arc to a landing spot predicted from the body's velocity. A phase clock sets the cadence from speed: the stride
    /// lengthens and the stance share (duty) shrinks as you go faster, so a sprint has a flight phase. Standing still, a foot
    /// that ends up too far from where it should be takes a short adjusting step. Every landing calls <see cref="onPlant"/>
    /// with the sole centre and heading: that is where the bootprint goes. The rider view (U-61) pins the feet to <see cref="feet"/>.
    /// </summary>
    public sealed class Gait
    {
        public sealed class Foot
        {
            /// <summary>sole centre (pack) and the boot's yaw (heading convention), pitch (+ toe up)</summary>
            public double x, y, z, yaw, pitch;
            public bool planted = true;
            /// <summary>seconds since it was planted</summary>
            public double t;
            /// <summary>swing progress 0..1, rate per second, start pose, and whether it is an adjusting step</summary>
            public double s, rate, sx, sy, sz, syaw;
            public bool adjust;
        }

        /// <summary>half the distance between the feet across the body (m)</summary>
        public const double HalfStance = 0.11;
        const double ToeOut = 0.07, AdjustTime = 0.3;

        public readonly Foot[] feet = { new Foot(), new Foot() };
        /// <summary>cycle phase 0..1: the left foot lands at 0, the right at 0.5</summary>
        public double phase;
        /// <summary>smoothed horizontal speed (m/s)</summary>
        public double speed;
        /// <summary>stance share of the cycle at the current speed</summary>
        public double duty = 0.64;
        public Action<Plant> onPlant;
        bool airborne, wasMoving;
        double restX, restY, restYaw;
        readonly Func<double, double, double> ground;

        /// <param name="ground">the snow height (pack metres) at a pack point</param>
        public Gait(Func<double, double, double> ground) => this.ground = ground;

        static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>where foot i stands when still: beside the body, toes out a little</summary>
        void RestPose(int i, GaitInput g)
        {
            int side = i == 0 ? -1 : 1;
            double rx = Math.Cos(g.heading), ry = -Math.Sin(g.heading);
            restX = g.x + rx * side * HalfStance; restY = g.y + ry * side * HalfStance;
            restYaw = g.heading + side * ToeOut;
        }

        double SoleZ(double x, double y, GaitInput g) => ground(x, y) - g.sink * g.soleShare;

        /// <summary>both feet planted beside the body (start, teleport, the end of a transition)</summary>
        public void Reset(GaitInput g)
        {
            for (int i = 0; i < 2; i++)
            {
                var f = feet[i];
                RestPose(i, g);
                f.x = restX; f.y = restY; f.z = SoleZ(restX, restY, g); f.yaw = restYaw; f.pitch = 0;
                f.planted = true; f.t = 0; f.s = 0; f.adjust = false;
            }
            airborne = false; wasMoving = false; speed = 0;
        }

        void PlantFoot(int i, GaitInput g)
        {
            var f = feet[i];
            f.planted = true; f.t = 0; f.s = 0; f.pitch = 0; f.adjust = false;
            double kick = Math.Max(0, Math.Min(1, (speed - 2.6) / 1.0));
            onPlant?.Invoke(new Plant { side = i, x = f.x, y = f.y, yaw = f.yaw, speed = speed, kick = kick, smearX = g.smearX, smearY = g.smearY });
        }

        void Lift(int i, double rate, bool adjust)
        {
            var f = feet[i];
            f.planted = false; f.s = 0; f.rate = rate; f.adjust = adjust;
            f.sx = f.x; f.sy = f.y; f.sz = f.z; f.syaw = f.yaw;
        }

        public void Update(double dt, GaitInput g)
        {
            double spd = Math.Sqrt(g.vx * g.vx + g.vy * g.vy);
            speed += (spd - speed) * Math.Min(1, dt * 8);
            // in the air: feet tucked under the body; both land together
            if (!g.onGround)
            {
                airborne = true;
                for (int i = 0; i < 2; i++)
                {
                    var f = feet[i];
                    RestPose(i, g);
                    f.x = restX; f.y = restY; f.z = g.z + 0.08; f.yaw = restYaw; f.pitch = 0; f.planted = false; f.s = 0;
                }
                return;
            }
            if (airborne)
            {
                airborne = false;
                for (int i = 0; i < 2; i++)
                {
                    var f = feet[i];
                    RestPose(i, g);
                    f.x = restX; f.y = restY; f.z = SoleZ(restX, restY, g); f.yaw = restYaw;
                    PlantFoot(i, g);
                }
                return;
            }
            if (g.sliding)
            {
                for (int i = 0; i < 2; i++)
                {
                    var f = feet[i];
                    RestPose(i, g);
                    f.x = restX; f.y = restY; f.z = SoleZ(restX, restY, g); f.yaw = restYaw; f.pitch = 0;
                    f.planted = true; f.t = 0; f.s = 0; f.adjust = false;
                }
                wasMoving = false;
                return;
            }
            bool moving = spd > 0.15;
            double v = Math.Min(spd, 5);
            double step = 0.35 + 0.25 * v;
            double d = duty = Math.Max(0.36, Math.Min(0.66, 0.64 - 0.08 * (v - 1.4)));
            double freq = Math.Max(0.4, v / (2 * step)); // cycles per second
            if (moving)
            {
                // setting off: the foot furthest behind goes first
                if (!wasMoving)
                {
                    double Back(int i) => (feet[i].x - g.x) * g.vx + (feet[i].y - g.y) * g.vy;
                    phase = Back(0) <= Back(1) ? d : (d + 0.5) % 1;
                }
                else phase = (phase + freq * dt) % 1;
            }
            wasMoving = moving;
            for (int i = 0; i < 2; i++)
            {
                Foot f = feet[i], other = feet[1 - i];
                if (f.planted)
                {
                    f.t += dt;
                    if (moving)
                    {
                        // lift off once this foot's phase is past the end of its stance, after at least half a stance on the snow
                        double q = (phase - i * 0.5 + 1) % 1;
                        bool due = q >= d && f.t >= 0.5 * d / freq;
                        // left behind (a slip, a hitch, a sudden sprint): step now
                        bool behind = Hyp(f.x - g.x, f.y - g.y) > 0.8;
                        if ((due || behind) && (d < 0.5 || other.planted || behind)) Lift(i, freq / (1 - d), false);
                    }
                    else if (other.planted)
                    {
                        RestPose(i, g);
                        double err = Hyp(f.x - restX, f.y - restY), yawErr = Math.Abs(Wrap(f.yaw - restYaw));
                        RestPose(1 - i, g);
                        double errO = Hyp(other.x - restX, other.y - restY) + Math.Abs(Wrap(other.yaw - restYaw)) * 0.3;
                        if ((err > 0.16 || yawErr > 0.45) && err + yawErr * 0.3 >= errO) Lift(i, 1 / AdjustTime, true);
                    }
                    continue;
                }
                // swinging
                if (!moving || f.adjust) f.rate = Math.Max(f.rate, 1 / AdjustTime);
                else f.rate = freq / (1 - d);
                f.s = Math.Min(1, f.s + f.rate * dt);
                RestPose(i, g);
                double tx = restX, ty = restY, tyaw = restYaw;
                if (moving && !f.adjust)
                {
                    // land where the body will be when the foot comes down, plus the half stance it then rolls over
                    double lead = (1 - f.s) / f.rate + d / (2 * freq);
                    double dx = g.vx * lead, dy = g.vy * lead, dl = Hyp(dx, dy);
                    if (dl > 0.95) { dx *= 0.95 / dl; dy *= 0.95 / dl; }
                    tx += dx; ty += dy;
                }
                double tz = SoleZ(tx, ty, g);
                double e = f.s * f.s * (3 - 2 * f.s);
                f.x = f.sx + (tx - f.sx) * e; f.y = f.sy + (ty - f.sy) * e;
                double bas = Math.Max(f.sz + (tz - f.sz) * f.s, SoleZ(f.x, f.y, g));
                double lift = (f.adjust ? 0.05 : Math.Min(0.22, 0.06 + 0.035 * v)) + g.sink * 0.8; // step up out of deep snow
                f.z = bas + lift * Math.Sin(Math.PI * f.s);
                f.yaw = f.syaw + Wrap(tyaw - f.syaw) * e;
                f.pitch = f.adjust ? 0 : -0.35 * Math.Sin(2 * Math.PI * f.s) * Math.Min(1, v / 1.4);
                if (f.s >= 1) { f.x = tx; f.y = ty; f.z = tz; f.yaw = tyaw; PlantFoot(i, g); }
            }
        }

        static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);
    }
}
