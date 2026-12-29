using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-288: crashing and the crash slide (sim/rider/Crash.ts)</summary>
    public static class Crash
    {
        static readonly double[] N2 = new double[3];

        /// <summary>Start a crash: down for at least `minTime` s, the speed cut once by `loss`. A new crash raises Fell.</summary>
        public static void StartCrash(Rider r, double minTime, double loss = CrashLoss, FallReason why = FallReason.Crash)
        {
            if (r.Crashed <= 0)
            {
                r.CrashT = 0; r.CrashAir = false;
                r.Vx *= 1 - loss; r.Vy *= 1 - loss;
                r.Speed = Geom2D.Length(r.Vx, r.Vy);
                r.RaiseFell(why);
                if (r.Grinding) r.OnGround = false; // the rail held him up, not the snow
            }
            r.Crashed = Math.Max(r.Crashed, minTime);
        }

        /// <summary>body-on-snow friction now: tumbling, then sliding, by the snow here and the fall line setting</summary>
        public static double CrashMu(Rider r)
        {
            var s = r.Snow;
            double w = s.groomed + s.powder + s.chop + s.ice + s.slush + s.rock;
            double snow = w > 0 ? (s.groomed * CrashMuGroomed + s.powder * CrashMuPowder + s.chop * CrashMuChop
                + s.ice * CrashMuIce + s.slush * CrashMuSlush + s.rock * CrashMuRock) / w : 1;
            double tumble = Math.Min(1, Math.Max(0, 1 - (r.CrashT - CrashTumbleT) / CrashTumbleEase));
            double assist = 1 + CrashAssistMu * (1 - Math.Min(1, Math.Max(0, r.FallLine)));
            return (CrashMuSlide + (CrashMuTumble - CrashMuSlide) * tumble) * snow * assist;
        }

        /// <summary>how hard the snow and the air slow a sliding body (m/s^2), `weight` g of it pressing on the snow</summary>
        internal static double Slowing(Rider r, double weight, double spd)
        {
            double mu = r.CrashMu = CrashMu(r);
            double arrest = r.CrashT > CrashArrestT ? CrashArrest * Math.Min(1, r.CrashT - CrashArrestT) : 0;
            return mu * G * weight + CrashDrag * spd * spd + arrest;
        }

        /// <summary>
        /// A body come down out of the air: the snow has it, and the air's turns and clock are over, so getting up is neither a
        /// landing nor, half way round a flip, another crash.
        /// </summary>
        static void Down(Rider r)
        {
            r.OnGround = true; r.AirTime = 0;
            r.Spin = 0; r.SpinCharge = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
            r.OffKicker = r.PoppedKicker = false;
            r.EndLatePop();
        }

        /// <summary>
        /// One crashed step. Along the snow the body slides (gravity down the fall line, Coulomb friction, a little drag);
        /// off a drop it falls and lands again; trunks, rocks and walls still stop it. The crash ends once the minimum
        /// time is up and the body is down to CrashUpSpeed on the snow, or at CrashMax.
        /// </summary>
        public static void CrashStep(Rider r, double dt, double[] n)
        {
            bool first = r.CrashT == 0;
            r.CrashT += dt;
            r.Crashed -= dt;
            r.HardCarve = r.HardDrive = r.CarveShort = r.Washout = 0;
            bool pipe = PipeSlide.Step(r, dt, first);
            // hit off the snow, he falls from there; by his state, not his height: a reset stands him over the snow he is on
            if (!pipe && first && !r.OnGround) r.CrashAir = true;
            if (!pipe && r.CrashAir)
            {
                r.Vz -= G * dt;
                double was = r.Z;
                r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += r.Vz * dt;
                double g = Collision.AirGround(r, was);
                if (r.Z <= g)
                {
                    // landed: the snow takes the speed into it, and a share of the slide with it
                    var n2 = r.Pack.groundNormal(r.X, r.Y, N2, r.Z);
                    double vn = r.Vx * n2[0] + r.Vy * n2[1] + r.Vz * n2[2];
                    if (vn < 0) { r.Vx -= vn * n2[0]; r.Vy -= vn * n2[1]; }
                    double keep = Math.Max(0, 1 - CrashLandDrag * Math.Max(0, -vn));
                    r.Vx *= keep; r.Vy *= keep;
                    r.Z = g; r.CrashAir = false;
                    r.Vz = -(r.Vx * n2[0] + r.Vy * n2[1]) / Math.Max(0.2, n2[2]);
                }
            }
            else if (!pipe)
            {
                double gx = G * n[2] * n[0], gy = G * n[2] * n[1];
                double vx = r.Vx + gx * dt, vy = r.Vy + gy * dt;
                double spd = Geom2D.Length(vx, vy);
                double dec = Slowing(r, n[2], spd) * dt;
                double k = spd > 1e-6 ? Math.Max(0, spd - dec) / spd : 0;
                vx *= k; vy *= k;
                r.Vx = vx; r.Vy = vy;
                r.X += vx * dt; r.Y += vy * dt;
                // follow the snow, or leave it where it drops away faster than the body falls
                double g2 = Collision.GroundAt(r, r.X, r.Y, r.Z);
                var n2 = r.Pack.groundNormal(r.X, r.Y, N2, r.Z);
                double vzSurf = -(vx * n2[0] + vy * n2[1]) / Math.Max(0.2, n2[2]);
                double ballistic = r.Vz - G * dt;
                bool rollover = ballistic > vzSurf + TakeoffLift && spd > CrashRolloverSpeed;
                bool drop = g2 < r.Z + ballistic * dt - CrashDrop;
                // not on the first step: the crash has cut his speed over the map and not his climb, which reads as a rollover
                if (!first && (rollover || drop))
                {
                    r.CrashAir = true;
                    r.Vz = ballistic;
                    r.Z = Math.Max(r.Z + r.Vz * dt, g2 + 0.02);
                }
                else { r.Z = g2; r.Vz = vzSurf; }
            }
            if (!r.CrashAir && !r.OnGround) Down(r);
            // trunks, rocks, walls and people: push out and take the speed into them
            if (r.Collider != null)
            {
                var hit = r.Collider.resolve(r.X, r.Y, r.Z, BodyR,
                    r.CrashAir && r.JumpMode == JumpMode.Real ? Aloft.Falling : Aloft.No);
                if (hit != null)
                {
                    r.X = hit.x; r.Y = hit.y;
                    double vn = r.Vx * hit.nx + r.Vy * hit.ny;
                    if (vn < 0)
                    {
                        double sp = Geom2D.Length(r.Vx, r.Vy), spd = sp > 0 ? sp : 1;
                        double headOn = -vn / spd;
                        r.Vx -= vn * hit.nx; r.Vy -= vn * hit.ny;
                        r.Vx *= 1 - CrashHitLoss * headOn; r.Vy *= 1 - CrashHitLoss * headOn;
                        if (-vn > CrashWallSpeed) { r.LastHit = "wall"; r.HitSpeed = Math.Max(r.HitSpeed, -vn); }
                    }
                }
            }
            r.Speed = pipe ? Geom2D.Length(r.Vx, r.Vy, r.Vz) : Geom2D.Length(r.Vx, r.Vy);
            r.SquareBoard();
            bool capped = r.CrashT >= CrashMax;
            if (r.Crashed > 0) return;
            if ((r.Speed < CrashUpSpeed && !r.CrashAir) || (capped && !r.CrashAir))
            {
                if (capped) { r.Vx = r.Vy = 0; r.Speed = 0; }
                r.Crashed = 0; r.CrashFall = 0; r.CrashSide = 0;
            }
            else r.Crashed = 1e-3; // still sliding (or falling): stay down
        }
    }
}
