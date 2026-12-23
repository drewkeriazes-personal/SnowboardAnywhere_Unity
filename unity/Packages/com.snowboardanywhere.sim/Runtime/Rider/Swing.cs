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
        /// <summary>the triggers; one that is not live belongs to a rail until it is let up</summary>
        public Squeeze Left, Right;
        /// <summary>both held: a tuck</summary>
        public bool Tucked;
        /// <summary>how long a trigger still down after a tuck goes on waiting (s)</summary>
        public double AfterTuck;
        /// <summary>the end the stick presses (+1 nose, -1 tail, 0 none), and how long it has asked for one (s)</summary>
        public double Press, PressTime;
        /// <summary>the side the board is asked to now (+1 right, -1 left, 0 none), and how deep the squeeze is (0..1)</summary>
        public double Side, Depth;
        /// <summary>the board is across, or on its way back, from a trigger and not from the brake's own key</summary>
        public bool Swung;
        /// <summary>how far he stood on the edge that would lead, as the swing began (rad), and that it dug in</summary>
        public double Stood;
        public bool Caught;
        /// <summary>a butter: how far the board has turned off his travel (rad, + right), how fast, and 0..1 how near it is to catching</summary>
        public bool Buttering;
        public double Turned, TurnRate, Hang;

        /// <summary>the board is back along his travel</summary>
        public void Square() { Swung = Caught = Buttering = false; Turned = TurnRate = Hang = Stood = 0; }

        public void Clear()
        {
            Square();
            Left = Right = default; Tucked = false; AfterTuck = 0; Press = PressTime = Side = Depth = 0;
        }
    }

    /// <summary>
    /// The snow half of the triggers in Realistic: a squeeze swings the board across to its side as far as it is deep, both
    /// together are a tuck, and the stick's fore-aft presses an end. The snow's forces are the brake's (<see cref="Brake"/>).
    /// Unity-only (no TS twin).
    /// </summary>
    public static class Swing
    {
        /// <summary>the depth that brings the board all the way across, and a tuck all the way down, as on a rail</summary>
        internal const double Full = 0.6;
        /// <summary>how long the board takes from straight to all the way across, or back (s)</summary>
        const double Sweep = 0.14;
        /// <summary>a lone trigger waits this long (s) for the other, so a tuck starts with the board still</summary>
        const double Wait = 0.06;
        /// <summary>two squeezed within this of each other are a tuck (s); so are two both held for `Meant`, longer than passing over takes</summary>
        const double Together = 0.12, Meant = 0.3;
        /// <summary>one still down this long after a tuck is meant (s)</summary>
        const double Leaving = 0.15;
        /// <summary>a key has no depth: it starts here and is all the way in after this long (s)</summary>
        const double KeyFrom = 0.2, KeyIn = 0.5;
        /// <summary>the stick presses an end from `PressOn` for `PressWait` s, mostly fore-aft, until it is back inside `PressOff`</summary>
        const double PressOn = 0.6, PressWait = 0.1, PressOff = 0.35, Mostly = 1.5, StillMostly = 0.5;
        /// <summary>the stick this far over holds a press up; eased back from there it takes the weight off</summary>
        const double Over = 0.85;
        /// <summary>the share of the snow's bite a light squeeze has: it skims (Dig)</summary>
        const double Skim = 0.35;
        /// <summary>how fast the edge is pressed in or let up (s)</summary>
        const double DigIn = 0.08;
        /// <summary>the share of the snow's force the stick bends the line with, and the speeds it comes in over (m/s)</summary>
        const double Bend = 0.5, BendFrom = 1, BendFull = 3;
        /// <summary>
        /// stood on the leading edge past `WrongEdge` (rad) as the swing began, the stick still holding it by `WrongSteer` this share
        /// of the way across, at this speed (m/s): it digs in
        /// </summary>
        const double WrongEdge = 25 * D2R, WrongSteer = 0.5, WrongAt = 0.7, WrongSpeed = 8;

        public static bool On(Rider r) => r.SnowTriggers != SnowTriggers.Classic && r.JumpMode == JumpMode.Real;

        /// <summary>
        /// The step's riding input: the triggers and the stick's fore-aft made into a tuck, a swing or a press. What it is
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
            // in the air a tuck is a front flip, which the two triggers are not
            riding.Tuck = r.OnGround ? raw.Tuck || s.Tucked : raw.Tuck && !s.Tucked;
            if (s.Tucked) riding.TuckDepth = Math.Min(1, Math.Max(s.Left.Depth, s.Right.Depth) / Full);
            if (r.OnGround && (s.Side != 0 || s.Tucked)) riding.Brake = false;
            Weight(r, riding, dt);
            return riding;
        }

        /// <summary>the triggers' step: a tuck, or the side the board is asked to</summary>
        static void Squeezed(Rider r, Input raw, double dt)
        {
            var s = r.Triggers;
            bool rail = r.Grinding || r.Rail.Asked;
            Hold(ref s.Left, raw.AcrossLeft, raw.AcrossKey, dt, rail || r.Rail.ToLeft.Live);
            Hold(ref s.Right, raw.AcrossRight, raw.AcrossKey, dt, rail || r.Rail.ToRight.Live);
            bool both = s.Left.Depth > 0 && s.Right.Depth > 0;
            s.AfterTuck = Math.Max(0, s.AfterTuck - dt);
            if (s.Tucked && !both) { s.Tucked = false; s.AfterTuck = Leaving; }
            else if (both && !s.Tucked)
                s.Tucked = Math.Abs(s.Left.Time - s.Right.Time) <= Together || Math.Min(s.Left.Time, s.Right.Time) >= Meant;
            bool right = s.Right.Live && !(s.Left.Live && s.Left.Time < s.Right.Time);
            var q = right ? s.Right : s.Left;
            bool counts = q.Live && !s.Tucked && s.AfterTuck <= 0 && (q.Time > Wait || both);
            s.Side = !counts ? 0 : right ? 1 : -1;
            s.Depth = counts ? q.Depth : 0;
        }

        static void Hold(ref Squeeze q, double depth, bool key, double dt, bool rails)
        {
            if (!(depth > 0)) { q = default; return; }
            q.Live = (q.Live || q.Time == 0) && !rails;
            q.Time += dt;
            q.Depth = Math.Min(1, key ? Math.Min(depth, KeyFrom + (1 - KeyFrom) * q.Time / KeyIn) : depth);
        }

        /// <summary>the stick held forward or back is the weight on that end: a press, balanced by how far over it is</summary>
        static void Weight(Rider r, Input i, double dt)
        {
            var s = r.Triggers;
            double fore = i.Fore, far = Math.Abs(fore), steer = Math.Abs(i.Steer);
            if (i.JumpHeld || i.PressButton != 0) { s.Press = s.PressTime = 0; return; }
            if (s.Press != 0)
            {
                if (!(fore * s.Press > PressOff && far > StillMostly * steer)) s.Press = s.PressTime = 0;
            }
            else if (r.OnGround && far > PressOn && far > Mostly * steer)
            {
                s.PressTime += dt;
                if (s.PressTime >= PressWait) s.Press = Math.Sign(fore);
            }
            else s.PressTime = 0;
            if (s.Press == 0) return;
            // a press ridden off a lip stays one: the stick flips him only once it has been back
            i.Tuck = r.OnGround && i.Tuck; i.Brake = r.OnGround && i.Brake;
            i.Lean = s.Press;
            i.Balance = far < Over ? -s.Press * Math.Min(1, (Over - far) / (Over - PressOff))
                : r.PressBalance * r.PressDir < 0 ? s.Press : 0;
        }

        /// <summary>one step of the board on its way across to the asked side: an even turn that starts and stops at once</summary>
        internal static void Turn(Rider r, double dt, double steer)
        {
            var s = r.Triggers;
            s.Swung = true;
            if (r.BrakeSide == 0) Begin(r);
            double now = Share(r), want = r.BrakeSide == s.Side ? Math.Min(1, s.Depth / Full) : 0;
            double to = now + Math.Max(-dt / Sweep, Math.Min(dt / Sweep, want - now));
            Set(r, to);
            // through the middle and out to the other side
            if (to <= 0 && r.BrakeSide != s.Side) Begin(r);
            s.Caught = now < WrongAt && to >= WrongAt && s.Stood > WrongEdge && -steer * r.BrakeSide > WrongSteer && r.Speed > WrongSpeed;
        }

        static void Begin(Rider r)
        {
            r.BrakeSide = r.Triggers.Side;
            r.BrakeGamma = r.Discipline == Discipline.Ski && r.Speed < PloughSpeed ? 0 : StopGamma;
            r.BrakeMod = 0;
            r.Triggers.Stood = -r.Edge * r.BrakeSide;
        }

        /// <summary>the trigger let go: the board back along his travel</summary>
        internal static void Back(Rider r, double dt)
        {
            Set(r, Share(r) - dt / Sweep);
            if (r.BrakeAmt == 0) { r.BrakeSide = 0; r.Triggers.Square(); }
        }

        /// <summary>how far across the board is, 0..1</summary>
        static double Share(Rider r) => r.BrakeAmt * r.BrakeAmt * (3 - 2 * r.BrakeAmt);

        internal static void Set(Rider r, double share) => r.BrakeAmt = share <= 0 ? 0 : share >= 1 ? 1 : RailAim.Swing(share);

        /// <summary>
        /// One step of the edge pressed in; returns the share of the snow's bite it has. All that Dig adds to Swing is here: a
        /// light squeeze skims, and past all the way across the rest of the pull digs in.
        /// </summary>
        internal static double PressEdge(Rider r, double dt)
        {
            bool digs = r.SnowTriggers == SnowTriggers.Dig;
            double dig = digs ? Math.Max(0, (r.Triggers.Depth - Full) / (1 - Full)) : 0;
            r.BrakeMod += (dig - r.BrakeMod) * Math.Min(1, dt / DigIn);
            return digs ? Skim + (1 - Skim) * Share(r) : 1;
        }

        /// <summary>
        /// The stick holds the line through a swing: what the snow would do across his travel (`side`, m/s^2, + right) goes, and
        /// the stick bends his line instead, out of the same force. Dug in and steered into, the edge holds as a hard carve's
        /// does, and washes out as one where the snow cannot.
        /// </summary>
        internal static void Line(Rider r, RideStep c, double dt, double swing, double steer, ref double along, ref double side)
        {
            double k = Geom2D.SmoothStep(c.Spd, BendFrom, BendFull);
            if (k <= 0) return;
            double into = Math.Max(0, steer * r.BrakeSide) * Math.Max(0, r.BrakeMod) * swing, force = Math.Abs(along);
            double hold = HardG * G * Math.Min(1, c.GripBase / GroomedGrip) * c.Snow.turn;
            double turn = Math.Max(Math.Abs(steer) * Bend * force, into * hold);
            if (EdgeModel.WashesOut(r, dt, c.Spd, c.DeepPow, into * (1 - hold / (HardG * G)), r.BrakeSide)) { along = side = 0; return; }
            side += (Geom2D.Sign(steer) * turn - side) * k;
            along = Geom2D.Sign(along) * Math.Sqrt(Math.Max(force * force / 4, force * force - turn * turn * k));
        }
    }
}
