using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The edge model (sim/rider/EdgeModel.ts; FEAT-127, FEAT-134, FEAT-148, BUG-053, BUG-056)</summary>
    public static class EdgeModel
    {
        /// <summary>One on-snow step of the edge and carve: the hard carve and its washout, the edge rolling toward the
        /// steer, the arc it carves, the fall line, the pivot and the chop. Sets the heading. True when a hard carve
        /// washed out (the step ends there).</summary>
        public static bool carve(Rider r, RideStep c, double dt, Input input)
        {
            var n = c.n; var F = c.F; var snow = c.snow;
            double ax = c.ax, ay = c.ay, hx = c.hx, hy = c.hy, lx = c.lx, ly = c.ly, spd = c.spd, powder = c.powder, deepPow = c.deepPow, gripBase = c.gripBase;
            // ---- FEAT-148 hard carve: the squat key held while steering drives the edge in (eased over HARD_IN)
            bool hardWant = input.squat && Math.Abs(input.steer) > HARD_STEER && !input.brake && r.brakeAmt == 0 && !r.pressing && spd > HARD_MIN_SPEED;
            r.hardCarve = hardWant ? Math.Min(1, r.hardCarve + dt / HARD_IN) : Math.Max(0, r.hardCarve - dt / HARD_IN);
            double H = r.hardCarve;

            // ---- FEAT-127 edge and carve: the edge rolls toward the steer's target at F.roll, quicker through the flat
            double want = input.steer * edgeCap(r, input, F, powder, spd, deepPow) * (1 - r.brakeAmt);
            r.edgeTarget = want;
            double roll = rollRate(r, F, spd) * dt * (want * r.edge < 0 ? EDGE_SNAP : 1);
            r.edge += Math.Max(-roll, Math.Min(roll, (want - r.edge) * Math.Min(1, dt * EDGE_EASE)));
            double psi = Math.Abs(r.edge);
            // the arc R = Rsc cos(psi), balanced by the lean; the fall line helps the turn into it (gIn > 0)
            double phiMax = PHI_MAX + (HARD_PHI - PHI_MAX) * H;
            double gInRaw = (ax * lx + ay * ly) * Geom2D.Sign(r.edge);
            double gIn = gInRaw < 0 ? gInRaw * GIN_FIGHT : gInRaw;
            double aLat = balance(psi, spd, snow.turn, F, phiMax, n[2], gIn);
            // FEAT-148: the press asks for the turn of the target edge; more than the edge holds skids, far more washes out
            double hardHold = 0;
            r.carveShort = 0;
            if (H > 0)
            {
                r.hardDrive = r.edge * want > 0 ? Math.Min(1, r.hardDrive + dt / HARD_DRIVE_T) : 0;
                double psiAsk = psi + Math.Max(0, Math.Abs(want) - psi) * r.hardDrive;
                double aAsk = Math.Min(HARD_G * G, balance(psiAsk, spd, snow.turn, F, phiMax, n[2], gIn));
                hardHold = Math.Min(aLat * Math.Min(1, snow.grip), HARD_G * G * gripBase / (GROOMED_GRIP * (1 + SQUAT_GRIP * r.squat)));
                r.carveShort = H * Math.Max(0, aAsk - hardHold) / G;
                aLat += (aAsk - aLat) * H;
                double fast = Math.Max(0, (spd - WASH_V0) / WASH_SPAN) * (1 - deepPow);
                double over = (aAsk > 0.5 ? H * Math.Max(0, aAsk - hardHold) / aAsk : 0) - WASH_SHARE;
                r.washout = over > 0 && fast > 0 ? r.washout + over * fast * WASH_RATE * dt : Math.Max(0, r.washout - WASH_DRAIN * dt);
                if (r.washout >= 1)
                {
                    // the edge lets go: down on the inside of the turn
                    double side = r.edge < 0 ? -1 : 1;
                    r.crash(1.3); r.crashSide = side; r.crashFall = 0;
                    r.onWashout?.Invoke(side * r.toeSign);
                    r.hardCarve = r.hardDrive = r.carveShort = r.washout = 0;
                    r.edge *= 0.3; r.edgeTarget = 0;
                    r.x += r.vx * dt; r.y += r.vy * dt;
                    r.z = Collision.groundAt(r, r.x, r.y, r.z); r.vz = 0;
                    r.speed = Geom2D.Length(r.vx, r.vy);
                    return true;
                }
            }
            else { r.hardDrive = 0; r.washout = Math.Max(0, r.washout - WASH_DRAIN * dt); }
            r.carveAcc = aLat;
            // more than the snow holds and the tail slides out: past SLIP_HOLD the arc lets go of the heading
            double hold = 1;
            if (spd > 0.5 && psi > 0)
            {
                double ahead = RiderMath.wrap(r.heading - Math.Atan2(r.vx, r.vy)) * Geom2D.Sign(r.edge);
                if (ahead > SLIP_HOLD && ahead < Math.PI / 2) hold = Math.Max(0, 1 - (ahead - SLIP_HOLD) / SLIP_WASH);
            }
            double carveRate = spd > 0.1 ? Geom2D.Sign(r.edge) * (aLat / spd) * hold : 0;
            double bite = Math.Min(1, psi / GRIP_EDGE);
            // the fall line (FEAT-134)
            double fall = Geom2D.Length(n[0], n[1]);
            double gLat = ax * lx + ay * ly;
            double fallRate = 0;
            if (r.fallLine > 0 && spd > 0.3 && psi < FALL_EDGE)
            {
                double toFall = RiderMath.wrap(Math.Atan2(n[0], n[1]) - r.heading);
                double fl = 1 - psi / FALL_EDGE;
                double flat = fl * fl * (1 - r.brakeAmt) * r.fallLine;
                double vA = r.vx * hx + r.vy * hy;
                double lead = Math.Max(-1, Math.Min(1, vA / FALL_LEAD_V));
                double down = Math.Cos(toFall) * (vA < 0 ? -1 : 1);
                double climb = down >= 0 ? 1 : Math.Max(0, 1 + down / FALL_CLIMB);
                fallRate = FALL_FOLLOW * ((r.vx * lx + r.vy * ly) / spd) * lead * climb * flat;
                if (fall > 0.03) fallRate += FALL_YAW * fall * Math.Sin(toFall) * lead * climb * flat / (1 + spd / FALL_YAW_SPEED);
            }
            // slow or flat: a pivot straight from the steer, gone by F.pivotFade; then a small steer yaw (STEER_YAW)
            double steerFade = Math.Max(0, Math.Min(1, spd / F.pivotFade - 0.5));
            double pivotRate = input.steer * ((input.tuck ? F.pivotTuck : F.pivot) * Math.Max(0, 1 - spd / F.pivotFade) + STEER_YAW * steerFade * (1 - H)) * (1 - r.brakeAmt);
            if (r.fallLine > 0 && spd < 1 && fall > 0.03 && input.steer * gLat < 0) pivotRate *= spd;
            double turnRate = carveRate + pivotRate + fallRate;
            // FEAT-053 chop: a small random jolt every CHOP_GAP s or so, from the seeded rng so replays match
            if (snow.jolt > 0.05 && spd > 2 && r.brakeAmt == 0)
            {
                r.chopT -= dt;
                if (r.chopT <= 0)
                {
                    r.chopT = CHOP_GAP * (0.5 + r.rng.next());
                    double amp = snow.jolt * Math.Min(1, spd / CHOP_SPEED);
                    double r1 = r.rng.next() * 2 - 1, r2 = r.rng.next() * 2 - 1;
                    r.heading += CHOP_YAW * amp * r1;
                    r.vx += lx * CHOP_KICK * amp * r2; r.vy += ly * CHOP_KICK * amp * r2;
                    r.chop = Math.Min(1, r.chop + amp * (0.4 + 0.6 * Math.Abs(r1)));
                }
            }
            else r.chopT = 0;
            r.turnRate = turnRate;
            r.turnRadius = Math.Abs(turnRate) > 1e-3 ? spd / Math.Abs(turnRate) : double.PositiveInfinity;
            double dHeading = turnRate * dt;
            r.heading += dHeading;
            c.H = H; c.hardHold = hardHold; c.bite = bite; c.fall = fall; c.gLat = gLat; c.dHeading = dHeading;
            return false;
        }

        /// <summary>The sideways grip, the skid and the edge catch (FEAT-127 / FEAT-134), one on-snow step.</summary>
        public static void grip(Rider r, RideStep c, double dt)
        {
            var F = c.F; var snow = c.snow;
            double hx = c.hx, hy = c.hy, lx = c.lx, ly = c.ly, spd = c.spd, gripBase = c.gripBase, H = c.H, hardHold = c.hardHold, bite = c.bite, swing = c.swing;
            double ax = c.ax, ay = c.ay;
            double vAlong = r.vx * hx + r.vy * hy;
            double vLat = r.vx * lx + r.vy * ly;
            // lateral grip: a little on the flat base and the rest as the edge rolls in (FEAT-127, FEAT-133, FEAT-134)
            double gripFlat = F.gripFlat - (F.gripFlat - GRIP_FLAT_REAL) * r.fallLine;
            double maxLat = G * gripBase * (gripFlat + (F.gripFlat + F.gripEdge - gripFlat) * bite);
            if (H > 0) maxLat += (Math.Max(G * gripBase * gripFlat, hardHold * HARD_SLACK) - maxLat) * H;
            double latAcc = -vLat / Math.Max(0.04, 0.12 - 0.08 * bite);
            bool skidding = Math.Abs(latAcc) > maxLat;
            if (skidding) latAcc = Geom2D.Sign(latAcc) * maxLat;
            latAcc *= 1 - swing;
            r.skid += (Math.Max(skidding ? Math.Min(1, Math.Abs(vLat) / 6) : 0, Math.Min(1, r.carveShort / HARD_SKID)) - r.skid) * Math.Min(1, dt * 10);
            // the edge catch (FEAT-134, realistic only): the board sliding sideways toward an edge that meets the snow
            r.catchRisk = 0;
            if (r.fallLine >= 1 && r.crashed <= 0 && r.brakeAmt == 0 && spd > 0.5)
            {
                double slipA = Math.Asin(Math.Min(1, Math.Abs(vLat) / spd));
                double exposed = Math.Min(1, Math.Max(0, (Math.Abs(vLat) - CATCH_DRIFT) / CATCH_DRIFT_SPAN)) * Math.Min(1, Math.Max(0, (slipA - CATCH_SLIP) / CATCH_SLIP_SPAN));
                if (exposed > 0)
                {
                    double lead = r.edge * Geom2D.Sign(vLat);
                    double dig = Math.Min(1, Math.Max(0, lead / CATCH_EDGE));
                    double bare = (1 - dig) * (1 - Math.Min(1, Math.Max(0, -lead / CATCH_GUARD)));
                    double rough = CATCH_ROUGH + snow.jolt + Math.Min(1, r.surface.moguls / 0.4);
                    r.catchRisk = (CATCH_DIG * dig + CATCH_FLAT * bare * rough) * exposed;
                    if (r.rng.next() < r.catchRisk * dt)
                    {
                        r.crash(1.3); r.crashSide = Geom2D.Sign(vLat); r.crashFall = 0; r.lastHit = "catch";
                    }
                }
            }
            ax += latAcc * lx; ay += latAcc * ly;
            r.lateralG += ((latAcc / G) - r.lateralG) * Math.Min(1, dt * 12);
            c.ax = ax; c.ay = ay; c.vAlong = vAlong; c.latAcc = latAcc;
        }

        /// <summary>BUG-056: where the edge will be `lead` seconds from now if the steer holds (visual only)</summary>
        public static double edgeIn(Rider r, double lead)
        {
            if (lead <= 0) return r.edge;
            var F = FEEL(r.discipline);
            double want = r.edgeTarget;
            int n = (int)Math.Ceiling(lead / 0.02);
            double h = lead / n, e = r.edge;
            double rate = rollRate(r, F, Geom2D.Length(r.vx, r.vy));
            for (int i = 0; i < n; i++)
            {
                double roll = rate * h * (want * e < 0 ? EDGE_SNAP : 1);
                e += Math.Max(-roll, Math.Min(roll, (want - e) * Math.Min(1, h * EDGE_EASE)));
            }
            return e;
        }

        /// <summary>BUG-056: the inclination (rad, + toward the toe edge) that balances the edge `lead` seconds from now (visual only)</summary>
        public static double inclineIn(Rider r, double lead)
        {
            double e = edgeIn(r, lead), psi = Math.Abs(e);
            var F = FEEL(r.discipline);
            double spd = Geom2D.Length(r.vx, r.vy);
            double phi = Math.Min(PHI_MAX + (HARD_PHI - PHI_MAX) * r.hardCarve, psi * (1 - F.angulation));
            double aLat = Math.Min((spd * spd) / (F.sidecut * Math.Cos(psi)), G * r.normal[2] * Math.Tan(phi));
            return Geom2D.Sign(e) * Math.Atan(aLat / G);
        }

        /// <summary>FEAT-127: the lateral acceleration (m/s^2) a board on edge angle p carves</summary>
        public static double balance(double p, double spd, double turn, Feel F, double phiMax, double nz, double gIn)
            => Math.Min((spd * spd * turn) / (F.sidecut * Math.Cos(p)), Math.Max(0, G * nz * Math.Tan(Math.Min(phiMax, p * (1 - F.angulation))) * turn + gIn));

        /// <summary>FEAT-148: how fast the edge rolls (rad/s)</summary>
        public static double rollRate(Rider r, Feel F, double spd)
        {
            double H = r.hardCarve;
            if (H <= 0) return F.roll;
            double slow = Math.Min(1, HARD_ROLL_V / Math.Max(1, spd));
            return F.roll * (1 + (HARD_ROLL * Math.Max(HARD_ROLL_MIN, slow * slow) - 1) * H);
        }

        /// <summary>BUG-056: where the press lean will be `lead` seconds from now if the input holds (visual only)</summary>
        public static double leanIn(Rider r, double lead)
            => lead <= 0 ? r.lean : r.lean + (r.leanTarget - r.lean) * Math.Min(1, lead / LEAN_IN);

        /// <summary>FEAT-127: the highest edge angle the rider can hold here (rad)</summary>
        public static double edgeCap(Rider r, Input input, Feel F, double powder, double spd, double deepPow)
        {
            double cap = F.psiMax - (F.psiMax - F.psiPowder) * Math.Min(1, powder);
            if (input.tuck) cap *= TUCK_EDGE;
            cap = (cap + SQUAT_EDGE * r.squat) * (1 - PRESS_EDGE * Math.Abs(r.lean));
            double hardCap = HARD_PSI - (F.psiMax - F.psiPowder) * Math.Min(1, deepPow);
            cap += Math.Max(0, hardCap - cap) * r.hardCarve;
            double slow = ANG_SLOW + Math.Atan((spd * spd) / (G * F.sidecut * Math.Cos(Math.Abs(r.edge))));
            return Math.Max(0, Math.Min(cap, slow));
        }
    }
}
