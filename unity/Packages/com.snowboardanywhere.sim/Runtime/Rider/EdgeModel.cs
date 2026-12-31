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
        public static bool Carve(Rider r, RideStep c, double dt, Input input)
        {
            var n = c.N; var F = c.F; var snow = c.Snow;
            double ax = c.Ax, ay = c.Ay, hx = c.Hx, hy = c.Hy, lx = c.Lx, ly = c.Ly, spd = c.Spd, powder = c.Powder, deepPow = c.DeepPow, gripBase = c.GripBase;
            // ---- FEAT-148 hard carve: the squat key held while steering drives the edge in (eased over HardIn)
            bool hardWant = input.Squat && Math.Abs(input.Steer) > HardSteer && !input.Brake && r.BrakeAmt == 0
                && !r.Pressing && !r.Triggers.Flat && spd > HardMinSpeed;
            r.HardCarve = hardWant ? Math.Min(1, r.HardCarve + dt / HardIn) : Math.Max(0, r.HardCarve - dt / HardIn);
            double H = r.HardCarve;

            // ---- FEAT-127 edge and carve: the edge rolls toward the steer's target at F.roll, quicker through the flat
            double cap = EdgeCap(r, input, F, powder, spd, deepPow), want = input.Steer * cap * (1 - r.BrakeAmt);
            r.EdgeTarget = want;
            double roll = RollRate(r, F, spd) * dt * (want * r.Edge < 0 ? EdgeSnap : 1);
            if (EdgeShift.On(r)) EdgeShift.Step(r, input.Steer, 1 - r.BrakeAmt, cap, RollRate(r, F, spd), dt);
            else r.Edge += Math.Max(-roll, Math.Min(roll, (want - r.Edge) * Math.Min(1, dt * EdgeEase)));
            // the turn is of the edge he stands on: the board can be over before he is
            double psi = Math.Abs(r.Edge), stands = EdgeShift.Stands(r), leans = Math.Min(psi, stands);
            // the arc R = Rsc cos(psi), balanced by the lean; the fall line helps the turn into it (gIn > 0)
            double phiMax = PhiMax + (HardPhi - PhiMax) * H;
            double gInRaw = (ax * lx + ay * ly) * Geom2D.Sign(r.Edge);
            double gIn = gInRaw < 0 ? gInRaw * GinFight : gInRaw;
            double aLat = Balance(leans, spd, snow.turn, F, phiMax, n[2], gIn);
            // FEAT-148: the press asks for the turn of the target edge; more than the edge holds skids, far more washes out
            double hardHold = 0;
            r.CarveShort = 0;
            if (H > 0)
            {
                r.HardDrive = r.Edge * want > 0 ? Math.Min(1, r.HardDrive + dt / HardDriveT) : 0;
                double psiAsk = Math.Min(stands, psi + Math.Max(0, Math.Abs(want) - psi) * r.HardDrive);
                double aAsk = Math.Min(HardG * G, Balance(psiAsk, spd, snow.turn, F, phiMax, n[2], gIn));
                hardHold = Math.Min(aLat * Math.Min(1, snow.grip), HardG * G * gripBase / (GroomedGrip * (1 + SquatGrip * r.Squat)));
                r.CarveShort = H * Math.Max(0, aAsk - hardHold) / G;
                aLat += (aAsk - aLat) * H;
                if (WashesOut(r, dt, spd, deepPow, aAsk > 0.5 ? H * Math.Max(0, aAsk - hardHold) / aAsk : 0, r.Edge < 0 ? -1 : 1))
                {
                    r.X += r.Vx * dt; r.Y += r.Vy * dt;
                    r.Z = Collision.GroundAt(r, r.X, r.Y, r.Z); r.Vz = 0;
                    r.Speed = Geom2D.Length(r.Vx, r.Vy);
                    return true;
                }
            }
            else { r.HardDrive = 0; r.Washout = Math.Max(0, r.Washout - WashDrain * dt); }
            r.CarveAcc = aLat;
            // more than the snow holds and the tail slides out: past SlipHold the arc lets go of the heading
            double hold = 1;
            if (spd > 0.5 && psi > 0)
            {
                double ahead = RiderMath.Wrap(r.Heading - Math.Atan2(r.Vx, r.Vy)) * Geom2D.Sign(r.Edge);
                if (ahead > SlipHold && ahead < Math.PI / 2) hold = Math.Max(0, 1 - (ahead - SlipHold) / SlipWash);
            }
            double carveRate = spd > 0.1 ? Geom2D.Sign(r.Edge) * (aLat / spd) * hold : 0;
            double bite = Math.Min(1, psi / GripEdge);
            // the fall line (FEAT-134)
            double fall = Geom2D.Length(n[0], n[1]);
            double gLat = ax * lx + ay * ly;
            double fallRate = 0;
            if (r.FallLine > 0 && spd > 0.3 && psi < FallEdge)
            {
                double toFall = RiderMath.Wrap(Math.Atan2(n[0], n[1]) - r.Heading);
                double fl = 1 - psi / FallEdge;
                double flat = fl * fl * (1 - r.BrakeAmt) * r.FallLine;
                double vA = r.Vx * hx + r.Vy * hy;
                double lead = Math.Max(-1, Math.Min(1, vA / FallLeadV));
                double down = Math.Cos(toFall) * (vA < 0 ? -1 : 1);
                double climb = down >= 0 ? 1 : Math.Max(0, 1 + down / FallClimb);
                fallRate = FallFollow * ((r.Vx * lx + r.Vy * ly) / spd) * lead * climb * flat;
                if (fall > 0.03) fallRate += FallYaw * fall * Math.Sin(toFall) * lead * climb * flat / (1 + spd / FallYawSpeed);
            }
            // slow or flat: a pivot straight from the steer, gone by F.PivotFade; then a small steer yaw (SteerYaw)
            double steers = EdgeShift.Steers(r, input.Steer);
            double pivotRate = (steers * Yaw(c, input.Tuck ? F.PivotTuck : F.Pivot, H) + EdgeShift.Behind(r, steers) * Yaw(c, 0, H))
                * (1 - r.BrakeAmt);
            if (r.FallLine > 0 && spd < 1 && fall > 0.03 && steers * gLat < 0) pivotRate *= spd;
            // The line assist's pull, a heading rate like the fall line's (TurnRate's readers are visual)
            double along = SnowSpin.Turns(r);
            double turnRate = carveRate * along + pivotRate * along + fallRate * Math.Abs(along) + c.LinePull;
            // FEAT-053 chop: a small random jolt every ChopGap s or so, from the seeded rng so replays match
            if (snow.jolt > 0.05 && spd > 2 && Swing.Straight(r))
            {
                r.ChopT -= dt;
                if (r.ChopT <= 0)
                {
                    r.ChopT = ChopGap * (0.5 + r.Rng.next());
                    double amp = snow.jolt * Math.Min(1, spd / ChopSpeed);
                    double r1 = r.Rng.next() * 2 - 1, r2 = r.Rng.next() * 2 - 1;
                    r.Heading += ChopYaw * amp * r1;
                    r.Vx += lx * ChopKick * amp * r2; r.Vy += ly * ChopKick * amp * r2;
                    r.Chop = Math.Min(1, r.Chop + amp * (0.4 + 0.6 * Math.Abs(r1)));
                }
            }
            else r.ChopT = 0;
            r.TurnRate = turnRate;
            r.TurnRadius = Math.Abs(turnRate) > 1e-3 ? spd / Math.Abs(turnRate) : double.PositiveInfinity;
            double dHeading = turnRate * dt;
            r.Heading += dHeading;
            c.H = H; c.HardHold = hardHold; c.Bite = bite; c.Fall = fall; c.GLat = gLat; c.DHeading = dHeading;
            return false;
        }

        /// <summary>
        /// One step of an edge pressed in harder than the snow holds, by `shortBy` of what is asked: past WashShare, at speed, it
        /// builds up until the edge lets go and he goes down on the inside of the turn (`side`). True when it did.
        /// </summary>
        internal static bool WashesOut(Rider r, double dt, double spd, double deepPow, double shortBy, double side)
        {
            double fast = Math.Max(0, (spd - WashV0) / WashSpan) * (1 - deepPow), over = shortBy - WashShare;
            r.Washout = over > 0 && fast > 0 ? r.Washout + over * fast * WashRate * dt : Math.Max(0, r.Washout - WashDrain * dt);
            if (r.Washout < 1) return false;
            r.Crash(1.3, why: FallReason.Washout); r.CrashSide = side; r.CrashFall = 0;
            r.RaiseWashedOut(side * r.ToeSign);
            r.HardCarve = r.HardDrive = r.CarveShort = r.Washout = 0;
            r.Edge *= 0.3; r.EdgeTarget = 0;
            return true;
        }

        /// <summary>the edge on `side` catches and he goes over it</summary>
        internal static void Trip(Rider r, double side)
        {
            r.CatchSide = side; // before the news of the fall, which names the edge
            r.Crash(1.3, why: FallReason.Catch); r.CrashSide = side; r.CrashFall = 0; r.LastHit = "catch";
        }

        /// <summary>The sideways grip, the skid and the edge catch (FEAT-127 / FEAT-134), one on-snow step.</summary>
        public static void Grip(Rider r, RideStep c, double dt)
        {
            var F = c.F; var snow = c.Snow;
            double hx = c.Hx, hy = c.Hy, lx = c.Lx, ly = c.Ly, spd = c.Spd, gripBase = c.GripBase, H = c.H, hardHold = c.HardHold, bite = c.Bite, swing = c.Swing;
            double ax = c.Ax, ay = c.Ay;
            double vAlong = r.Vx * hx + r.Vy * hy;
            double vLat = r.Vx * lx + r.Vy * ly;
            r.CatchSide = r.Triggers.Warns > 0 ? -Geom2D.Sign(Math.Sin(r.Triggers.Turned)) : Geom2D.Sign(vLat);
            // lateral grip: a little on the flat base and the rest as the edge rolls in (FEAT-127, FEAT-133, FEAT-134)
            double gripFlat = F.GripFlat - (F.GripFlat - GripFlatReal) * r.FallLine;
            double maxLat = G * gripBase * (gripFlat + (F.GripFlat + F.GripEdge - gripFlat) * bite);
            if (H > 0) maxLat += (Math.Max(G * gripBase * gripFlat, hardHold * HardSlack) - maxLat) * H;
            double latAcc = -vLat / Math.Max(0.04, 0.12 - 0.08 * bite);
            bool skidding = Math.Abs(latAcc) > maxLat;
            if (skidding) latAcc = Geom2D.Sign(latAcc) * maxLat;
            latAcc *= 1 - swing;
            double full = G * gripBase * (F.GripFlat + F.GripEdge), brake = Math.Max(0, r.BrakeAcc) / BrakeMax;
            double used = Math.Abs(latAcc) / (full + (maxLat - full) * H);
            r.GripUsed = Math.Min(1, Math.Max(used, brake)) * (brake > used ? r.BrakeSide : Geom2D.Sign(r.Edge));
            r.Skid += (Math.Max(skidding ? Math.Min(1, Math.Abs(vLat) / 6) : 0, Math.Min(1, r.CarveShort / HardSkid)) - r.Skid) * Math.Min(1, dt * 10);
            // the edge catch (FEAT-134, realistic only): the board sliding sideways toward an edge that meets the snow
            r.CatchRisk = 0;
            if (r.FallLine >= 1 && r.Crashed <= 0 && Swing.Straight(r) && !r.Triggers.Flat && spd > 0.5)
            {
                double slipA = Math.Asin(Math.Min(1, Math.Abs(vLat) / spd));
                double exposed = Math.Min(1, Math.Max(0, (Math.Abs(vLat) - CatchDrift) / CatchDriftSpan)) * Math.Min(1, Math.Max(0, (slipA - CatchSlip) / CatchSlipSpan));
                if (exposed > 0)
                {
                    double lead = r.Edge * Geom2D.Sign(vLat);
                    double dig = Math.Min(1, Math.Max(0, lead / CatchEdge));
                    double bare = (1 - dig) * (1 - Math.Min(1, Math.Max(0, -lead / CatchGuard)));
                    double rough = CatchRough + snow.jolt + Math.Min(1, r.Surface.Moguls / 0.4);
                    r.CatchRisk = (CatchDig * dig + CatchFlat * bare * rough) * exposed * c.Weight;
                    if (r.Rng.next() < r.CatchRisk * dt)
                        Trip(r, Geom2D.Sign(vLat));
                }
            }
            // a swing's catch is by what he did, never by chance: across against his own edge, or a butter hung across
            if (r.Crashed <= 0 && r.FallLine >= 1 && (r.Triggers.Caught || r.Triggers.Hang >= 1))
                Trip(r, r.Triggers.Caught ? -r.BrakeSide : -Geom2D.Sign(Math.Sin(r.Triggers.Turned)));
            ax += latAcc * lx; ay += latAcc * ly;
            r.LateralG += ((latAcc / G) - r.LateralG) * Math.Min(1, dt * 12);
            c.Ax = ax; c.Ay = ay; c.VAlong = vAlong; c.LatAcc = latAcc; c.Skidding = skidding;
        }

        /// <summary>the longest the catch waits after a landing (s): from 53 deg off, still clean, a light steer needs most of it</summary>
        const double Settle = 0.5, PipeSettle = 0.25;

        /// <summary>down from the air; on the hill no longer than he was up, or chatter over moguls would excuse a sideslip</summary>
        internal static void OpenSettle(Rider r, bool pipe)
            => r.SettleTo = Math.Max(r.SettleTo, r.Steps + (pipe ? PipeSettle : Math.Min(Settle, r.AirTime)) / Step);

        /// <summary>sliding round from a landing with the leading edge kept up; over for good once near enough his travel</summary>
        internal static bool Settling(Rider r, RideStep c)
        {
            if (r.Steps >= r.SettleTo) return false;
            // spun on the snow, his heading is his travel already
            if (r.Triggers.Flat || Math.Abs(r.Vx * c.Lx + r.Vy * c.Ly) > Math.Sin(CatchSlip) * c.Spd) return true;
            r.SettleTo = 0;
            return false;
        }

        /// <summary>BUG-056: where the edge will be `lead` seconds from now if the steer holds, or his weight goes to `ask`</summary>
        public static double EdgeIn(Rider r, double lead, double? ask = null) => EdgeIn(r, lead, ask, out _);

        static double EdgeIn(Rider r, double lead, double? ask, out double stands)
        {
            stands = EdgeShift.Stands(r);
            if (lead <= 0) return r.Edge;
            var F = FeelFor(r.Discipline);
            double want = r.EdgeTarget;
            int n = (int)Math.Ceiling(lead / 0.02);
            double h = lead / n, e = r.Edge;
            double rate = RollRate(r, F, Geom2D.Length(r.Vx, r.Vy));
            if (EdgeShift.Live(r)) return EdgeShift.Ahead(r, lead, rate, ask, out stands);
            for (int i = 0; i < n; i++)
            {
                double roll = rate * h * (want * e < 0 ? EdgeSnap : 1);
                e += Math.Max(-roll, Math.Min(roll, (want - e) * Math.Min(1, h * EdgeEase)));
            }
            return e;
        }

        /// <summary>BUG-056: the inclination (rad, + toward the toe edge) that balances the edge `lead` seconds from now (visual only)</summary>
        public static double InclineIn(Rider r, double lead)
        {
            double e = EdgeIn(r, lead, null, out double stands), psi = Math.Min(Math.Abs(e), stands);
            var F = FeelFor(r.Discipline);
            double spd = Geom2D.Length(r.Vx, r.Vy);
            double phi = Math.Min(PhiMax + (HardPhi - PhiMax) * r.HardCarve, psi * (1 - F.Angulation));
            double aLat = Math.Min((spd * spd) / (F.Sidecut * Math.Cos(psi)), G * r.Normal[2] * Math.Tan(phi));
            return Geom2D.Sign(e) * Math.Atan(aLat / G);
        }

        /// <summary>FEAT-127: the lateral acceleration (m/s^2) a board on edge angle p carves</summary>
        public static double Balance(double p, double spd, double turn, Feel F, double phiMax, double nz, double gIn)
            => Math.Min((spd * spd * turn) / (F.Sidecut * Math.Cos(p)), Math.Max(0, G * nz * Math.Tan(Math.Min(phiMax, p * (1 - F.Angulation))) * turn + gIn));

        /// <summary>how fast the steer turns the board with no edge (rad/s): a pivot when slow, a little yaw at speed</summary>
        static double Yaw(RideStep c, double pivot, double H)
        {
            double fade = c.F.PivotFade, steerFade = Math.Max(0, Math.Min(1, c.Spd / fade - 0.5));
            return pivot * Math.Max(0, 1 - c.Spd / fade) + SteerYaw * steerFade * (1 - H);
        }

        /// <summary>
        /// the lateral acceleration (m/s^2) the steer would turn him with here, the board straight: the carve and the feet, no more
        /// than the snow holds
        /// </summary>
        internal static double Carves(Rider r, Input input, RideStep c)
        {
            var F = c.F;
            double psi = Math.Abs(input.Steer) * EdgeCap(r, input, F, c.Powder, c.Spd, c.DeepPow);
            double holds = G * c.GripBase * (F.GripFlat + F.GripEdge * Math.Min(1, psi / GripEdge));
            double feet = Math.Abs(input.Steer) * Yaw(c, F.Pivot, 0) * c.Spd;
            return Math.Min(holds, Balance(psi, c.Spd, c.Snow.turn, F, PhiMax, c.N[2], 0) + feet);
        }

        /// <summary>FEAT-148: how fast the edge rolls (rad/s)</summary>
        public static double RollRate(Rider r, Feel F, double spd)
        {
            double H = r.HardCarve;
            if (H <= 0) return F.Roll;
            double slow = Math.Min(1, HardRollV / Math.Max(1, spd));
            return F.Roll * (1 + (HardRoll * Math.Max(HardRollMin, slow * slow) - 1) * H);
        }

        /// <summary>BUG-056: where the press lean will be `lead` seconds from now if the input holds (visual only)</summary>
        public static double LeanIn(Rider r, double lead)
            => lead <= 0 ? r.Lean : Butter.Eases(r) ? Butter.Ahead(r, lead) : r.Lean + (r.LeanTarget - r.Lean) * Math.Min(1, lead / Tuning.LeanIn);

        /// <summary>FEAT-127: the highest edge angle the rider can hold here (rad)</summary>
        public static double EdgeCap(Rider r, Input input, Feel F, double powder, double spd, double deepPow)
        {
            double cap = F.PsiMax - (F.PsiMax - F.PsiPowder) * Math.Min(1, powder);
            if (input.Tuck) cap *= TuckEdge;
            cap = (cap + SquatEdge * r.Squat) * (1 - PressEdge * Math.Abs(r.Lean));
            double hardCap = HardPsi - (F.PsiMax - F.PsiPowder) * Math.Min(1, deepPow);
            cap += Math.Max(0, hardCap - cap) * r.HardCarve;
            double slow = AngSlow + Math.Atan((spd * spd) / (G * F.Sidecut * Math.Cos(Math.Abs(r.Edge))));
            return Math.Max(0, Math.Min(cap, slow));
        }
    }
}
