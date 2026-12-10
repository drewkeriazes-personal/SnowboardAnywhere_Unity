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
        public static void pressStep(Rider r, double dt, Input input)
        {
            bool live = r.pressMode != PressMode.off && r.discipline == Discipline.board && r.onGround && !r.unstrapped && r.crashed <= 0;
            double L = r.lean;
            if (!r.pressing)
            {
                // a press starts once the lean passes half way (not the lean a jump charge's W / S sets)
                if (!live || Math.Abs(L) <= 0.5 || DetMath.sign(r.leanTarget) != DetMath.sign(L) || input.jumpHeld) return;
                r.pressing = true; r.pressDir = DetMath.sign(L); r.pressBalance = 0; r.pressT = 0; r.pressDist = 0;
                r.pressFrom = r.steps - r.landStep < PB_LAND_WINDOW / STEP ? r.landTrick : "";
                r.pbDrift = (r.rng.next() + r.steps * 0.618034) % 1 < 0.5 ? -1 : 1;
                r.pbPushT = pbGap(r); r.pbPushLeft = 0;
                r.pbNoise = r.pbNoiseTo = 0; r.pbNoiseT = 0; r.pbBump = 0; r.pbVz = r.vz; r.pbCorr = 0;
                return;
            }
            if (r.crashed > 0) { endPress(r, null); return; } // crashed into something else
            if (!r.onGround && r.airTime < PB_AIR && r.crashed <= 0) return; // a short hop: the press rides through it
            if (!live || Math.Abs(L) < 0.5 || DetMath.sign(L) != r.pressDir) { endPress(r, PressEnd.clean); return; }
            var (e, u) = PB_LEVEL(r.pressMode == PressMode.off ? PressMode.on : r.pressMode);
            double spd = r.speed;
            r.pressT += dt; r.pressDist += spd * dt;
            // bumps: vertical acceleration through the board, plus crud off the groomers at speed
            double az = Math.Abs(r.vz - r.pbVz) / dt; r.pbVz = r.vz;
            double crud = PB_CRUD * (1 - r.surface.groomed) * Math.Min(1, spd / 12);
            r.pbBump += (Math.Min(1, az / PB_BUMP_ACC + crud) - r.pbBump) * Math.Min(1, dt * 4);
            r.pbNoiseT -= dt;
            if (r.pbNoiseT <= 0) { r.pbNoiseT = 0.15; r.pbNoiseTo = r.rng.next() * 2 - 1; }
            r.pbNoise += (r.pbNoiseTo - r.pbNoise) * Math.Min(1, dt * 8);
            // a random push now and then, and the drift may turn to the other end with it
            r.pbPushT -= dt;
            if (r.pbPushT <= 0)
            {
                r.pbPushT = pbGap(r); r.pbPushLeft = PB_PUSH_T;
                r.pbPushV = (r.rng.next() < 0.5 ? -1 : 1) * PB_PUSH * e / PB_PUSH_T;
                if (r.rng.next() < 0.4) r.pbDrift = -r.pbDrift;
            }
            double push = r.pbPushLeft > 0 ? r.pbPushV : 0;
            r.pbPushLeft -= dt;
            double hold = 1 + PB_HOLD_MAX * (1 - Math.Exp(-r.pressT / PB_HOLD_T));
            // FEAT-152: deep powder pulls a nose press on into the snow and steadies a tail press
            double pd = r.snow.powder * Math.Min(1, r.snow.depth / 0.3);
            double steady = r.pressDir < 0 ? 1 - PB_POWDER_STEADY * pd : 1;
            double pull = r.pressDir > 0 ? PB_POWDER * e * pd * (1 - (1 - PB_POWDER_FAST) * Math.Min(1, spd / PLANE_SPEED)) : 0;
            double drift = PB_DRIFT * e * hold * (1 + PB_SPEED * spd) * (1 + PB_BUMP_DRIFT * r.pbBump) * r.pbDrift * steady + pull;
            double jitter = PB_BUMP * e * r.pbBump * r.pbNoise * steady;
            double b = r.pressBalance;
            double runaway = PB_UNSTABLE * u * hold * b * (r.pressDir < 0 ? 1 - PB_POWDER_CALM * pd : 1);
            // W / S shift the weight, which takes PB_SHIFT_T to build or let go
            r.pbCorr += (Math.Max(-1, Math.Min(1, input.balance)) - r.pbCorr) * Math.Min(1, dt / PB_SHIFT_T);
            double corr = r.pbCorr * Math.Max(PB_CORRECT, PB_CORRECT_OVER * (Math.Abs(drift) + Math.Abs(jitter) + Math.Abs(runaway)));
            r.pressBalance = b + (drift + runaway + jitter + push + corr) / PRESS_RANGE * dt;
            double over = r.pressBalance * r.pressDir;
            if (over >= 1)
            {
                // over-pressed: the loaded end catches; slow, the board just stops
                if (spd < PB_STALL) { r.vx *= 0.2; r.vy *= 0.2; r.speed *= 0.2; endPress(r, PressEnd.stall); }
                else { r.crash(1.3); r.crashFall = r.pressDir; endPress(r, PressEnd.slam); }
            }
            else if (over <= -1) endPress(r, PressEnd.flat); // under-pressed: the board drops flat
        }

        static double pbGap(Rider r) => PB_GAP_MIN + r.rng.next() * (PB_GAP_MAX - PB_GAP_MIN);

        /// <summary>End the press (null: silently), keep the lean flat if it was lost, report it</summary>
        public static void endPress(Rider r, PressEnd? how)
        {
            double dir = r.pressDir, t = r.pressT, d = r.pressDist;
            r.pressing = false; r.pressBalance = 0;
            if (how != null && how != PressEnd.clean) { r.pressLock = dir; r.leanTarget = 0; }
            if (how != null && t >= PRESS_MIN_REPORT) r.onPress?.Invoke(how.Value, dir, t, d, r.@switch, r.pressFrom);
        }
    }
}
