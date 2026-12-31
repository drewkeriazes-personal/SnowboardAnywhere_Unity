using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// His weight across the board as he rides on an edge, -1 over the left one to 1 over the right: the other way his one weight
    /// goes, beside along the board in a press or over the rail in a grind, by the same law (<see cref="BalanceWeight"/>).
    /// </summary>
    public struct WeightAcross
    {
        public double At, Rate;
        /// <summary>where the stick sends him, and how much of that the board is free to follow (less as a brake or a swing takes it)</summary>
        public double Ask, Free;
        /// <summary>the edge a full stick asks for here (rad); 0 when his weight does not move the edge</summary>
        public double Full;
        /// <summary>how far over he was lately (0 to 1); only <see cref="EdgeShift.NoLimit"/> reads it</summary>
        public double Over;
        /// <summary>the edge a full lean holds (rad): <see cref="Full"/>, but it eases down as the edge does when that drops</summary>
        internal double Holds;
        internal int Step;
    }

    /// <summary>
    /// A change of edge in Realistic on a snowboard: the stick moves his weight, his weight takes the board through flat, the new
    /// edge comes up under him and the turn follows. His weight can only be pushed so hard (<see cref="EdgeTune"/>), so the further he
    /// goes the longer it takes, and neither the board nor the turn runs ahead of him; a small correction is his ankles' and quick.
    /// Unity-only (no TS twin); Classic, Arcade and skis roll at the TS game's rate.
    /// </summary>
    static class EdgeShift
    {
        /// <summary>
        /// with far to go the board is this far behind his weight (of the way from flat to full), but always rolls this much of it a
        /// second, so it answers at once
        /// </summary>
        const double Trail = 0.1, Begin = 1.5;
        /// <summary>slower for each m/s up to `Fastest`, and in deep powder, which holds the board</summary>
        const double PerSpeed = 0.004, Fastest = 30, Deep = 0.1;
        /// <summary>
        /// and quicker in moguls of `Big` (m), where each bump has him light for a moment and he turns there: the board, and how hard
        /// his weight can be pushed, which is what makes a dodge there late
        /// </summary>
        const double Light = 0.4, Lifts = 1.8, Big = 0.4;

        internal static bool On(Rider r) => r.Discipline == Discipline.Board && Swing.On(r);

        /// <summary>
        /// his limits here. None in the spin on the snow: there the board turns under him while he stays where he is, so its edges
        /// swap without his weight going over (<see cref="SnowSpin"/>). None in the pipe: he comes off his edge in the last
        /// moment under the lip, and later than that throws him out of the pipe
        /// </summary>
        static EdgeTune Tune(Rider r) => r.Triggers.Flat || r.InPipe ? EdgeTune.Off : r.EdgeTune;

        /// <summary>one step of his weight and the edge under it; `cap` is the edge a full stick asks for, `free` the share left to the edge</summary>
        internal static void Step(Rider r, double steer, double free, double cap, double roll, double dt)
        {
            ref var w = ref r.WeightAcross;
            // first step on the snow (a landing, a reset, off a rail): he stands over the edge he has
            if (w.Full <= 0 || w.Step != r.Steps - 1)
            {
                w.At = Math.Max(-1, Math.Min(1, r.Edge / cap)); w.Rate = w.Over = 0; w.Holds = cap;
            }
            w.Step = r.Steps; w.Ask = steer; w.Free = free; w.Full = cap;
            Move(ref w, ref r.Edge, Pace(r, roll), Push(r), Tune(r), dt);
        }

        /// <summary>his weight moves the edge now, not before a jump, a rail or a change of the trigger setting</summary>
        internal static bool Live(Rider r) => On(r) && r.WeightAcross.Full > 0 && r.WeightAcross.Step >= r.Steps - 1;

        /// <summary>
        /// the most edge (rad) his weight stands on, on the side the board is on: the turn is no more than that edge's. Without end
        /// where his weight does not move the edge
        /// </summary>
        internal static double Stands(Rider r) => Stands(r, r.WeightAcross, r.Edge);

        static double Stands(Rider r, in WeightAcross w, double edge) =>
            Live(r) && Tune(r).Waits ? Math.Max(0, w.At * Geom2D.Sign(edge)) * w.Holds : double.PositiveInfinity;

        /// <summary>
        /// what turns the board under him with no edge: his weight, and the stick for the share that is his feet's
        /// (<see cref="EdgeTune.Feet"/>), all of it where his weight has no limit
        /// </summary>
        internal static double Steers(Rider r, double steer) =>
            Live(r) ? r.WeightAcross.At + (steer - r.WeightAcross.At) * Tune(r).Feet : steer;

        /// <summary>
        /// how far his weight is behind `steers`: the small turn a steer makes at speed comes from his weight even with no limit on it.
        /// 0 where the steer makes it at once
        /// </summary>
        internal static double Behind(Rider r, double steers) => Live(r) ? r.WeightAcross.At - steers : 0;

        static double Pace(Rider r, double roll) =>
            roll / (1 + PerSpeed * Math.Min(Fastest, r.Speed)) * (1 - Deep * Math.Min(1, Math.Max(0, r.Snow.powder)))
            * (1 + Light * Bumps(r));

        static double Push(Rider r) => Tune(r).Push * (1 + Lifts * Bumps(r));

        static double Bumps(Rider r) => Math.Min(1, Math.Max(0, r.Surface.Moguls) / Big);

        static void Move(ref WeightAcross w, ref double edge, double roll, double push, EdgeTune tune, double dt)
        {
            w.At = BalanceWeight.Toward(w.At, ref w.Rate, w.Ask, push, dt);
            w.Holds = w.Full + Math.Max(0, w.Holds - w.Full) * (1 - Math.Min(1, dt * EdgeEase));
            edge += tune.Waits ? Rolls(w, edge, roll, tune.Ankle, dt) : NoLimit(ref w, edge, roll, dt);
        }

        /// <summary>
        /// how far the board rolls in one step. What is near is his ankles' and goes ahead of him; the further he still has to go, the
        /// more the board waits, until it trails his weight and his weight pulls it over
        /// </summary>
        static double Rolls(in WeightAcross w, double edge, double roll, double ankle, double dt)
        {
            double left = w.Ask * w.Free * w.Full - edge, way = Geom2D.Sign(left);
            // of the edge a swing leaves him: what it takes away is not his weight going over
            double ahead = (w.At * w.Free - edge / w.Full) * way;
            double far = Math.Max(0, Math.Min(1, Math.Abs(w.Ask - w.At) / ankle - 1));
            double room = Math.Max(ahead + ankle * (1 - far) - Trail * far, Begin * dt) * w.Full;
            double most = roll * (1 + Math.Max(0, ahead)) * dt;
            return way * Math.Min(room, Math.Min(most, Math.Abs(left) * Math.Min(1, dt * EdgeEase)));
        }

        /// <summary>
        /// The roll before his weight had a limit, for `-edge off`, the pipe and the spin on the snow. It is here to ride against the new one:
        /// once one is picked, this and <see cref="WeightAcross.Over"/> go, or <see cref="Rolls"/> does; the spin and the pipe need their own answer
        /// </summary>
        static double NoLimit(ref WeightAcross w, double edge, double roll, double dt)
        {
            const double start = 0.4, pull = 0.8, hang = 0.7, forget = 0.5;
            double stands = edge / w.Full, left = Math.Min(1, Math.Abs(w.Ask - w.At));
            double ahead = Math.Max(0, (w.At * w.Free - stands) * Math.Sign(w.Ask * w.Free - stands));
            w.Over = Math.Max(Math.Min(1, Math.Abs(stands)), w.Over - dt / forget);
            double pace = 1 - (1 - start) * left * w.Over + pull * ahead;
            double share = w.Ask + (w.At - w.Ask) * hang * w.Over * Math.Max(0, 1 - Math.Abs(w.At));
            double most = roll * pace * dt;
            return Math.Max(-most, Math.Min(most, (share * w.Free * w.Full - edge) * Math.Min(1, dt * EdgeEase)));
        }

        /// <summary>
        /// the edge `lead` seconds from now if the stick holds, or sends him to `ask`, and the most of it his weight stands on by then
        /// </summary>
        internal static double Ahead(Rider r, double lead, double roll, double? ask, out double stands)
        {
            var w = r.WeightAcross;
            w.Ask = ask ?? w.Ask;
            int n = (int)Math.Ceiling(lead / 0.02);
            double e = r.Edge, pace = Pace(r, roll), push = Push(r);
            var tune = Tune(r);
            for (int i = 0; i < n; i++) Move(ref w, ref e, pace, push, tune, lead / n);
            stands = Stands(r, w, e);
            return e;
        }

        /// <summary>how far his weight is ahead of the board on its way over, + to its right (-1 to 1)</summary>
        internal static double Lead(Rider r)
        {
            var w = r.WeightAcross;
            return !Live(r) ? 0 : Math.Max(-1, Math.Min(1, w.At * w.Free - r.Edge / w.Full));
        }
    }
}
