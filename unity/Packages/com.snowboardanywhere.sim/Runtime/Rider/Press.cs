using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-140 press balance (sim/rider/Press.ts)</summary>
    public static class Press
    {
        /// <summary>
        /// Balance a held nose or tail press. The needle drifts toward one end, faster the longer the press is held, the
        /// faster the rider goes and the bumpier the snow, with a random push now and then; off centre it runs away on
        /// its own. input.balance pushes it back. Off the loaded end the board catches; off the other end it drops flat.
        /// </summary>
        public static void PressStep(Rider r, double dt, Input input)
        {
            bool live = r.PressMode != PressMode.Off && r.Discipline == Discipline.Board && r.OnGround && !r.Unstrapped && r.Crashed <= 0;
            double L = r.Lean;
            if (!r.Pressing)
            {
                // a press starts once the lean passes half way; started on a held jump it is a load (JumpHold)
                if (!live || Math.Abs(L) <= 0.5 || Geom2D.Sign(r.LeanTarget) != Geom2D.Sign(L)) return;
                r.Pressing = true; r.PressDir = Geom2D.Sign(L); r.PressBalance = 0; r.PressT = 0; r.PressDist = 0;
                r.Loading = input.JumpHeld && !r.JumpCancelled; r.LoadArmed = false;
                r.PressFrom = r.Steps - r.LandStep < PbLandWindow / Step ? r.LandTrick : "";
                r.PbDrift = (r.Rng.next() + r.Steps * 0.618034) % 1 < 0.5 ? -1 : 1;
                r.PbPushT = PbGap(r); r.PbPushLeft = 0;
                r.PbNoise = r.PbNoiseTo = 0; r.PbNoiseT = 0; r.PbBump = 0; r.PbVz = r.Vz; r.PbCorr = r.LeanRate = 0;
                return;
            }
            if (r.Crashed > 0) { EndPress(r, null); return; } // crashed into something else
            if (!r.OnGround && r.AirTime < PbAir && r.Crashed <= 0) return; // a short hop: the press rides through it
            if (!live || Math.Abs(L) < 0.5 || Geom2D.Sign(L) != r.PressDir) { EndPress(r, PressEnd.Clean); return; }
            if (Grind.OneMeter(r)) { Grind.HoldPress(r, dt); return; } // the grind's balance is the press's too
            var (e, u) = PbLevel(r.PressMode == PressMode.Off ? PressMode.On : r.PressMode);
            if (r.Loading) e *= r.HoldTune.Drift;
            // a load's W / S picked its end: they balance it only once that key is let go (a pad's stick back inside half)
            // loaded with R1 or L1 the stick was never the load, so it balances from the start
            if (r.Loading && (Geom2D.Sign(input.Lean) != r.PressDir || Swing.On(r) && input.PressButton != 0)) r.LoadArmed = true;
            double ask = r.Loading && !r.LoadArmed ? 0 : input.Balance;
            double spd = r.Speed;
            r.PressT += dt; r.PressDist += spd * dt;
            // bumps: vertical acceleration through the board, plus crud off the groomers at speed
            double az = Math.Abs(r.Vz - r.PbVz) / dt; r.PbVz = r.Vz;
            double crud = PbCrud * (1 - r.Surface.Groomed) * Math.Min(1, spd / 12);
            r.PbBump += (Math.Min(1, az / PbBumpAcc + crud) - r.PbBump) * Math.Min(1, dt * 4);
            r.PbNoiseT -= dt;
            if (r.PbNoiseT <= 0) { r.PbNoiseT = 0.15; r.PbNoiseTo = r.Rng.next() * 2 - 1; }
            r.PbNoise += (r.PbNoiseTo - r.PbNoise) * Math.Min(1, dt * 8);
            // a random push now and then, and the drift may turn to the other end with it
            r.PbPushT -= dt;
            if (r.PbPushT <= 0)
            {
                r.PbPushT = PbGap(r); r.PbPushLeft = PbPushT;
                r.PbPushV = (r.Rng.next() < 0.5 ? -1 : 1) * PbPush * e / PbPushT;
                if (r.Rng.next() < 0.4) r.PbDrift = -r.PbDrift;
            }
            double push = r.PbPushLeft > 0 ? r.PbPushV : 0;
            r.PbPushLeft -= dt;
            double hold = 1 + PbHoldMax * (1 - Math.Exp(-r.PressT / PbHoldT));
            // FEAT-152: deep powder pulls a nose press on into the snow and steadies a tail press
            double pd = r.Snow.powder * Math.Min(1, r.Snow.depth / 0.3);
            double steady = r.PressDir < 0 ? 1 - PbPowderSteady * pd : 1;
            double pull = r.PressDir > 0 ? PbPowder * e * pd * (1 - (1 - PbPowderFast) * Math.Min(1, spd / PlaneSpeed)) : 0;
            double drift = PbDrift * e * hold * (1 + PbSpeed * spd) * (1 + PbBumpDrift * r.PbBump) * r.PbDrift * steady + pull;
            double jitter = PbBump * e * r.PbBump * r.PbNoise * steady;
            double b = r.PressBalance;
            double runaway = PbUnstable * u * hold * b * (r.PressDir < 0 ? 1 - PbPowderCalm * pd : 1);
            // W / S shift the weight, which takes PbShiftT to build or let go
            r.PbCorr = BalanceWeight.Lean(r, r.PbCorr, ask, dt);
            double corr = BalanceWeight.Pull(r, r.PbCorr, Math.Abs(drift) + Math.Abs(jitter) + Math.Abs(runaway));
            r.PressBalance = BalanceTask.On(r) && !r.Loading ? r.Task.Press(r, dt, hold, runaway, pull)
                : b + (drift + runaway + jitter + push + corr) / PressRange * dt;
            double over = r.PressBalance * r.PressDir;
            if (Math.Abs(over) >= 1) r.LoseBalance(false, r.PressBalance, over > 0 ? Catches(r) : TipEnd.Off);
            if (over >= 1)
            {
                // over-pressed: the loaded end catches; slow, the board just stops; a load's jump is spent with it
                if (r.Loading) JumpHold.Caught(r);
                if (Catches(r) != TipEnd.Fall) { r.Vx *= 0.2; r.Vy *= 0.2; r.Speed *= 0.2; EndPress(r, PressEnd.Stall); }
                else { r.Crash(1.3); r.CrashFall = r.PressDir; EndPress(r, PressEnd.Slam); }
            }
            else if (over <= -1) EndPress(r, PressEnd.Flat); // under-pressed: the board drops flat
        }

        /// <summary>what the loaded end costs as it catches: a fall, or slow, only the end of his run</summary>
        internal static TipEnd Catches(Rider r) => r.Speed < PbStall ? TipEnd.Sketchy : TipEnd.Fall;

        static double PbGap(Rider r) => PbGapMin + r.Rng.next() * (PbGapMax - PbGapMin);

        /// <summary>End the press or load (null: silently), keep the lean flat if it was lost, report it</summary>
        public static void EndPress(Rider r, PressEnd? how)
        {
            double dir = r.PressDir, t = r.PressT, d = r.PressDist;
            r.Pressing = false; r.PressBalance = 0; r.Loading = false;
            if (how != null && how != PressEnd.Clean) { r.PressLock = dir; r.LeanTarget = 0; }
            // a load counts as the nose or tail press it is, popped, caught or dropped
            if (how != null && t >= PressMinReport) r.RaisePressEnded(new PressEnded(how.Value, dir, t, d, r.Switch, r.PressFrom));
        }
    }
}
