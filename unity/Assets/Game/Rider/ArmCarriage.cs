using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>How the snowboarder carries the arms when nothing calls for balance (the raise to the pose's arms covers that)</summary>
    public enum Carriage { Low, Back, Wide }

    /// <summary>What the ride asks of the arms this frame (<see cref="ArmCarriage.Demand"/>)</summary>
    public struct ArmLoad
    {
        /// <summary>the body's drawn lean and the sim's incline a moment ahead (rad), and the turn's load (g)</summary>
        public double Lean, LeanAhead, LateralG;
        /// <summary>the change of speed (m/s^2)</summary>
        public double SpeedChange;
        /// <summary>a landing's weight, the bumps under the board and the most of charge, squat, brake and balancing (each 0 to 1)</summary>
        public double Shock, Bump, Held;
        public bool OnGround, Pressing;
    }

    /// <summary>One arm's draw: how it moves to a carriage and how it rises, and the few degrees it is held off the plan</summary>
    public struct ArmDraw
    {
        /// <summary>the move's critically damped lag (s), and how long this arm waits before it starts (s)</summary>
        public double MoveLag, MoveDelay;
        /// <summary>the scale on the raise's lags</summary>
        public double RiseScale;
        /// <summary>offsets (deg): the shoulder's swing forward and spread out, the elbow's bend</summary>
        public double SwingDeg, SpreadDeg, ElbowDeg;
        /// <summary>how far this raise goes toward the pose's arms (0 to 1), so no two turns lift the arms the same</summary>
        public double Reach;
        /// <summary>behind the back: the hand's offsets up the back and across it toward the other side (m)</summary>
        public double BackUp, BackAcross;
    }

    /// <summary>
    /// Chooses the snowboarder's arm carriage from the ride (the T flat out, low at the sides cruising, hands behind the
    /// back on a calm glide or now and then in a straight tuck) and draws each arm's timing and shape on every move, raise
    /// and tuck, so the arms never mirror and no raise repeats the last. A draw is seeded by where on the hill it happens,
    /// so a replay, a ghost and a still draw the same arms at the same place. A good rider keeps a quiet upper body: an
    /// ordinary turn lifts the arms only part way, and only a hard carve, the bumps, a landing, a jolt of speed or the air
    /// call them all the way out.
    /// </summary>
    public sealed class ArmCarriage
    {
        public const int Left = 0, Right = 1;

        /// <summary>
        /// speed bands (m/s). The T is flat out: a board runs straight to about 19 m/s on a 12 degree green and 25 on a
        /// 20 degree blue (g sin(slope) against Tuning.FeelBoard's 0.0055 v^2 and groomed snow's 0.07 m/s^2), well over
        /// snowboarders' measured mean of 10.8 m/s, SD 3.1 (Shealy, Ettlinger and Johnson 2005). The glide is a SD under it.
        /// </summary>
        const double WideIn = 18, WideOut = 16, BackIn = 6, BackOut = 7.5, BackMin = 1.5;
        /// <summary>the demand that is calm, how long calm before the hands go behind, and the demand that stirs a carriage</summary>
        const double Calm = 0.1, CalmHold = 1.5, Stir = 0.3;
        /// <summary>the least time (s) a carriage is held, longer than any arm's wait, so a move always starts from a settled one</summary>
        const double Hold = 1;
        /// <summary>a raise starts when the demand passes the arms by RiseStart, and ends once they come within RiseEnd</summary>
        const double RiseStart = 0.1, RiseEnd = 0.02;
        /// <summary>the share of glides with only one hand behind the back</summary>
        const double OneHandShare = 0.35;
        /// <summary>
        /// a straight tuck (m/s): the hands go behind the back from TuckBackIn after CalmHold of calm, in TuckBackShare of
        /// tucks (drawn as the tuck starts), and come out under TuckBackOut or when the ride stirs. A long straight run-out
        /// is where riders do it; most tucks keep the fists forward
        /// </summary>
        const double TuckBackIn = 12, TuckBackOut = 10, TuckBackShare = 0.4;
        /// <summary>a tuck's shape draw over a move's: one tuck holds the fists high and close, the next low and wide</summary>
        const double TuckJitter = 2.5;
        /// <summary>a raise's reach toward the pose's arms</summary>
        const double ReachMin = 0.6;
        /// <summary>behind the back: how far (m) the hand's place is drawn up or down the back, and across it</summary>
        const double BackUpJitter = 0.04, BackAcrossJitter = 0.03;
        const double MoveLagMin = 0.35, MoveLagMax = 0.7, DelayMin = 0.05, DelayMax = 0.3;
        const double RiseScaleMin = 0.8, RiseScaleMax = 1.3, ShoulderJitter = 6, ElbowJitter = 10;
        /// <summary>the draw's cell (m): a replay or ghost passes the same spot within a frame's travel</summary>
        const double Cell = 1;
        const uint MoveKind = 1, RiseKind = 2, TuckKind = 3;
        /// <summary>
        /// an ordinary turn's share of the raise: its lean (rad) and load (g) take the arms TurnShare of the way; a hard
        /// carve's (from the deep pose's lean to RiderView's LEAN_MAX, and the stills' deep and hard carve loads) the rest
        /// </summary>
        const double TurnShare = 0.5, LeanFrom = 0.15, LeanFull = 0.6, LoadFrom = 0.2, LoadFull = 0.9;
        const double HardLeanFrom = 0.75, HardLeanFull = 1.05, HardLoadFrom = 1.5, HardLoadFull = 2.5;
        /// <summary>
        /// the edge's share between the arms (the rig's left arm leads): toeside the lead hand points into the turn and the
        /// rear one stays lower by RearToeDrop; heelside the rear hand comes forward over the toes and the lead one by
        /// LeadHeelDrop less. Taste calls
        /// </summary>
        const double RearToeDrop = 0.35, LeadHeelDrop = 0.2;
        /// <summary>
        /// the arms' slow drift (deg) off their place, keyed to the place on the hill so a replay drifts the same: two waves
        /// of NoiseWaveA and NoiseWaveB m, about 0.3 to 0.4 Hz at a cruising 10 m/s, and still when the rider stops
        /// </summary>
        const double NoiseDeg = 2, NoiseWaveA = 23, NoiseWaveB = 37;
        /// <summary>a landing's kick into the raise's velocity (1/s) at full weight, so the hands bounce up as the knees take it</summary>
        const double LandKick = 2.5;
        /// <summary>the speed change (m/s^2) and bumps that raise the arms from none to full</summary>
        const double AccFrom = 3, AccFull = 8, BumpFrom = 0.3, BumpFull = 0.8;

        readonly Rng _rng = new Rng();
        readonly ArmDraw[] _draws = new ArmDraw[2];
        Carriage _previous;
        double _since, _calm;
        bool _rising, _tuck, _tuckBack;

        public ArmCarriage() => Reset();

        /// <summary>the carriage chosen now</summary>
        public Carriage Rest { get; private set; }

        /// <summary>how many ways a tuck holds its arms (RiderArms' table), and the way this tuck does</summary>
        public const int TuckStyles = 4;
        public int TuckStyle { get; private set; }

        /// <summary>the arm alone behind the back on a one-handed glide, or -1 for both</summary>
        public int BackArm { get; private set; }

        /// <summary>this arm's current draw</summary>
        public ArmDraw Draw(int arm) => _draws[arm];

        /// <summary>
        /// how far this arm is raised toward the pose's arms (0 to 1): a tuck's own arms unless the hand is behind the back,
        /// otherwise the ride's demand times this raise's reach
        /// </summary>
        public double Need(int arm, double demand, bool tuck, double edge = 0) =>
            tuck && For(arm) != Carriage.Back ? 1 : Math.Min(1, demand * _draws[arm].Reach * EdgeShare(arm, edge));

        /// <summary>this arm's share of the raise on `edge` (<see cref="EdgeOf"/>): the lead or the rear arm a little lower</summary>
        public static double EdgeShare(int arm, double edge)
        {
            if (!double.IsFinite(edge)) return 1;
            double e = Math.Min(1, Math.Abs(edge));
            if (edge > 0) return arm == Left ? 1 : 1 - RearToeDrop * e;
            return arm == Left ? 1 - LeadHeelDrop * e : 1;
        }

        /// <summary>which edge the turn is on and how far into it (toeside +, heelside -; 0 running flat, to 1 at a full turn)</summary>
        public static double EdgeOf(in ArmLoad l)
        {
            double ahead = Finite(l.LeanAhead), lean = Math.Abs(ahead) > Math.Abs(l.Lean) ? ahead : Finite(l.Lean);
            return Math.Sign(lean) * Geom2D.SmoothStep(Math.Abs(lean), LeanFrom, LeanFull);
        }

        /// <summary>this arm's slow drift at (x, y) on the hill (deg): the shoulder's swing and spread, each within NoiseDeg</summary>
        public static (double swing, double spread) Drift(int arm, double x, double y)
        {
            double s = Finite(x + y), d = Finite(x - y), ph = arm == Left ? 0 : 2.1;
            double swing = 0.6 * Math.Sin(2 * Math.PI * s / NoiseWaveA + ph)
                + 0.4 * Math.Sin(2 * Math.PI * d / NoiseWaveB + 1.3 * ph);
            double spread = 0.6 * Math.Sin(2 * Math.PI * d / NoiseWaveA + 0.7 + ph)
                + 0.4 * Math.Sin(2 * Math.PI * s / NoiseWaveB + 2.4 + ph);
            return (NoiseDeg * swing, NoiseDeg * spread);
        }

        /// <summary>the kick (1/s) a landing of `shock` weight (0 to 1) gives this arm's raise, by this raise's own lag</summary>
        public double LandingKick(int arm, double shock) =>
            double.IsFinite(shock) && shock > 0 ? LandKick * Math.Min(1, shock) / _draws[arm].RiseScale : 0;

        /// <summary>where this arm is heading: the old carriage until its wait is over; Low for a one-handed glide's free hand</summary>
        public Carriage For(int arm)
        {
            var c = _since >= _draws[arm].MoveDelay ? Rest : _previous;
            return c == Carriage.Back && BackArm >= 0 && arm != BackArm ? Carriage.Low : c;
        }

        /// <summary>
        /// how much the ride calls for the arms (0 to 1): the most of what is going on, the turn read a moment ahead so the
        /// arms come out before the carve. A tuck is not a demand: <see cref="Need"/> holds its own arms
        /// </summary>
        public static double Demand(in ArmLoad l)
        {
            if (!l.OnGround || l.Pressing) return 1;
            double lean = Math.Max(Math.Abs(l.Lean), Finite(Math.Abs(l.LeanAhead))), g = Math.Abs(l.LateralG);
            double turn = Math.Max(Geom2D.SmoothStep(lean, LeanFrom, LeanFull), Geom2D.SmoothStep(g, LoadFrom, LoadFull));
            double hard = Math.Max(Geom2D.SmoothStep(lean, HardLeanFrom, HardLeanFull), Geom2D.SmoothStep(g, HardLoadFrom, HardLoadFull));
            double d = TurnShare * turn + (1 - TurnShare) * hard;
            d = Math.Max(d, Math.Max(Geom2D.SmoothStep(l.SpeedChange, AccFrom, AccFull), l.Shock));
            d = Math.Max(d, Geom2D.SmoothStep(l.Bump, BumpFrom, BumpFull));
            return Math.Max(d, Math.Min(1, l.Held));
        }

        /// <summary>back to the start: low at the sides, both arms on the plain draw</summary>
        public void Reset()
        {
            for (int a = 0; a < 2; a++) _draws[a] = new ArmDraw { MoveLag = 0.5, RiseScale = 1, Reach = 1 };
            BackArm = -1;
            TuckStyle = 0;
            _tuck = _tuckBack = false;
            Settle();
        }

        /// <summary>low at the sides at once (seated, or the crash pose); the get-up settles from there</summary>
        public void Settle()
        {
            Rest = _previous = Carriage.Low;
            _since = Hold;
            _calm = 0;
            _rising = false;
        }

        /// <summary>
        /// one frame at (x, y) on the hill (m): the speed (m/s), the ride's demand on the arms and how far they are raised now
        /// (each 0 to 1), and whether the rider tucks
        /// </summary>
        public void Step(double x, double y, double speed, double demand, double raised, bool onGround, bool tuck, double dt)
        {
            _since += dt;
            _calm = onGround && demand < Calm ? _calm + dt : 0;
            if (tuck && !_tuck) StartTuck(x, y);
            _tuck = tuck;
            var want = Choose(speed, demand, onGround);
            if (want != Rest && _since >= Hold) Move(want, x, y);
            if (!_rising && demand > raised + RiseStart)
            {
                _rising = true;
                Seed(x, y, RiseKind);
                for (int a = 0; a < 2; a++)
                {
                    _draws[a].RiseScale = Range(RiseScaleMin, RiseScaleMax);
                    _draws[a].Reach = Range(ReachMin, 1);
                    DrawShape(a, 1);
                }
            }
            else if (_rising && !(demand > raised + RiseEnd)) _rising = false;
        }

        /// <summary>a tuck draws whether this one takes the hands behind the back, and each arm's own fists</summary>
        void StartTuck(double x, double y)
        {
            Seed(x, y, TuckKind);
            _tuckBack = _rng.next() < TuckBackShare;
            // never the last tuck's way again: jitter round one pose still read as the same tuck
            TuckStyle = (TuckStyle + 1 + (int)(_rng.next() * (TuckStyles - 1))) % TuckStyles;
            for (int a = 0; a < 2; a++) DrawShape(a, TuckJitter);
        }

        /// <summary>in the air the carriage waits for the snow; a NaN speed or demand fails every band and gives Low</summary>
        Carriage Choose(double speed, double demand, bool onGround)
        {
            if (!onGround) return Rest;
            if (_tuck)
            {
                bool back = Rest == Carriage.Back
                    ? speed >= TuckBackOut && demand < Stir
                    : _tuckBack && speed >= TuckBackIn && _calm >= CalmHold;
                return back ? Carriage.Back : Carriage.Low;
            }
            bool wide = Rest == Carriage.Wide ? speed >= WideOut : speed >= WideIn && demand < Stir;
            if (wide) return Carriage.Wide;
            bool glide = speed >= BackMin && speed <= (Rest == Carriage.Back ? BackOut : BackIn);
            bool calm = Rest == Carriage.Back ? demand < Stir : _calm >= CalmHold;
            return glide && calm ? Carriage.Back : Carriage.Low;
        }

        void Move(Carriage to, double x, double y)
        {
            _previous = Rest;
            Rest = to;
            _since = 0;
            Seed(x, y, MoveKind);
            if (to == Carriage.Back) BackArm = _rng.next() < OneHandShare ? (_rng.next() < 0.5 ? Left : Right) : -1;
            int lead = _rng.next() < 0.5 ? Left : Right;
            for (int a = 0; a < 2; a++)
            {
                _draws[a].MoveLag = Range(MoveLagMin, MoveLagMax);
                _draws[a].MoveDelay = a == lead ? 0 : Range(DelayMin, DelayMax);
                _draws[a].BackUp = Range(-BackUpJitter, BackUpJitter);
                _draws[a].BackAcross = Range(-BackAcrossJitter, BackAcrossJitter);
                DrawShape(a, _tuck ? TuckJitter : 1);
            }
        }

        void DrawShape(int arm, double scale)
        {
            _draws[arm].SwingDeg = scale * Range(-ShoulderJitter, ShoulderJitter);
            _draws[arm].SpreadDeg = scale * Range(-ShoulderJitter, ShoulderJitter);
            _draws[arm].ElbowDeg = scale * Range(-ElbowJitter, ElbowJitter);
        }

        /// <summary>the draws from the cell at (x, y) and the kind of event (Teschner et al. 2003's spatial hash primes)</summary>
        void Seed(double x, double y, uint kind)
        {
            unchecked
            {
                uint cx = (uint)CellOf(x), cy = (uint)CellOf(y);
                _rng.seed(cx * 73856093u ^ cy * 19349663u ^ kind * 83492791u);
            }
        }

        static long CellOf(double v) => double.IsFinite(v) ? (long)Math.Floor(v / Cell) : 0;

        static double Finite(double v) => double.IsFinite(v) ? v : 0;

        double Range(double a, double b) => a + (b - a) * _rng.next();
    }
}
