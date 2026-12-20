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
        /// <summary>a landing's weight, the bumps under the board and the most of charge, squat and brake (each 0 to 1)</summary>
        public double Shock, Bump, Held;
        public bool OnGround, Tuck, Pressing;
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
    }

    /// <summary>
    /// Chooses the snowboarder's arm carriage from the ride (the T flat out, low at the sides cruising, hands behind the
    /// back on a calm glide) and draws each arm's timing and shape on every move and raise, so the arms never mirror and
    /// no raise repeats the last. A draw is seeded by where on the hill it happens, so a replay, a ghost and a still draw
    /// the same arms at the same place.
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
        const double MoveLagMin = 0.35, MoveLagMax = 0.7, DelayMin = 0.05, DelayMax = 0.3;
        const double RiseScaleMin = 0.8, RiseScaleMax = 1.3, ShoulderJitter = 6, ElbowJitter = 10;
        /// <summary>the draw's cell (m): a replay or ghost passes the same spot within a frame's travel</summary>
        const double Cell = 1;
        const uint MoveKind = 1, RiseKind = 2;
        /// <summary>the lean (rad), turn load (g), speed change (m/s^2) and bumps over which each raises the arms from none to full</summary>
        const double LeanFrom = 0.12, LeanFull = 0.6, LoadFrom = 0.2, LoadFull = 0.9, AccFrom = 3, AccFull = 8, BumpFrom = 0.3, BumpFull = 0.8;

        readonly Rng _rng = new Rng();
        readonly ArmDraw[] _draws = new ArmDraw[2];
        Carriage _previous;
        double _since, _calm;
        bool _rising;

        public ArmCarriage() => Reset();

        /// <summary>the carriage chosen now</summary>
        public Carriage Rest { get; private set; }

        /// <summary>the arm alone behind the back on a one-handed glide, or -1 for both</summary>
        public int BackArm { get; private set; }

        /// <summary>this arm's current draw</summary>
        public ArmDraw Draw(int arm) => _draws[arm];

        /// <summary>where this arm is heading: the old carriage until its wait is over, and Low for the free hand of a one-handed glide</summary>
        public Carriage For(int arm)
        {
            var c = _since >= _draws[arm].MoveDelay ? Rest : _previous;
            return c == Carriage.Back && BackArm >= 0 && arm != BackArm ? Carriage.Low : c;
        }

        /// <summary>
        /// how much the ride calls for the arms (0 to 1): the most of what is going on, the turn read a moment ahead so the
        /// arms come out before the carve
        /// </summary>
        public static double Demand(in ArmLoad l)
        {
            if (!l.OnGround || l.Tuck || l.Pressing) return 1;
            double lean = Math.Max(Math.Abs(l.Lean), Finite(Math.Abs(l.LeanAhead)));
            double d = Math.Max(Geom2D.SmoothStep(lean, LeanFrom, LeanFull), Geom2D.SmoothStep(Math.Abs(l.LateralG), LoadFrom, LoadFull));
            d = Math.Max(d, Math.Max(Geom2D.SmoothStep(l.SpeedChange, AccFrom, AccFull), l.Shock));
            d = Math.Max(d, Geom2D.SmoothStep(l.Bump, BumpFrom, BumpFull));
            return Math.Max(d, Math.Min(1, l.Held));
        }

        /// <summary>back to the start: low at the sides, both arms on the plain draw</summary>
        public void Reset()
        {
            for (int a = 0; a < 2; a++) _draws[a] = new ArmDraw { MoveLag = 0.5, RiseScale = 1 };
            BackArm = -1;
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
        /// (each 0 to 1)
        /// </summary>
        public void Step(double x, double y, double speed, double demand, double raised, bool onGround, double dt)
        {
            _since += dt;
            _calm = onGround && demand < Calm ? _calm + dt : 0;
            var want = Choose(speed, demand, onGround);
            if (want != Rest && _since >= Hold) Move(want, x, y);
            if (!_rising && demand > raised + RiseStart)
            {
                _rising = true;
                Seed(x, y, RiseKind);
                for (int a = 0; a < 2; a++)
                {
                    _draws[a].RiseScale = Range(RiseScaleMin, RiseScaleMax);
                    DrawShape(a);
                }
            }
            else if (_rising && !(demand > raised + RiseEnd)) _rising = false;
        }

        /// <summary>in the air the carriage waits for the snow; a NaN speed or demand fails every band and gives Low</summary>
        Carriage Choose(double speed, double demand, bool onGround)
        {
            if (!onGround) return Rest;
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
                DrawShape(a);
            }
        }

        void DrawShape(int arm)
        {
            _draws[arm].SwingDeg = Range(-ShoulderJitter, ShoulderJitter);
            _draws[arm].SpreadDeg = Range(-ShoulderJitter, ShoulderJitter);
            _draws[arm].ElbowDeg = Range(-ElbowJitter, ElbowJitter);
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
