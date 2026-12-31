using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A trigger that turns the board on a jib: how deep it is now and for how long it has been down (s), and whether it is
    /// meant for the jib and not for the tuck or brake he came in with
    /// </summary>
    public struct Squeeze
    {
        public double Depth, Time;
        public bool Live;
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
        /// <summary>how far under the top a late catch still is (m, negative), eased out with the snap</summary>
        public double Drop;
        /// <summary>
        /// a jump held since the snow, and that he came on with it, so letting it go at once is his hop onto the jib
        /// (<see cref="RailAim.LateHop"/>)
        /// </summary>
        public bool Held, Charged;
        /// <summary>the climb left of a late hop (m/s), and whether it has him over the top</summary>
        public double Lift;
        public bool Lifted => Drop > 0;
        /// <summary>
        /// a slide's stance, and the side of the travel (+1 right) its leading end points to, both as it began: past 90 degrees
        /// the turn round flips them, for the same slide
        /// </summary>
        public bool CameSwitch;
        public double Front;
        /// <summary>the <see cref="Grind.Severity"/> of a tip-off, waiting for its landing; 0 for none</summary>
        public double TipOff;
        /// <summary>how long the nose and the tail have been pressed on it (s)</summary>
        public double NoseT, TailT;
        /// <summary>
        /// -1 where the board came round past 90 degrees: the press keys keep the ends he pressed with, until he lets go in line or
        /// lands; else 1
        /// </summary>
        public double KeySide = 1;
        /// <summary>the player has turned the board for this jib (<see cref="RailTurn"/>), and how fast it turns (rad/s, + right)</summary>
        public bool Asked;
        public double Rate;
        /// <summary>a swing he carried on from the snow goes back in line, as it would there, until he asks with a trigger</summary>
        public bool Homing;
        /// <summary>the half turns the board has come round since it was along his travel (+ right)</summary>
        public int Halves;
        /// <summary>it is a recorded grind shown on him, not one he rides: the game does not slow for it</summary>
        public bool Shown;
        /// <summary>counts up at every 90 degrees it passes</summary>
        public int Quarters;
        /// <summary>he left the last jib with the board turned or turning, and lands as it is</summary>
        public bool Crooked;
        /// <summary>the time it has been across this jib, and held there and not on its way round (s)</summary>
        public double AcrossT, HeldT;
        /// <summary>how long it has been on its way there, not half of it yet (s)</summary>
        public double TurningT;
        /// <summary>he came onto it riding switch</summary>
        public bool OnSwitch;
        /// <summary>how far into <see cref="Grind.TimeScale"/>'s slowing he is (0 to 1): it outlives the grind, to ease out</summary>
        public double Slowed;
        /// <summary>the two triggers that turn it, and whether he has let go of jump on his way to the jib, so they do</summary>
        public Squeeze ToLeft, ToRight;
        public bool Hopped;
        /// <summary>the rider's step on which he was last coming onto a jib, and riding at one on the snow</summary>
        public int BoundAt = -1, HeadedAt = -1;
        public bool Bound(Rider r) => BoundAt == r.Steps;
        /// <summary>the jib he was coming onto then, the time until he is on it and the time he will have on it (s)</summary>
        public JibShape Next;
        public double NextIn, NextFor;
        /// <summary>as <see cref="Bound"/> between frames, when the last step is already counted</summary>
        public bool Coming(Rider r) => Next != null && BoundAt == r.Steps - 1;

        public void Clear()
        {
            Jib = null; Left = null; AgainT = 0; Balance = 0; TipOff = 0; NoseT = TailT = AcrossT = HeldT = TurningT = Rate = 0; KeySide = 1;
            Asked = Hopped = Homing = Crooked = false; Halves = 0; ToLeft = ToRight = default; BoundAt = HeadedAt = -1; Next = null; Held = Charged = false; Lift = 0; Drop = 0;
        }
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
        /// <summary>
        /// the speeds between which a board across the jib starts to bite (<see cref="GrindTune.Bite"/>, m/s): from the lower,
        /// what drag there always was still carries him over the longest rail or box a pack has (15 m, level)
        /// </summary>
        const double BiteFrom = 7, BiteFull = 10;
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
        /// <summary>a landing this far off balance (or more) also sets which way the drift goes</summary>
        const double DriftFrom = 0.05;
        /// <summary>the <see cref="Severity"/> that costs a sketchy landing, and the one that is a fall</summary>
        public const double SketchyAt = 0.5, FallAt = 1;
        /// <summary>the speed along the jib at which a tip-off costs in full (m/s); slower ones cost less</summary>
        const double FullCost = 6;
        /// <summary>how long the slowing takes to come in and to go once he is off (s of the ride), and its most (a share)</summary>
        const double SlowIn = 0.1, SlowOut = 0.25, SlowMost = 0.8;
        /// <summary>a slide held this long is one, on his way round to a half turn (s)</summary>
        const double HeldLeast = 0.15;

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
            var tune = r.GrindTune;
            foreach (var j in jibs)
            {
                if (!(r.X >= j.MinX && r.X <= j.MaxX && r.Y >= j.MinY && r.Y <= j.MaxY)) continue;
                if (j == g.Left && g.AgainT > 0) continue;
                j.Local(r.X, r.Y, out double s, out double t);
                if (s < 0 || s > j.PlanLength) continue;
                double top = j.TopAt(s, out double k), dz = r.Z - top;
                double along = (r.Vx * Math.Sin(j.Heading) + r.Vy * Math.Cos(j.Heading)) / h;
                double angle = Math.Acos(Math.Min(1, Math.Abs(along)));
                // climbing in the air he is still on his way over it; on a steep run-up he rides on climbing
                bool meets = dz >= -CatchBelow && dz <= CatchAbove && (r.Vz < 0.5 || r.OnGround && RailAim.Helps(r));
                double reach = j.HalfTop + tune.Radius, flat = Flat(r, j);
                // past the snap's window: caught late if he fell from over the top, not if he hopped beside it
                double fall = r.Vz - k * along * h;
                bool late = !r.OnGround && dz < -CatchBelow && dz >= -CatchBelow - tune.Low && fall < 0 && fall * fall >= -2 * G * dz;
                if ((meets && Math.Abs(t) <= reach || late && Math.Abs(t) <= reach + tune.Wide) && angle <= tune.Angle)
                {
                    Lock(r, j, s, t, Geom2D.Sign(along), late);
                    return true;
                }
                bool square = meets && !r.OnGround && r.Vz < 0 && Math.Abs(t) <= j.HalfTop + HangUp;
                j.Local(px, py, out double s0, out double t0);
                bool side = flat > 0 && Math.Abs(t0) >= j.HalfTop && Math.Abs(t) < j.HalfTop; // into a wide box's side
                bool crossed = r.OnGround && s > JibShape.StandIn / 2 && top - r.Z > CrossOver
                    && (side || Math.Sign(t0) != Math.Sign(t));
                if (square || crossed)
                {
                    r.Crash(1.3, CrashLoss, FallReason.Rail);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// onto `j` at (s, t) travelling `dir` along it: 50-50 or boardslide by the board's angle to the line, off balance by
        /// where he landed and how fast he was moving across
        /// </summary>
        static void Lock(Rider r, JibShape j, double s, double t, int dir, bool late)
        {
            var g = r.Rail;
            if (dir == 0) dir = 1;
            j.TopAt(s, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            double speed = Math.Abs((r.Vx * ux + r.Vy * uy) * c + r.Vz * k * c);
            bool fromAir = !r.OnGround;
            double flipOff = Math.Abs(((r.Flip % (Math.PI * 2)) + Math.PI * 3) % (Math.PI * 2) - Math.PI);
            double toe = r.ToeSign;
            bool butter = Butter.Onto(r);
            double travel = Math.Atan2(ux * dir, uy * dir);
            double a = RiderMath.Wrap(r.Heading - travel);
            g.CameSwitch = r.Switch; g.Front = Math.Sign(a);
            if (Math.Abs(a) > Math.PI / 2 && r.Discipline == Discipline.Board) { r.TurnRound(); a = RiderMath.Wrap(a + Math.PI); }
            g.Jib = j; g.S = s; g.T = t; g.Dir = dir; g.Speed = speed; g.Time = 0; g.Distance = 0; g.AcrossT = g.HeldT = g.TurningT = 0;
            g.Corr = r.LeanRate = 0; g.TipOff = 0; g.Drop = late ? r.Z - j.TopAt(s, out _) : 0;
            g.Lift = 0; g.Charged = g.Held; g.Held = false;
            var tune = r.GrindTune;
            double across = r.Vx * uy - r.Vy * ux;
            double flat = Flat(r, j), past = t - Math.Max(-flat, Math.Min(flat, t));
            g.Balance = dir * (tune.Offset * past / (j.HalfTop - flat + tune.Radius)
                + tune.Across * across + (late ? tune.Late * Math.Sign(t) : 0));
            g.DriftSign = r.Rng.next() < 0.5 ? -1 : 1;
            if (Math.Abs(g.Balance) > (BalanceTask.On(r) ? 0 : DriftFrom)) g.DriftSign = Math.Sign(g.Balance); // the same landing rides the same
            // spun across, or swung across by the ask or the brake as he rode on
            bool spun = Math.Abs(a) >= Math.PI / 4, swung = !spun && RailAim.Helps(r) && r.BrakeAmt > 0 && r.BrakeGamma > 0;
            bool slide = spun || swung && r.BrakeAmt >= 0.5;
            if (swung) { g.CameSwitch = r.Switch; g.Front = r.BrakeSide; }
            bool his = swung && g.Asked;
            if (!his) { g.Halves = 0; g.Rate = 0; }
            g.Asked = his; g.Crooked = false;
            g.Homing = swung && !his && !butter; // the snow's swing, and nothing holds it here
            g.OnSwitch = slide && !swung ? g.CameSwitch : r.Switch != (g.Halves % 2 != 0);
            g.Style = slide ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
            g.From = fromAir ? Tricks.SpinName(r.Spin, toe, spun) : "";
            r.Heading = travel; r.TravelYaw = travel;
            if (!swung) { r.BrakeAmt = spun ? 1 : 0; r.BrakeSide = spun ? Math.Sign(a) : 0; } // else the swing goes on
            StartPress(r, slide);
            r.BrakeGamma = StopGamma; r.BrakePsi = 0;
            if (!swung) r.BrakeMod = 0;
            r.BrakeAcc = 0; r.Scrape = 0; r.Slip = 0; r.Skid = 0;
            r.Edge = 0; r.EdgeTarget = 0; r.LateralG = 0; r.TurnRate = 0; r.TurnRadius = double.PositiveInfinity; r.CarveAcc = 0;
            r.LandingShock = fromAir ? Math.Min(1, Math.Max(0, -r.Vz) / 12) : 0;
            r.OnGround = true; r.AirTime = 0; r.Spin = 0; r.Flip = 0; r.FlipRate = 0; r.TuckDir = 0;
            r.EndLatePop();
            Brake.PoseBoard(r);
            Place(r);
            if (flipOff > FlipCrash) { r.Crash(1.3, CrashLoss, FallReason.Rail); r.DropGrind(); } // mid-flip onto steel
        }

        /// <summary>
        /// a press or load ridden onto the jib gives its balance to the grind's one meter; a press off the snow ends here and,
        /// still held, starts again on the jib
        /// </summary>
        static void StartPress(Rider r, bool slide)
        {
            var g = r.Rail;
            g.NoseT = g.TailT = 0;
            g.KeySide = OneMeter(r) && slide && g.CameSwitch != r.Switch || g.Halves % 2 != 0 ? -1 : 1;
            if (!OneMeter(r) || !r.Pressing) return;
            if (r.Loading) r.PressBalance = 0;
            else Press.EndPress(r, PressEnd.Clean);
        }

        /// <summary>how far across the jib the board scrapes it, 0 along it to 1 square; Arcade's slide never does</summary>
        public static double Scrape(Rider r) => r.Grinding && RailAim.Helps(r) ? Geom2D.SmoothStep(r.BrakeAmt, 0, 1) : 0;

        /// <summary>on a jib whose balance is also a press's (GrindTune.Press)</summary>
        public static bool OneMeter(Rider r) => r.Grinding && r.GrindTune.Press > 0;

        /// <summary>one step of a press held on the jib: how long, by the end he came on with</summary>
        internal static void HoldPress(Rider r, double dt)
        {
            var g = r.Rail;
            if (r.PressDir * g.KeySide > 0) g.NoseT += dt; else g.TailT += dt;
        }

        /// <summary>how many times as fast the balance runs for the press held now and the top under him; 1 with neither</summary>
        public static double Haste(Rider r) => Calm(r) *
            (OneMeter(r) && r.Pressing ? 1 + (r.GrindTune.Press - 1) * Math.Min(1, Math.Abs(r.Lean)) : 1);

        /// <summary>the side of the travel (+1 right, -1 left) a pressed slide's loaded end is on; 0 for anything else</summary>
        public static double LoadedSide(Rider r) =>
            OneMeter(r) && r.Pressing && r.Rail.Style == GrindStyle.Boardslide ? r.BrakeSide * r.PressDir : 0;

        /// <summary>
        /// the grind by what he did on it: a press or a nose or tail slide once an end was held half the way or
        /// <see cref="PressMinReport"/>, the longer held of the two
        /// </summary>
        static GrindStyle Ridden(GrindState g)
        {
            double least = Math.Min(PressMinReport, g.Time / 2), held = Math.Max(g.NoseT, g.TailT);
            bool slide = g.AcrossT > 0 && g.AcrossT >= least, nose = g.NoseT >= g.TailT;
            if (!(held > 0) || held < least) return slide ? GrindStyle.Boardslide : GrindStyle.FiftyFifty;
            if (slide) return nose ? GrindStyle.Noseslide : GrindStyle.Tailslide;
            return nose ? GrindStyle.NosePress : GrindStyle.TailPress;
        }

        /// <summary>One step on the jib: balance, a pop, then the slide along it and off an end.</summary>
        public static void Step(Rider r, double dt, Input input)
        {
            var g = r.Rail;
            var j = g.Jib;
            g.Time += dt;
            RailTurn.Step(r, dt, input);
            if (g.Style == GrindStyle.Boardslide) g.AcrossT += dt;
            if (Balance(r, g, dt, input))
            {
                r.LoseBalance(true, g.Balance, Tipping.Side(r, Math.Sign(g.Balance)));
                Leave(r, GrindExit.Side, Math.Sign(g.Balance));
                return;
            }
            double top = j.TopAt(Math.Max(0, Math.Min(j.PlanLength, g.S)), out double k0);
            RailNormal(r, j, k0); // the pop leaves off the rail, not the snow under it
            bool again = RailAim.LateSpin(r, input);
            if (!RailAim.LateHop(r, input) && Jumps.Jump(r, dt, input, r.Normal, top, keepCoil: true))
            {
                Leave(r, GrindExit.Pop, 0, again);
                return;
            }
            j.TopAt(g.S, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), tz = k * g.Dir * c;
            double bite = r.GrindTune.Bite * Scrape(r) * Geom2D.SmoothStep(g.Speed, BiteFrom, BiteFull);
            double mu = g.Lifted ? 0 : (j.Type == JibType.Rail ? RailMu : BoxMu) + bite;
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
            double snap = Math.Exp(-dt * r.GrindTune.Snap);
            double flat = Flat(r, j), rest = Math.Max(-flat, Math.Min(flat, g.T));
            g.T = rest + (g.T - rest) * snap;
            if (g.Lift != 0)
            {
                g.Drop += (g.Lift - G * dt / 2) * dt;
                g.Lift -= G * dt;
                if (g.Drop <= 0) { g.Drop = 0; g.Lift = 0; }
            }
            else g.Drop *= snap;
            Place(r);
            r.Distance += ds;
            if (g.S < 0 || g.S > j.PlanLength) Leave(r, GrindExit.End, 0);
        }

        /// <summary>
        /// what a wide top gives him: room off the middle (<see cref="JibShape.FlatHalf"/>) and a slower balance
        /// (<see cref="JibShape.Calm"/>). Arcade keeps one feel for every jib.
        /// </summary>
        static double Flat(Rider r, JibShape j) => RailAim.Helps(r) ? j.FlatHalf : 0;
        static double Calm(Rider r) => r.Grinding && RailAim.Helps(r) ? r.Rail.Jib.Calm : 1;

        /// <summary>how far right of the middle he is (m): on a wide top the last of the balance takes him to its edge</summary>
        static double Across(Rider r, GrindState g)
        {
            if (Flat(r, g.Jib) == 0) return g.T;
            double u = Math.Max(0, 2 * Math.Abs(g.Balance) - 1), go = Math.Min(1, u * u * (3 - 2 * u));
            return g.T + (Math.Sign(g.Balance) * g.Dir * g.Jib.HalfTop - g.T) * go;
        }

        /// <summary>the rider on the line at the grind's place, moving along it; the board tipped with the balance</summary>
        static void Place(Rider r)
        {
            var g = r.Rail;
            var j = g.Jib;
            double sc = Math.Max(0, Math.Min(j.PlanLength, g.S));
            double top = j.TopAt(sc, out double k);
            double c = 1 / Math.Sqrt(1 + k * k), ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            j.Point(g.S, Across(r, g), out double x, out double y);
            r.X = x; r.Y = y; r.Z = top + g.Drop;
            double v = g.Speed * g.Dir * c;
            r.Vx = ux * v; r.Vy = uy * v; r.Vz = k * v;
            r.Speed = Math.Abs(v);
            r.MaxSpeed = Math.Max(r.MaxSpeed, r.Speed);
            RailNormal(r, j, k);
            r.SlopeDeg = Math.Atan(Math.Abs(k)) / D2R;
            double tip = g.Balance * BalanceTip * Calm(r); // flat on a wide box
            r.Edge = r.EdgeTarget = tip * (1 - r.BrakeAmt);
            r.BrakePsi = tip * r.BrakeSide;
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
        /// one side growing the longer the grind and the faster, a runaway off centre, the steer pushing back. Both ease in
        /// after the lock (GrindTune.Ease). A press quickens both, and in a slide its weight sets the side while it is held.
        /// True when it has tipped past a side.
        /// </summary>
        static bool Balance(Rider r, GrindState g, double dt, Input input)
        {
            if (r.PressMode == PressMode.Off) { g.Balance = 0; return false; }
            var (e, u) = PbLevel(r.PressMode);
            double hold = 1 + PbHoldMax * (1 - Math.Exp(-g.Time / PbHoldT));
            double ease = r.GrindTune.Ease, beat = (ease > 0 ? Math.Min(1, g.Time / ease) : 1) * BalanceTask.Haste(r);
            double side = LoadedSide(r);
            double drift = beat * PbDrift * e * hold * (1 + PbSpeed * g.Speed) * (side != 0 ? side : g.DriftSign);
            double runaway = beat * PbUnstable * u * hold * g.Balance;
            g.Corr = BalanceWeight.Lean(r, g.Corr, input.Steer, dt);
            double corr = BalanceWeight.Pull(r, g.Corr, Math.Abs(drift) + Math.Abs(runaway));
            g.Balance += (drift + runaway + corr) / PressRange * dt + BalanceTask.Kink(r, side != 0 ? side : g.DriftSign, dt);
            return Math.Abs(g.Balance) >= 1;
        }

        /// <summary>
        /// off the jib into the air with its speed along it; `side` (+1 right of travel, -1 left) tips off sideways. `again`: a
        /// late hop onto it, so this was no grind yet and the jib may catch him at once
        /// </summary>
        static void Leave(Rider r, GrindExit how, double side, bool again = false)
        {
            var g = r.Rail;
            var j = g.Jib;
            g.TipOff = how == GrindExit.Side ? Severity(r, side) : 0;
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
                // a jump let go just past the end pops as off it; Press balance Off keeps the plain grind
                if (how == GrindExit.End && r.PressMode != PressMode.Off) r.LatePop.Open(r.AirTune.Pop, r.Normal);
            }
            r.Edge = 0; r.EdgeTarget = 0; r.BrakePsi = 0;
            int turned = RailTurn.Degrees(r);
            // a load popped late off the end is worth what it was here; the light end's sign, so back on the snow it cannot slam
            if (how == GrindExit.End && r.Loading && OneMeter(r)) r.PressBalance = -Math.Abs(g.Balance) * r.PressDir;
            var ridden = Ridden(g);
            bool slid = ridden == GrindStyle.Boardslide || ridden == GrindStyle.Noseslide || ridden == GrindStyle.Tailslide;
            // a half turn is a slide's way out only if he held the slide; else it is the trick
            if (turned >= 180 && g.HeldT < HeldLeast) ridden = GrindStyle.FiftyFifty;
            bool sw = slid && turned < 180 ? g.CameSwitch : RailAim.Helps(r) ? g.OnSwitch : r.Switch;
            if (!again) r.RaiseGrindEnded(new GrindEnded(ridden, how, sw, g.Distance, g.Time, g.From, j.Type, turned));
            // tipped off a side he gathers the board under him; any other way he lands it as it is
            if (how != GrindExit.Side && RailAim.Helps(r)) RailTurn.Leave(r); else g.Rate = 0;
            g.Halves = 0;
            g.Jib = null; g.Left = j; g.AgainT = again ? 0 : Again; g.Balance = 0;
        }

        /// <summary>
        /// What tipping off to `side` (+1 right of the travel, -1 left) costs at the landing, by the trick and the way he goes:
        /// under <see cref="SketchyAt"/> nothing, a fall from <see cref="FallAt"/>. The same mistake always costs the same.
        /// </summary>
        public static double Severity(Rider r, double side)
        {
            var g = r.Rail;
            var t = r.GrindTune;
            bool slide = g.Style == GrindStyle.Boardslide;
            double cost = slide ? t.Slide : 0;
            if (OneMeter(r) && r.Pressing && (!slide || side == LoadedSide(r))) cost += t.End;
            if (r.Discipline == Discipline.Board)
            {
                // the blind side: a 50-50 lost over the heel edge, or a slide with the heel edge leading
                if ((slide ? -r.BrakeSide : side) * r.ToeSign < 0) cost += t.Heel;
                if (slide && side * g.Front < 0) cost += t.Back;
                if (slide ? g.CameSwitch : r.Switch) cost += t.Switch;
            }
            return cost * Math.Min(1, g.Speed / FullCost);
        }

        /// <summary>
        /// Where the balance has taken the rider's weight, in the board's frame, as far as the tune shows it: `across` + to the
        /// board's right, `along` + to its nose. Both 0 off a jib.
        /// </summary>
        public static void Weight(Rider r, out double across, out double along)
        {
            double b = r.Grinding ? r.Rail.Balance * r.GrindTune.Cue : 0, a = r.BoardYaw - r.TravelYaw;
            across = b * Math.Cos(a);
            along = b * Math.Sin(a);
        }

        /// <summary>
        /// How fast the game runs: slower by <see cref="Slowing"/> from the lock till he leaves the jib in any way, eased in and out
        /// on the ride's own clock.
        /// </summary>
        public static double TimeScale(Rider r) => 1 - Slowing(r) * Geom2D.SmoothStep(r.Rail.Slowed, 0, 1);

        /// <summary>the share of its speed the game loses on a jib (GrindTune.Slow)</summary>
        public static double Slowing(Rider r) => Math.Min(SlowMost, r.GrindTune.Slow);

        /// <summary>one step of the slowing on its way in or out, whatever he does</summary>
        internal static void EaseSlow(GrindState g, double dt) =>
            g.Slowed = Math.Max(0, Math.Min(1, g.Slowed + (g.Jib != null ? dt / SlowIn : -dt / SlowOut)));

        /// <summary>"Backside 180 to switch 50-50", "Switch tailslide", "Boardslide to switch", "Surface 360"</summary>
        public static string Name(in GrindEnded e)
        {
            string style = e.Style switch
            {
                GrindStyle.Boardslide => "boardslide",
                GrindStyle.NosePress => "nose press",
                GrindStyle.TailPress => "tail press",
                GrindStyle.Noseslide => "noseslide",
                GrindStyle.Tailslide => "tailslide",
                _ => "50-50",
            };
            if (e.Turned > 180 || e.Turned == 180 && e.Style == GrindStyle.FiftyFifty) style = "surface " + e.Turned;
            else if (e.Turned == 180) style += e.Switch ? " to regular" : " to switch";
            string name = (e.Switch ? "switch " : "") + style;
            name = e.From.Length > 0 ? e.From + " to " + name : name;
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }
    }
}
