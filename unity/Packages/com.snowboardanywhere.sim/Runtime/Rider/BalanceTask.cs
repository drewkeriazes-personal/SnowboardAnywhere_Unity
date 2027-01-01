using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How hard the balance is for what he is trying, in Realistic: a press, a butter or a grind made harder by its speed, the ground
    /// that comes up under him, the snow, the pitch and the trick. It runs the balance's own clock, so a hard one tips sooner, wanders
    /// more and answers the stick harder, and bumps push on it as he hits them. Nothing in it is chance: the same line ridden the same
    /// way is the same balance. Unity-only (no TS twin).
    /// </summary>
    public sealed class BalanceTask
    {
        /// <summary>the hardest it gets: a quick thumb can still answer it, for a while</summary>
        public const double Most = 3.2;
        /// <summary>on the snow: what speed adds and between which (m/s), the bumps, deep powder, no grip at all, the pitch (deg)</summary>
        const double Fast = 0.8, FastFrom = 6, FastFull = 22, Bumps = 1, Deep = 0.2, Slick = 0.5, Steep = 0.3, SteepFrom = 18, SteepFull = 40;
        /// <summary>a butter at its quickest, riding switch, and the share of it a press only just on has</summary>
        const double Turning = 0.3, Backward = 0.1, Light = 0.85;
        /// <summary>on a jib: what speed adds and between which (m/s), the steel under him, square across it, and just past a kink</summary>
        const double Quick = 0.4, QuickFrom = 6, QuickFull = 14, Round = 0.25, Bar = 0.2, Double = 0.1, Tube = 0.1, Narrow = 0.15, Square = 0.35, Kinks = 0.5;
        /// <summary>and the board going round at its quickest</summary>
        const double Spinning = 0.4;
        /// <summary>a box narrower than this is as hard as a rail to stay on (m)</summary>
        const double NarrowBox = 0.35;
        /// <summary>
        /// the change of his fall or climb (m/s) that is as rough as it gets when it all comes at once, how long that lasts (s), and
        /// the pull no board is without (m/s^2)
        /// </summary>
        const double RoughFull = 9, RoughFor = 0.6, Smooth = 4;
        /// <summary>the push of a bump on a press for each m/s it throws him, that of coming down, and the most one knock is</summary>
        const double Shove = 0.07, Slap = 0.11, KnockMost = 0.7;
        /// <summary>a kink's push on a rail for each m/s: of the balance he has, and to the side he drifts</summary>
        const double KinkTip = 0.1, KinkSide = 0.025;
        /// <summary>the wander on the snow against the drift, and the ground it comes from (m)</summary>
        const double Wander = 1.7, WaveA = 23, WaveB = 37;
        /// <summary>a press bucked into the air and landed within this long (s) goes on from where its balance was</summary>
        const double Again = 1;
        /// <summary>how fast the stick brings his weight round while a bump has him in the air (share of the balance, 1/s)</summary>
        const double InAir = 1.6;
        /// <summary>how long he takes to gather himself once a bump has thrown him out of a press (s)</summary>
        const double Gather = 0.6;

        /// <summary>a knock comes in over this long (s): quick, but seen and met on its way</summary>
        const double KnockFor = 0.07;

        double _vz, _bump, _landed, _due, _left, _leftFor = Again;
        bool _down = true, _landing;
        JibShape _jib;

        /// <summary>how many times as fast the balance runs as in a slow press on a groomer; 1 when he balances nothing</summary>
        public double Difficulty { get; private set; } = 1;
        /// <summary>how rough it has just been under him, 0 to 1</summary>
        public double Rough { get; private set; }

        internal static bool On(Rider r) => r.JumpMode == JumpMode.Real && r.PressMode != PressMode.Off && r.Discipline == Discipline.Board;

        internal void Clear()
        {
            _vz = _bump = _landed = _due = _left = 0; _leftFor = Again; _down = true; _jib = null;
            Rough = 0; Difficulty = 1;
        }

        /// <summary>before the balance is stepped: what the last step's ground did to him, and what he is trying on it</summary>
        internal void Step(Rider r, double dt, Input input)
        {
            _landing = r.OnGround && !_down && r.Rail.Jib == null;
            bool stayed = r.OnGround && _down && r.Rail.Jib == _jib;
            double thrown = r.Vz - _vz;
            // carving round or gathering speed changes how fast he drops too, but gently
            _bump = stayed ? Math.Sign(thrown) * Math.Max(0, Math.Abs(thrown) - Smooth * dt) : 0;
            _landed = _landing ? Math.Max(0, thrown) : r.OnGround ? _landed * Math.Exp(-dt / 0.1) : 0;
            Rough = Math.Min(1, Rough * (r.OnGround ? Math.Exp(-dt / RoughFor) : 1) + (Math.Abs(_bump) + (_landing ? _landed : 0)) / RoughFull);
            (_vz, _down, _jib) = (r.Vz, r.OnGround, r.Rail.Jib);
            if (On(r) && r.Pressing && !r.Loading && !r.OnGround)
                r.PressBalance = Math.Max(-0.95, Math.Min(0.95, r.PressBalance + Math.Max(-1, Math.Min(1, input.Balance)) * InAir * dt));
            // a touch of one step starts a press but has not balanced it yet
            if (r.Pressing && !r.Grinding && r.PressT > 0) { _left = r.PressBalance * r.PressDir; _leftFor = 0; }
            else
            {
                _leftFor += dt;
                _left *= Math.Exp(-dt / Gather);
            }
            Difficulty = r.Crashed > 0 ? 1 : r.Triggers.Flat ? OnSnow(r) : !On(r) ? 1
                : r.Grinding ? OnJib(r) : r.Pressing && !r.Loading ? OnSnow(r) : 1;
            if (r.Pressing) Difficulty *= r.Feel.Press;
        }

        double OnSnow(Rider r)
        {
            var s = r.Snow;
            double powder = s.powder * Math.Min(1, s.depth / 0.3);
            double hard = (1 + Fast * Geom2D.SmoothStep(r.Speed, FastFrom, FastFull)) * (1 + Bumps * Math.Max(Rough, r.Chop * 0.5))
                * (1 + Deep * powder) * (1 + Slick * Math.Max(0, 1 - s.grip)) * (1 + Steep * Geom2D.SmoothStep(r.SlopeDeg, SteepFrom, SteepFull))
                * (1 + Turning * Butter.Quickness(r)) * (r.Switch ? 1 + Backward : 1) * (Light + (1 - Light) * Geom2D.SmoothStep(Math.Abs(r.Lean), 0.5, 0.95));
            return Math.Min(Most, hard);
        }

        double OnJib(Rider r)
        {
            var j = r.Rail.Jib;
            double top = j.Type == JibType.Box ? 2 * j.HalfTop < NarrowBox ? Narrow : 0
                : j.Top == RailTop.Tube ? Tube : j.Top == RailTop.Double ? Double : j.Top == RailTop.FlatBar ? Bar : Round;
            // a wide top's calm and a press's weight are the grind's own (Grind.Haste)
            double hard = Grind.Haste(r) * (1 + top) * (1 + Square * Geom2D.SmoothStep(r.BrakeAmt, 0, 1)) * (r.Switch ? 1 + Backward : 1)
                * (1 + Quick * Geom2D.SmoothStep(r.Rail.Speed, QuickFrom, QuickFull)) * (1 + Kinks * Rough)
                * (1 + Spinning * RailTurn.Quickness(r));
            return Math.Min(Most, hard);
        }

        /// <summary>
        /// A press's balance one step on. `hold`: how much harder the time he has held it makes it; `runaway` and `pull`: what tips him on
        /// off centre and what deep snow does to his nose, before the difficulty
        /// </summary>
        internal double Press(Rider r, double dt, double hold, double runaway, double pull)
        {
            var (e, _) = PbLevel(r.PressMode);
            double b = r.PressBalance;
            // he comes into one as he left the last if a bump threw him out of that
            if (r.PressT <= dt * 1.5) { b = r.PressDir * (_leftFor < Again ? _left : 0); _due = r.PressDir * Slap * e * _landed; }
            else if (_landing) _due += r.PressDir * Slap * e * _landed; // a hop he rode it through
            // a rise under him loads the end he is on, a drop lets it go
            _due += r.PressDir * Shove * e * _bump;
            double drift = Wander * PbDrift * e * hold * Drift(r.X, r.Y) + pull;
            double tips = (Math.Abs(drift) + Math.Abs(runaway)) * Difficulty;
            return Knocked(b, dt) + ((drift + runaway) * Difficulty + BalanceWeight.Pull(r, r.PbCorr, tips)) / PressRange * dt;
        }

        /// <summary>
        /// the balance after what comes in of the knock this step. It takes a share of the balance he has left, so one alone never
        /// throws him, and a second before he has it back all but does
        /// </summary>
        double Knocked(double b, double dt)
        {
            _due = Math.Max(-KnockMost, Math.Min(KnockMost, _due));
            double by = _due * Math.Min(1, dt / KnockFor);
            _due -= by;
            return b * by > 0 ? b + by * Math.Max(0, 1 - Math.Abs(b)) : b + by;
        }

        internal static double Haste(Rider r) => On(r) ? r.Task.Difficulty : Grind.Haste(r);

        /// <summary>a kink in the steel: worse the further he leans already, so centred he rides over it</summary>
        internal static double Kink(Rider r, double side, double dt)
        {
            if (!On(r)) return 0;
            var t = r.Task;
            if (r.Rail.Time <= dt * 1.5) t._due = 0;
            t._due += Math.Abs(t._bump) * (KinkTip * r.Rail.Balance + KinkSide * side);
            return t.Knocked(r.Rail.Balance, dt) - r.Rail.Balance;
        }

        /// <summary>which end the ground here tips him to, -1 to 1: long low swells, so the same line always wanders the same</summary>
        static double Drift(double x, double y) =>
            0.6 * Math.Sin(2 * Math.PI * (x + y) / WaveA) + 0.4 * Math.Sin(2 * Math.PI * (x - y) / WaveB + 1.3);
    }
}
