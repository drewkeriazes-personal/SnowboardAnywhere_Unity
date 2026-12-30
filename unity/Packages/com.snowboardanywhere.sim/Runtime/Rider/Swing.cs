using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What L2 and R2 do on the snow: brake and tuck (Classic), swing the board under him (Swing), or swing it and press its
    /// edge in as they go deeper (Dig)
    /// </summary>
    public enum SnowTriggers { Classic, Swing, Dig }

    /// <summary>The two triggers and the stick's fore-aft on the snow, kept between steps (<see cref="Swing"/>, <see cref="Butter"/>).</summary>
    public sealed class SwingState
    {
        /// <summary>the triggers from the first touch; one that is not live belongs to a rail until it is let up</summary>
        public Squeeze Left, Right;
        /// <summary>how long each is held firmly, past where a trigger counts as pulled (s): only two of those are a tuck</summary>
        public double FirmLeft, FirmRight;
        /// <summary>each is his spin's, not a swing's, until it is let up: squeezed as he charged a jump, or in the air</summary>
        public bool SpinsLeft, SpinsRight;
        /// <summary>the spin they ask for, added to the steer's in the air and as a jump winds up (-1 left .. +1 right)</summary>
        public double Spin;
        /// <summary>they turn him round, not just the board under him: held to the end, wound up, or with the stick</summary>
        public bool Spinning;
        /// <summary>let go, he comes out of it to the board's nearer end; what is left of the board's swing in the spin (rad/s)</summary>
        public bool Closing;
        public double Whirl;
        /// <summary>how long he has charged this jump, and how long he was last in the air (s)</summary>
        public double Charging, Aloft;
        /// <summary>both held: a tuck</summary>
        public bool Tucked;
        /// <summary>how long a trigger still down after a tuck goes on waiting (s)</summary>
        public double AfterTuck;
        /// <summary>the stick's side to side as he holds it, before <see cref="Downhill"/> puts the way down into the steer</summary>
        public double Steer;
        /// <summary>and fore-aft, while the board is spun on the snow: his lean along his travel</summary>
        public double Fore;
        /// <summary>the way he pushed the stick on the snow (+1 forward, -1 back), until it is back: in the air it does not flip him</summary>
        public double Pushed;
        /// <summary>the hill round him, falling to the east and north (rise over run), and 0..1 how far he is sent down it now</summary>
        public double FallX, FallY, Going;
        /// <summary>how long R1 or L1 has been down on the snow with no jump held (s); it is a press until let up (<see cref="Flips"/>)</summary>
        public double PressFor;
        public bool Kept;
        /// <summary>the side the board is asked to now (+1 right, -1 left, 0 none), and how far across and how deep the squeeze is (0..1)</summary>
        public double Side, Want, Depth;
        /// <summary>the board is across, or on its way back, from a trigger and not from the brake's own key</summary>
        public bool Swung;
        /// <summary>how far he stood on the edge that would lead, as the swing began (rad), and that it dug in</summary>
        public double Stood;
        public bool Caught;
        /// <summary>a butter: how far the board has turned off his travel (rad, + right), how fast, and how near a catch (0..1)</summary>
        public bool Buttering;
        /// <summary>it is a flat one, with no press (<see cref="SnowSpin"/>)</summary>
        public bool Flat;
        /// <summary>that one set down again, for his edge to stop him or not, and how far across it was with none (rad)</summary>
        public bool Planted;
        public double Short;
        /// <summary>how far across that one is (0..1)</summary>
        public double Over => Flat ? Math.Abs(Math.Sin(Turned)) : 0;
        /// <summary>how near that one is to a catch a moment from now (0..1), for the warning; a butter's is <see cref="Hang"/></summary>
        public double Soon;
        public double Warns => Flat ? Soon : Hang;
        public double Turned, TurnRate, Hang;

        /// <summary>how fast his weight is going onto a pressed end (of a full press, 1/s)</summary>
        public double Shift;
        /// <summary>the depth the edge has had time to take, behind the squeeze's (0..1), and that it has caught the finger up</summary>
        public double Load;
        public bool Set;
        /// <summary>the pull (<see cref="Pull"/>): he is at the top of it, he threw it, it is a speed check; and its deepest</summary>
        public bool Top, Threw, Checking;
        public double Deepest;

        /// <summary>the board is back along his travel</summary>
        public void Square()
        {
            Swung = Caught = Buttering = Flat = Planted = Set = false;
            Turned = TurnRate = Hang = Soon = Short = Stood = Load = 0;
        }

        public void Clear()
        {
            Square();
            Left = Right = default; Tucked = SpinsLeft = SpinsRight = Spinning = Closing = false; Spin = Charging = Aloft = Whirl = 0;
            FirmLeft = FirmRight = AfterTuck = Steer = Fore = Pushed = FallX = FallY = Going = Side = Want = Depth = Shift = Deepest = PressFor = 0;
            Top = Threw = Checking = Kept = false;
        }
    }

    /// <summary>
    /// The snow half of the triggers in Realistic: a squeeze swings the board across to its side as far as it is deep, both
    /// together are a tuck. The stick held forward takes him downhill (<see cref="Downhill"/>). The snow's forces are the brake's (<see cref="Brake"/>).
    /// Unity-only (no TS twin).
    /// </summary>
    public static class Swing
    {
        /// <summary>the depth, from the first touch, that brings the board all the way across; past it he digs</summary>
        internal const double Full = 0.8;
        /// <summary>how fast it comes across from the first touch, as a share of an even pull: faint, then fine, then all of it</summary>
        const double Faint = 0.3;
        /// <summary>the depth of a tuck all the way down, from where a trigger counts as pulled: light to hold</summary>
        const double TuckFull = 0.6;
        /// <summary>a lone trigger waits this long (s) for the other, so a tuck starts with the board still</summary>
        internal const double Wait = 0.08;
        /// <summary>till then it brings the board this share of the way, so the finger is answered at once</summary>
        const double Answer = 0.03;
        /// <summary>held through more air than `Hop` (s), a swing comes back this slowly as he lands (s)</summary>
        const double Hop = 0.3, Settle = 0.45;
        /// <summary>two squeezed this close together are a tuck (s); so are two held for `Meant`, longer than passing over takes</summary>
        const double Together = 0.12, Meant = 0.3;
        /// <summary>one still down this long after a tuck is meant (s)</summary>
        const double Leaving = 0.15;
        /// <summary>a key has no depth: it starts here and is all the way in after this long (s)</summary>
        const double KeyFrom = 0.4, KeyIn = 0.45;
        /// <summary>pushed this far fore or aft the stick was meant so</summary>
        internal const double Push = 0.5;
        /// <summary>the stick all the way back is this much weight on the tail: he sits back, and nothing lifts (a press is from 0.5)</summary>
        const double SitBack = 0.2;
        /// <summary>a swing this small (of BrakeAmt) is a touch: the board still rides, turns round and catches as a straight one</summary>
        const double Touch = 0.25;
        /// <summary>the share of the snow's bite a light squeeze has: it skims (Dig); and one that just brings the board across</summary>
        const double Skim = 0.35, Slide = 0.62;
        /// <summary>
        /// the snow takes `LoadIn` (s) to load up under a squeeze to the end, however quick the finger; from then on his ankles
        /// follow it at once, a full press or let-up in `Ankles`
        /// </summary>
        internal const double LoadIn = 0.33, Ankles = 0.1;
        /// <summary>the bite of a slammed trigger before that, against a depth (0..1)</summary>
        const double Slammed = 0.2;
        /// <summary>the stick's turn with the board all the way across, against the carve's: thrown into it, and the other way</summary>
        const double Slashed = 1.6, Drifts = 0.75;
        /// <summary>the share of the braking (squared) the stick hard over takes for the turn, and the speeds it all comes in over (m/s)</summary>
        const double Shared = 0.75, BendFrom = 1, BendFull = 3;
        /// <summary>
        /// what the turn itself scrubs off, as a share of it: the board thrown into it costs about what the carve did, and thrown
        /// across it he skids round and it costs clearly more. Twice this with the board only just off his line, where the
        /// snow brakes it least
        /// </summary>
        const double Turns = 0.1, Skids = 0.33;
        /// <summary>
        /// driving a hard carve (<see cref="Rider.HardCarve"/>) on the leading edge past `WrongEdge` (rad) as the swing began, the
        /// stick still holding it by `WrongSteer` this share of the way across, at this speed (m/s): it digs in
        /// </summary>
        const double WrongEdge = 25 * D2R, WrongSteer = 0.5, WrongAt = 0.7, WrongSpeed = 8;

        /// <summary>the board is along his travel, or as good as (<see cref="Touch"/>)</summary>
        internal static bool Straight(Rider r) => r.BrakeAmt == 0 || r.Triggers.Swung && r.BrakeAmt < Touch;

        public static bool On(Rider r) => r.SnowTriggers != SnowTriggers.Classic && r.JumpMode == JumpMode.Real;

        /// <summary>
        /// The step's riding input: the triggers made into a tuck or a swing, and the stick's fore-aft into the way down. What it is
        /// given comes back as it is when they do none of that (Classic, Arcade, off the board, down, one-footed).
        /// </summary>
        internal static Input Read(Rider r, Input raw, Input riding, double dt)
        {
            var s = r.Triggers;
            if (!On(r) || r.Unstrapped || r.OneFooted || r.Crashed > 0)
            {
                if (s.Buttering && r.Crashed <= 0) Butter.Lay(r);
                s.Clear();
                return raw;
            }
            if (!r.OnGround) Butter.Off(r);
            riding.Set(raw);
            Squeezed(r, raw, dt);
            SnowSpin.Read(r, raw, riding, dt);
            // in the air a tuck is a front flip, which the two triggers are not
            riding.Tuck = r.OnGround ? raw.Tuck || s.Tucked : raw.Tuck && !s.Tucked;
            if (s.Tucked) riding.TuckDepth = Math.Min(1, Math.Max(raw.AcrossLeft, raw.AcrossRight) / TuckFull);
            if (r.OnGround && (s.Side != 0 || s.Tucked)) riding.Brake = false;
            Flips.Read(r, riding, dt);
            // back, he sits back a little: it never lifts an end
            if (r.OnGround && !r.Grinding && riding.Lean == 0 && !riding.JumpHeld) riding.Lean = SitBack * Math.Min(0, riding.Fore);
            s.Steer = raw.Steer;
            // spinning, the stick is his edge and nothing else
            if (!s.Flat) Downhill.Step(r, riding, dt);
            return riding;
        }

        /// <summary>the triggers' step: a tuck, or the side the board is asked to and how far</summary>
        static void Squeezed(Rider r, Input raw, double dt)
        {
            var s = r.Triggers;
            bool rail = r.Grinding || r.Rail.Asked;
            Hold(ref s.Left, ref s.FirmLeft, raw.SwingLeft, raw.AcrossLeft, raw.AcrossKey, dt, rail || r.Rail.ToLeft.Live);
            Hold(ref s.Right, ref s.FirmRight, raw.SwingRight, raw.AcrossRight, raw.AcrossKey, dt, rail || r.Rail.ToRight.Live);
            bool both = s.FirmLeft > 0 && s.FirmRight > 0;
            AirSwing.Squeezed(r, raw, both, dt);
            s.AfterTuck = Math.Max(0, s.AfterTuck - dt);
            if (s.Tucked && !both) { s.Tucked = false; s.AfterTuck = Leaving; }
            else if (both && !s.Tucked)
                s.Tucked = Math.Abs(s.FirmLeft - s.FirmRight) <= Together || Math.Min(s.FirmLeft, s.FirmRight) >= Meant;
            bool leftOn = s.Left.Live && !s.SpinsLeft, rightOn = s.Right.Live && !s.SpinsRight;
            // two pulls: the later one has the board. Else the deeper has it, less what the other still asks for
            bool right = !leftOn || rightOn && (both ? s.FirmRight <= s.FirmLeft : s.Right.Depth > s.Left.Depth);
            var (q, other) = right ? (s.Right, s.Left) : (s.Left, s.Right);
            bool rests = leftOn && rightOn && !both, on = right ? rightOn : leftOn;
            double want = Across(q.Depth) - (rests ? Across(other.Depth) : 0);
            // the other finger is on its trigger too, so a pull waits for it as one from nothing does
            double firm = right ? s.FirmRight : s.FirmLeft;
            if (firm > 0 && firm <= Wait && rests) want = Math.Min(want, Math.Max(Answer, s.Want));
            if (q.Time <= Wait && !both) want = Math.Min(want, Answer);
            // R1 or L1 is down and the end not pressed yet: the trigger waits for its butter rather than brake
            bool loads = r.OnGround && !r.Grinding && Math.Abs(raw.Lean) > 0.5 && !raw.JumpHeld && r.PressLock == 0
                && Math.Abs(r.Lean) <= 0.5 && Straight(r);
            bool counts = on && !loads && !s.Tucked && s.AfterTuck <= 0 && want > 0;
            bool free = r.OnGround && !both && !s.Tucked && s.AfterTuck <= 0 && !raw.JumpHeld && Math.Abs(raw.Lean) <= 0.5;
            Pull.Read(r, !counts ? 0 : right ? 1 : -1, q.Depth, q.Time, want, free);
        }

        /// <summary>the share of the way across a depth asks for: a little from the first touch, more for each bit the deeper it goes</summary>
        internal static double Across(double depth)
        {
            double u = Math.Min(1, depth / Full);
            return u * (Faint + (1 - Faint) * u);
        }

        static void Hold(ref Squeeze q, ref double firm, double touch, double pull, bool key, double dt, bool rails)
        {
            firm = pull > 0 ? firm + dt : 0;
            if (!(touch > 0)) { q = default; return; }
            if (rails) q.Live = false;
            // a finger still resting on it counts as let up
            else if (!q.Live && (q.Time == 0 || firm == 0)) { q.Live = true; q.Time = 0; }
            q.Time += dt;
            q.Depth = key ? Math.Min(1, Math.Min(touch, KeyFrom + (1 - KeyFrom) * q.Time / KeyIn)) : Finger.Depth(q.Depth, touch);
        }

        /// <summary>one step of the board on its way across to the asked side, through the middle where it is on the other</summary>
        internal static void Turn(Rider r, double dt)
        {
            var s = r.Triggers;
            s.Swung = true;
            if (r.BrakeSide == 0) Begin(r);
            double now = Share(r), want = r.BrakeSide == s.Side ? s.Want : -s.Want;
            double landed = (r.Steps - r.LandStep) * Step, held = s.Side > 0 ? s.Right.Time : s.Left.Time;
            double swing = BoardPace.OnSnow(r);
            if (s.Aloft > Hop && landed < Settle && held > landed) swing = Math.Max(swing, Settle);
            double to = BoardPace.Step(now, want, swing, dt);
            if (to < 0) { Begin(r); to = -to; }
            Set(r, to);
            if (to < Touch && r.HardCarve > 0.5) s.Stood = -r.Edge * r.BrakeSide;
            s.Caught = now < WrongAt && to >= WrongAt && s.Stood > WrongEdge && -s.Steer * r.BrakeSide > WrongSteer && r.Speed > WrongSpeed;
        }

        static void Begin(Rider r)
        {
            r.BrakeSide = r.Triggers.Side;
            r.BrakeGamma = r.Discipline == Discipline.Ski && r.Speed < PloughSpeed ? 0 : StopGamma;
            r.BrakeMod = 0;
            // an edge he is already carving on has its load
            r.Triggers.Load = Math.Min(1, Math.Max(0, r.Edge * r.BrakeSide) / EdgeFull);
            r.Triggers.Set = false;
            r.Triggers.Stood = 0;
        }

        /// <summary>the trigger let go: the board back along his travel</summary>
        internal static void Back(Rider r, double dt)
        {
            Set(r, BoardPace.Step(Share(r), 0, BoardPace.OnSnow(r), dt));
            if (r.BrakeAmt == 0) { r.BrakeSide = 0; r.Triggers.Square(); }
        }

        /// <summary>how far across the board is, 0..1</summary>
        internal static double Share(Rider r) => r.BrakeAmt * r.BrakeAmt * (3 - 2 * r.BrakeAmt);

        internal static void Set(Rider r, double share) => r.BrakeAmt = share <= 0 ? 0 : share >= 1 ? 1 : RailAim.Swing(share);

        /// <summary>
        /// One step of the edge pressed in; returns the share of the snow's bite it has. Up to all the way across he slides; the rest
        /// of the pull is how hard the edge is pressed. All that Dig adds is here: a light squeeze skims, and the press digs in. A
        /// slammed trigger builds up.
        /// </summary>
        internal static double PressEdge(Rider r, double dt)
        {
            bool digs = r.SnowTriggers == SnowTriggers.Dig;
            var s = r.Triggers;
            s.Load += Math.Max(-dt / Ankles, Math.Min(dt / (s.Set ? Ankles : LoadIn), s.Depth - s.Load));
            s.Set |= s.Load >= s.Depth;
            double press = Math.Max(0, (s.Load - Full) / (1 - Full));
            double loaded = Math.Min(1, (Slammed + s.Load) / (Slammed + s.Depth));
            r.BrakeMod = digs ? press : 0;
            return ((digs ? Skim + (Slide - Skim) * Share(r) : Slide) + (1 - Slide) * press) * loaded;
        }

        /// <summary>
        /// The stick is where he goes, the trigger how the board sits, so they add up. What the snow would do across his travel
        /// (`side`, m/s^2, + right) gives way to the turn his edge would carve here with the board straight: tighter with the board
        /// thrown into it, a drift with it thrown the other way. Dug in and steered into, the edge holds as a hard carve's does, and
        /// washes out as one where the snow cannot.
        /// </summary>
        internal static void Line(Rider r, RideStep c, double dt, double swing, Input input, ref double along, ref double side)
        {
            double k = Geom2D.SmoothStep(c.Spd, BendFrom, BendFull), steer = input.Steer;
            if (k <= 0) return;
            bool with = steer * r.BrakeSide >= 0;
            double into = with ? Math.Abs(steer) * r.BrakeMod * swing : 0;
            double hold = HardG * G * Math.Min(1, c.GripBase / GroomedGrip) * c.Snow.turn;
            if (EdgeModel.WashesOut(r, dt, c.Spd, c.DeepPow, into * (1 - hold / (HardG * G)), r.BrakeSide)) { along = side = 0; return; }
            double carve = EdgeModel.Carves(r, input, c) * (1 + ((with ? Slashed : Drifts) - 1) * r.BrakeAmt);
            // what the straight board still carves by itself is the edge's already
            double turn = Math.Max(Math.Min(carve, Math.Max(hold, carve / Slashed)), into * hold) * (1 - (1 - swing) * (1 - r.BrakeAmt));
            double way = Geom2D.Sign(steer);
            side += (way * turn - side) * k;
            double scrubs = (with ? Turns : Skids) * (2 - r.BrakeAmt);
            along = along * Math.Sqrt(1 - Shared * steer * steer * k) - scrubs * turn * k;
            r.Heading += way * turn * k / c.Spd * dt;
        }
    }
}
