using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Rail magnetism, per jump mode: the board snaps onto a jib's line within <see cref="Radius"/> m of it (past half its
    /// top) with its travel within <see cref="Angle"/> of the line. Realistic takes the card's 0.4 m and 35 deg
    /// (docs/research/trick-system-roadmap.md 4.7); Arcade is wider.
    /// </summary>
    public sealed class GrindTune
    {
        public static readonly GrindTune Real = new GrindTune(0.4, 35 * D2R);
        public static readonly GrindTune Arcade = new GrindTune(0.6, 45 * D2R);
        public readonly double Radius, Angle;

        public GrindTune(double radius, double angle) { Radius = radius; Angle = angle; }

        public static GrindTune For(JumpMode mode) => mode == JumpMode.Arcade ? Arcade : Real;
    }

    /// <summary>The rider's grind: the jib under the board (null: not grinding) and where along it, and the balance.</summary>
    public sealed class GrindState
    {
        public JibShape Jib;
        public GrindStyle Style;
        /// <summary>plan metres down the jib's line, metres to its right, and +1 riding down the line or -1 up it</summary>
        public double S, T, Dir;
        /// <summary>speed along the jib (m/s, never negative), seconds and metres on it</summary>
        public double Speed, Time, Distance;
        /// <summary>the balance across the jib, -1 .. 1, + to the right of the travel; the eased steer and the drift's sign</summary>
        public double Balance, Corr, DriftSign;
        /// <summary>the spin the rider came on with ("" for none)</summary>
        public string From = "";
        /// <summary>the jib just left, which does not catch the board again for <see cref="AgainT"/> s</summary>
        public JibShape Left;
        public double AgainT;

        public void Clear() { Jib = null; Left = null; AgainT = 0; Balance = 0; }
    }

    /// <summary>
    /// Grinding a park rail or box (FEAT-555), a state of the rider's step: the board held on the jib's line, sliding along
    /// it under gravity, steel or plastic friction and the air, balanced across it on the press meter's numbers, until it
    /// runs off an end, tips off a side or pops. Catching a jib from the air or the snow is <see cref="Catch"/>.
    /// </summary>
    public static class Grind
    {
        /// <summary>Coulomb friction of a waxed base on a steel rail and on a plastic box top (taste values)</summary>
        public const double RailMu = 0.1, BoxMu = 0.15;
        /// <summary>the board's base this far under (negative) or over the top still catches it (m)</summary>
        public const double CatchBelow = 0.25, CatchAbove = 0.05;
        /// <summary>a square entry crashes inside this much past half the top (m)</summary>
        public const double HangUp = 0.3;
        /// <summary>the board crossing a jib from the snow crashes where the top stands more than this over it (m)</summary>
        public const double CrossOver = 0.15;
        /// <summary>the sideways speed tipping off a side (m/s), and how long the jib left will not catch again (s)</summary>
        public const double TipOff = 1.5, Again = 0.4;
        /// <summary>how far the board tips with the balance as drawn (rad at full balance)</summary>
        const double BalanceTip = 10 * D2R;
        /// <summary>the board's sideways offset on the line eases out at this rate (1/s): the snap pulling it on</summary>
        const double SnapRate = 15;

        /// <summary>
        /// After a step on the snow or in the air from (px, py, pz): lock onto a jib the board meets at a fair angle, or
        /// crash on one met square, or crossed from the snow below its top. True when it locked or crashed.
        /// </summary>
        public static bool Catch(Rider r, double px, double py, double pz)
        {
            var jibs = r.Jibs;
            var g = r.Rail;
            if (jibs == null || g.Jib != null || r.Crashed > 0) return false;
            if (g.AgainT > 0) g.AgainT -= Tuning.Step;
            double h = Geom2D.Length(r.Vx, r.Vy);
            if (!(h > 0.5)) return false;
            var tune = GrindTune.For(r.JumpMode);
            foreach (var j in jibs)
            {
                if (!(r.X >= j.MinX && r.X <= j.MaxX && r.Y >= j.MinY && r.Y <= j.MaxY)) continue;
                if (j == g.Left && g.AgainT > 0) continue;
                j.Local(r.X, r.Y, out double s, out double t);
                if (s < 0 || s > j.PlanLength) continue;
                double top = j.TopAt(s, out _), dz = r.Z - top;
                double along = (r.Vx * Math.Sin(j.Heading) + r.Vy * Math.Cos(j.Heading)) / h;
                double angle = Math.Acos(Math.Min(1, Math.Abs(along)));
                bool meets = dz >= -CatchBelow && dz <= CatchAbove && r.Vz < 0.5;
                if (meets && Math.Abs(t) <= j.HalfTop + tune.Radius && angle <= tune.Angle)
                {
                    Lock(r, j, s, t, Geom2D.Sign(along));
                    return true;
                }
                bool square = meets && !r.OnGround && r.Vz < 0 && Math.Abs(t) <= j.HalfTop + HangUp;
                j.Local(px, py, out double s0, out double t0);
                bool crossed = r.OnGround && s > JibShape.StandIn / 2 && Math.Sign(t0) != Math.Sign(t) && top - r.Z > CrossOver;
                if (square || crossed)
                {
                    r.Crash(1.3, CrashLoss, FallReason.Rail);
                    return true;
                }
            }
            return false;
        }

        /// <summary>onto `j` at (s, t) travelling `dir` along it: 50-50 or boardslide by the board's angle to the line</summary>
        static void Lock(Rider r, JibShape j, double s, double t, int dir)
        {
            var g = r.Rail;
            if (dir == 0) dir = 1;
            j.TopAt(s, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            double speed = Math.Abs((r.Vx * ux + r.Vy * uy) * c + r.Vz * k * c);
            bool fromAir = !r.OnGround;
            double flipOff = Math.Abs(((r.Flip % (Math.PI * 2)) + Math.PI * 3) % (Math.PI * 2) - Math.PI);
            g.From = fromAir ? Tricks.SpinName(r.Spin, r.ToeSign) : "";
            double travel = Math.Atan2(ux * dir, uy * dir);
            double a = RiderMath.Wrap(r.Heading - travel);
            if (Math.Abs(a) > Math.PI / 2 && r.Discipline == Discipline.Board) { r.TurnRound(); a = RiderMath.Wrap(a + Math.PI); }
            g.Jib = j; g.S = s; g.T = t; g.Dir = dir; g.Speed = speed; g.Time = 0; g.Distance = 0;
            g.Balance = 0; g.Corr = 0; g.DriftSign = r.Rng.next() < 0.5 ? -1 : 1;
            g.Style = Math.Abs(a) < Math.PI / 4 ? GrindStyle.FiftyFifty : GrindStyle.Boardslide;
            r.Heading = travel; r.TravelYaw = travel;
            r.BrakeAmt = g.Style == GrindStyle.Boardslide ? 1 : 0;
            r.BrakeSide = g.Style == GrindStyle.Boardslide ? Math.Sign(a) : 0;
            r.BrakeGamma = StopGamma; r.BrakeMod = 0; r.BrakePsi = 0; r.BrakeAcc = 0; r.Scrape = 0; r.Slip = 0; r.Skid = 0;
            r.Edge = 0; r.EdgeTarget = 0; r.LateralG = 0; r.TurnRate = 0; r.TurnRadius = double.PositiveInfinity; r.CarveAcc = 0;
            r.LandingShock = fromAir ? Math.Min(1, Math.Max(0, -r.Vz) / 12) : 0;
            r.OnGround = true; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
            r.EndLatePop();
            Brake.PoseBoard(r);
            Place(r);
            if (flipOff > FlipCrash) { r.DropGrind(); r.Crash(1.3, CrashLoss, FallReason.Rail); } // mid-flip onto steel
        }

        /// <summary>One step on the jib: balance, a pop, then the slide along it and off an end.</summary>
        public static void Step(Rider r, double dt, Input input)
        {
            var g = r.Rail;
            var j = g.Jib;
            g.Time += dt;
            if (Balance(r, g, dt, input))
            {
                Leave(r, GrindExit.Side, Math.Sign(g.Balance));
                return;
            }
            double top = j.TopAt(Math.Max(0, Math.Min(j.PlanLength, g.S)), out double k0);
            RailNormal(r, j, k0); // the pop leaves off the rail, not the snow under it
            if (Jumps.Jump(r, dt, input, r.Normal, top, keepCoil: true))
            {
                Leave(r, GrindExit.Pop, 0);
                return;
            }
            j.TopAt(g.S, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), tz = k * g.Dir * c;
            double mu = j.Type == JibType.Rail ? RailMu : BoxMu;
            double aero = FeelFor(r.Discipline).Aero;
            g.Speed += (-G * tz - mu * G * c - aero * g.Speed * g.Speed) * dt;
            if (g.Speed <= 0)
            {
                g.Speed = 0;
                Leave(r, GrindExit.Side, g.Balance != 0 ? Math.Sign(g.Balance) : g.DriftSign); // stalled: off the side it leans to
                return;
            }
            double ds = g.Speed * c * dt;
            g.S += ds * g.Dir;
            g.Distance += g.Speed * dt;
            g.T *= Math.Exp(-dt * SnapRate);
            Place(r);
            r.Distance += ds;
            if (g.S < 0 || g.S > j.PlanLength) Leave(r, GrindExit.End, 0);
        }

        /// <summary>the rider on the line at the grind's place, moving along it; the board tipped with the balance</summary>
        static void Place(Rider r)
        {
            var g = r.Rail;
            var j = g.Jib;
            double sc = Math.Max(0, Math.Min(j.PlanLength, g.S));
            double top = j.TopAt(sc, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            j.Point(g.S, g.T, out double x, out double y);
            r.X = x; r.Y = y; r.Z = top;
            double v = g.Speed * g.Dir * c;
            r.Vx = ux * v; r.Vy = uy * v; r.Vz = k * v;
            r.Speed = Math.Abs(v);
            r.MaxSpeed = Math.Max(r.MaxSpeed, r.Speed);
            RailNormal(r, j, k);
            r.SlopeDeg = Math.Atan(Math.Abs(k)) / D2R;
            double tip = g.Balance * BalanceTip;
            if (g.Style == GrindStyle.FiftyFifty) { r.Edge = tip; r.EdgeTarget = tip; }
            else r.BrakePsi = tip * r.BrakeSide;
            Brake.PoseBoard(r);
        }

        /// <summary>the rider's normal: the rail's, square to it in the vertical plane through its line (grade `k`)</summary>
        static void RailNormal(Rider r, JibShape j, double k)
        {
            double nl = Math.Sqrt(1 + k * k);
            r.Normal[0] = -k * Math.Sin(j.Heading) / nl; r.Normal[1] = -k * Math.Cos(j.Heading) / nl; r.Normal[2] = 1 / nl;
        }

        /// <summary>
        /// The balance across the jib on the press meter's numbers (Settings > Press balance; Off never tips): a drift to
        /// one side growing the longer the grind and the faster, a runaway off centre, the steer pushing back. True when
        /// it has tipped past a side.
        /// </summary>
        static bool Balance(Rider r, GrindState g, double dt, Input input)
        {
            if (r.PressMode == PressMode.Off) { g.Balance = 0; return false; }
            var (e, u) = PbLevel(r.PressMode);
            double hold = 1 + PbHoldMax * (1 - Math.Exp(-g.Time / PbHoldT));
            double drift = PbDrift * e * hold * (1 + PbSpeed * g.Speed) * g.DriftSign;
            double runaway = PbUnstable * u * hold * g.Balance;
            g.Corr += (Math.Max(-1, Math.Min(1, input.Steer)) - g.Corr) * Math.Min(1, dt / PbShiftT);
            double corr = g.Corr * Math.Max(PbCorrect, PbCorrectOver * (Math.Abs(drift) + Math.Abs(runaway)));
            g.Balance += (drift + runaway + corr) / PressRange * dt;
            return Math.Abs(g.Balance) >= 1;
        }

        /// <summary>off the jib into the air with its speed along it; `side` (+1 right of travel, -1 left) tips off sideways</summary>
        static void Leave(Rider r, GrindExit how, double side)
        {
            var g = r.Rail;
            var j = g.Jib;
            if (how == GrindExit.Side && side != 0)
            {
                double rx = Math.Cos(j.Heading) * g.Dir, ry = -Math.Sin(j.Heading) * g.Dir; // the travel's right
                r.Vx += rx * side * TipOff; r.Vy += ry * side * TipOff;
            }
            if (how != GrindExit.Pop)
            {
                // off a side the steer was still balancing: it does not spin the rider at once
                r.LeaveSnow(how == GrindExit.Side ? LateOpen : LateAtOnce, Math.Abs(r.Lean) > 0.5);
                r.Z += 0.02;
            }
            r.Edge = 0; r.EdgeTarget = 0; r.BrakePsi = 0;
            r.RaiseGrindEnded(new GrindEnded(g.Style, how, r.Switch, g.Distance, g.Time, g.From, j.Type));
            g.Jib = null; g.Left = j; g.AgainT = Again; g.Balance = 0;
        }

        /// <summary>"Backside 180 to switch 50-50", "Boardslide"</summary>
        public static string Name(in GrindEnded e)
        {
            string style = e.Style == GrindStyle.FiftyFifty ? "50-50" : "boardslide";
            string name = (e.Switch ? "switch " : "") + style;
            name = e.From.Length > 0 ? e.From + " to " + name : name;
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }
    }
}
