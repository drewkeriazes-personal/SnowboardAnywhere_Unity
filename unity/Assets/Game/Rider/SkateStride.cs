using System;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The drawn board flat on the map: from the strapped boot, one metre back along it away from the travel and one metre out
    /// past its heel edge (pack metres). On a slope the two are shorter than a metre, so a spot is turned back with both.
    /// </summary>
    public readonly struct BoardPlane
    {
        readonly double _x, _y, _bx, _by, _hx, _hy;

        public BoardPlane(double x, double y, double backX, double backY, double heelX, double heelY)
        {
            _x = x; _y = y; _bx = backX; _by = backY; _hx = heelX; _hy = heelY;
        }

        public (double x, double y) ToPack(double back, double heel) =>
            (_x + _bx * back + _hx * heel, _y + _by * back + _hy * heel);

        public (double back, double heel) ToBoard(double x, double y) => Split(x - _x, y - _y);

        /// <summary>the pack heading (rad) of a boot turned `turn` rad from the travel toward the toe edge</summary>
        public double Heading(double turn)
        {
            double back = -Math.Cos(turn), heel = -Math.Sin(turn);
            return Math.Atan2(_bx * back + _hx * heel, _by * back + _hy * heel);
        }

        /// <summary><see cref="Heading"/> back to a turn</summary>
        public double Turn(double heading)
        {
            var (back, heel) = Split(Math.Sin(heading), Math.Cos(heading));
            return Math.Atan2(-heel, -back);
        }

        (double back, double heel) Split(double x, double y)
        {
            double det = _bx * _hy - _by * _hx;
            return ((x * _hy - y * _hx) / det, (_bx * y - _by * x) / det);
        }
    }

    /// <summary>
    /// Where the free boot is while he skates one-footed: out of its binding onto the board, down to the snow behind the heel
    /// edge, there at one spot in the world while the board runs past it, and back up onto the board to glide. A plant lasts
    /// until the board has run a leg's stroke past it, or the push is over, so slow pushes are long and fast ones quick dabs.
    /// Every hand-over keeps the boot's place and speed and lets the difference die away (<see cref="PoseBlend"/>'s way).
    /// </summary>
    public sealed class SkateStride
    {
        /// <summary>the boot against the board: m back from the strapped one, m out past the middle on the heel side, m over
        /// what is under it, and rad turned from the travel toward the toe edge</summary>
        public struct Spot
        {
            public double Back, Heel, Lift, Turn;

            public Spot(double back, double heel, double lift, double turn) { Back = back; Heel = heel; Lift = lift; Turn = turn; }

            public static Spot operator +(Spot a, Spot b) => new Spot(a.Back + b.Back, a.Heel + b.Heel, a.Lift + b.Lift, a.Turn + b.Turn);
            public static Spot operator *(Spot a, double k) => new Spot(a.Back * k, a.Heel * k, a.Lift * k, a.Turn * k);
            public static Spot Lerp(Spot a, Spot b, double k) => a * (1 - k) + b * k;
        }

        /// <summary>the stroke: from the plant to where the leg lets go, and the least of it he pushes through when slow (m back)</summary>
        public const double PlantBack = 0.05, StrokeBack = 0.55, StrokeLeast = 0.3;
        /// <summary>sliding back down a climb, or steered away from it, the plant lets go here (m)</summary>
        const double StrokeFront = -0.2, HeelNear = 0.17, HeelFar = 0.5;
        /// <summary>the boot on the snow: clear of the edge (0.13 m out) and its highback, toes a little out</summary>
        const double PlantHeel = 0.3, AheadTurn = 25 * Tuning.D2R;
        /// <summary>a slow push stays down past the sim's push window up to this phase</summary>
        const double DownMost = 0.62;
        /// <summary>on the board: against the binding (two half widths), nearly across it</summary>
        const double RestGap = 0.19, RestTurn = 78 * Tuning.D2R;
        /// <summary>on its way between two quick strokes: beside the board, off the snow</summary>
        static readonly Spot Beside = new Spot(0.3, 0.27, 0.1, AheadTurn);
        /// <summary>lifts over the board's edge on the way on, and on the way down to the plant (m)</summary>
        const double OnArch = 0.06, DownArch = 0.08;
        /// <summary>he reaches this share of the travel ahead of the plant, so the boot comes back to meet the snow</summary>
        const double Reach = 0.5;
        /// <summary>shares of the unclip: the boot leaves the binding, stands on the board, and goes down to the snow</summary>
        const double FreeFrom = 0.5, FreeTo = 0.8, DownFrom = 0.68;
        /// <summary>the heel dug in as it lands (rad)</summary>
        const double DugIn = 12 * Tuning.D2R;
        /// <summary>the hand-over's half gone, and the lags of the step onto the board, the toes, the arms' swing and what is
        /// under the boot (s)</summary>
        const double Halflife = 0.07;
        const float RestLag = 0.12f, ToeLag = 0.06f, SwingLag = 0.12f, DeckLag = 0.03f;
        const double MostSpeed = 6;

        enum Going { None, Out, Planted, Swing, In }

        Going _going;
        Spot _drawn, _off, _offV;
        double _phase, _plantX, _plantY, _heading, _binding, _under;
        readonly Follow _rest = new Follow(), _deck = new Follow(), _toe = new Follow(), _swing = new Follow();

        /// <summary>the sole's middle (pack), the way the boot points (rad), and over what is under it (m)</summary>
        public double X { get; private set; }
        public double Y { get; private set; }
        public double Heading { get; private set; }
        public Spot At => _drawn;
        /// <summary>0 over the snow to 1 over the board</summary>
        public double OnBoard => _deck.x;
        /// <summary>toes up (rad)</summary>
        public double Toe => _toe.x;
        /// <summary>0 in the binding to 1 out of it</summary>
        public double Free { get; private set; }
        public bool Planted => _going == Going.Planted;
        /// <summary>it came down this frame</summary>
        public bool Landed { get; private set; }
        /// <summary>how far through a full stroke the planted leg is, 0 to 1, and the same eased for the arms</summary>
        public double Push => Planted ? Math.Clamp((_drawn.Back - PlantBack) / (StrokeBack - PlantBack), 0, 1) : 0;
        public double ArmSwing => _swing.x;

        public void Reset()
        {
            _going = Going.None;
            Free = 0;
            Landed = false;
            _rest.Snap(1); _deck.Snap(1); _toe.Snap(0); _swing.Snap(0);
        }

        /// <summary>
        /// One frame of rider `r`'s skating on the board as drawn, its empty binding `binding` m back from the strapped boot
        /// (less than 0 when he has come round and it leads)
        /// </summary>
        public void Step(SimRider r, in BoardPlane board, double binding, double dt)
        {
            double u = r.SkateFoot, phase = r.SkatePhase;
            if (_going == Going.None) Reset();
            var was = _going;
            _going = Next(r, board, phase);
            Free = Geom2D.SmoothStep(u, FreeFrom, FreeTo);
            var rest = new Spot(binding - Math.Sign(binding) * RestGap, 0, 0, RestTurn);
            Landed = _going == Going.Planted && was != Going.Planted;
            bool turned = _binding * binding < 0 && was != Going.None;
            _binding = binding;
            if (_going == Going.Planted && !Landed) Stand(board);
            else
            {
                // come round to ride the other way, back along the board is the other way too
                if (turned) { _drawn.Back = -_drawn.Back; _drawn.Turn = Math.PI - _drawn.Turn; }
                Move(r, board, rest, u, phase, was, dt, turned);
            }
            _phase = phase;
            _toe.Spring(Planted ? (float)(DugIn * (1 - Push)) : 0, ToeLag, (float)dt);
            _swing.Spring((float)Push, SwingLag, (float)dt);
        }

        Going Next(SimRider r, in BoardPlane board, double phase)
        {
            if (r.Skate == SkateState.Unclip) return Going.Out;
            if (r.Skate == SkateState.Clip) return Going.In;
            bool begins = _going != Going.Planted && _going != Going.Swing || phase < _phase;
            if (begins && phase < Tuning.SkatePush) return Going.Planted;
            if (_going != Going.Planted || begins) return Going.Swing;
            var (back, heel) = board.ToBoard(_plantX, _plantY);
            bool pushed = phase >= DownMost || phase >= Tuning.SkatePush && back >= PlantBack + StrokeLeast;
            bool reached = back > StrokeBack || back < StrokeFront || heel < HeelNear || heel > HeelFar;
            return pushed || reached ? Going.Swing : Going.Planted;
        }

        /// <summary>the board runs on and the boot stays; only its height still settles</summary>
        void Stand(in BoardPlane board)
        {
            (_drawn.Back, _drawn.Heel) = board.ToBoard(_plantX, _plantY);
            _drawn.Lift = 0;
            _drawn.Turn = board.Turn(_heading);
            _rest.Snap(0); _deck.Snap(0);
        }

        void Move(SimRider r, in BoardPlane board, Spot rest, double u, double phase, Going was, double dt, bool turned)
        {
            if (was == Going.Planted)
            {
                // as far as the board had run when the leg let go, however long the frame
                var (back, heel) = board.ToBoard(_plantX, _plantY);
                double ran = dt > 0 ? (back - _drawn.Back) / dt : 0;
                _drawn.Back = Math.Clamp(back, StrokeFront, StrokeBack);
                _drawn.Heel = Math.Clamp(heel, HeelNear, HeelFar);
                _offV = new Spot(Math.Clamp(ran, -MostSpeed, MostSpeed), 0, 0, 0);
            }
            else if (_going != was || turned) _offV = default;
            // on the board while it comes out or goes in, and through a glide once it is off the snow
            bool onto = _going == Going.In || _going == Going.Out && u < DownFrom || _going == Going.Swing && r.SkateSense.Glides;
            _rest.Spring(onto ? 1 : 0, RestLag, (float)dt);
            var goal = Goal(r, rest, u, phase);
            if (was == Going.None) _off = _offV = default;
            else if (turned || _going != was && _going != Going.Planted) _off = _drawn + goal * -1;
            else Decay(dt);
            _deck.Spring((float)_under, was == Going.None ? 0 : DeckLag, (float)dt);
            _drawn = goal + _off;
            (X, Y) = board.ToPack(_drawn.Back, _drawn.Heel);
            Heading = board.Heading(_drawn.Turn);
            if (!Landed) return;
            _plantX = X; _plantY = Y; _heading = Heading;
            _off = _offV = default;
        }

        /// <summary>where the boot is headed, a smooth path through the stroke's phase and the unclip's time</summary>
        Spot Goal(SimRider r, Spot rest, double u, double phase)
        {
            double s = _rest.x, k = _going == Going.Planted ? 1 : _going == Going.Swing ? Share(Skater.Waits, 1, phase)
                : _going == Going.Out ? Share(DownFrom, 1, u) : 0;
            var over = Spot.Lerp(Beside, rest, s);
            over.Lift += OnArch * 4 * s * (1 - s);
            var plant = new Spot(PlantBack, PlantHeel, 0, AheadTurn);
            double down = Geom2D.SmoothStep(k, 0, 1);
            _under = s * (1 - down);
            var at = Spot.Lerp(over, plant, down);
            at.Lift += DownArch * Math.Sin(Math.PI * k);
            // from ahead of the plant the boot comes back as fast as the snow does, near enough
            double left = _going == Going.Swing ? (1 - Skater.Waits) * Tuning.SkatePeriod : 0;
            at.Back += k * k * (k - 1) * left * Reach * r.Speed;
            return at;
        }

        /// <summary>the difference left from the last hand-over, a critically damped spring solved over the frame</summary>
        void Decay(double dt)
        {
            const double y = 2 * 0.6931472 / Halflife;
            var j = _offV + _off * y;
            double e = Math.Exp(-y * dt);
            _off = (_off + j * dt) * e;
            _offV = (_offV + j * (-y * dt)) * e;
        }

        static double Share(double a, double b, double x) => Math.Clamp((x - a) / (b - a), 0, 1);
    }
}
