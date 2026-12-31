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
        /// <summary>how far over he was lately (0 to 1): the more, the more weight there is to bring across</summary>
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
        /// the board's pace while his weight is on its way, as a share of <see cref="EdgeModel.RollRate"/>: coming off a full edge before he is
        /// ahead of it (from flat he has nothing to bring across), and what each half of its width he is ahead by adds
        /// </summary>
        const double Start = 0.4, Pull = 0.8;
        /// <summary>coming off a full edge, by how much it goes with his weight near flat and not with the stick</summary>
        const double Hang = 0.7;
        /// <summary>how long an edge he has left still counts (s)</summary>
        const double Forget = 0.5;
        /// <summary>slower for each m/s up to `Fastest`, and in deep powder, which holds the board</summary>
        const double PerSpeed = 0.004, Fastest = 30, Deep = 0.1;
        /// <summary>and quicker in moguls of `Big` (m): each bump has the board light for a moment, and he turns it there</summary>
        const double Light = 0.4, Big = 0.4;

        internal static bool On(Rider r) => r.Discipline == Discipline.Board && Swing.On(r);

        /// <summary>
        /// his limits here. None in the spin on the snow: there the board turns under him while he stays where he is, so its edges
        /// swap without his weight going over (<see cref="SnowSpin"/>)
        /// </summary>
        static EdgeTune Tune(Rider r) => r.Triggers.Flat ? EdgeTune.Off : r.EdgeTune;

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
            Move(ref w, ref r.Edge, Pace(r, roll), Tune(r), dt);
        }

        /// <summary>
        /// the most edge (rad) his weight stands on, on the side the board is on: the turn is no more than that edge's. Without end
        /// where his weight does not move the edge
        /// </summary>
        internal static double Stands(Rider r) => Stands(r, r.WeightAcross, r.Edge);

        static double Stands(Rider r, in WeightAcross w, double edge) =>
            On(r) && Tune(r).Waits && w.Full > 0 && w.Step >= r.Steps - 1
                ? Math.Max(0, w.At * Geom2D.Sign(edge)) * w.Holds : double.PositiveInfinity;

        /// <summary>
        /// how far his weight is behind the steer: the small turn a steer makes at speed comes from his weight, so the stick never turns
        /// the board ahead of him. 0 where the steer makes it at once
        /// </summary>
        internal static double Behind(Rider r, double steer) => On(r) && r.WeightAcross.Full > 0 ? r.WeightAcross.At - steer : 0;

        static double Pace(Rider r, double roll) =>
            roll / (1 + PerSpeed * Math.Min(Fastest, r.Speed)) * (1 - Deep * Math.Min(1, Math.Max(0, r.Snow.powder)))
            * (1 + Light * Math.Min(1, Math.Max(0, r.Surface.Moguls) / Big));

        static void Move(ref WeightAcross w, ref double edge, double roll, EdgeTune tune, double dt)
        {
            w.At = BalanceWeight.Toward(w.At, ref w.Rate, w.Ask, tune.Push, dt);
            w.Holds = w.Full + Math.Max(0, w.Holds - w.Full) * (1 - Math.Min(1, dt * EdgeEase));
            double stands = edge / w.Full, left = Math.Min(1, Math.Abs(w.Ask - w.At));
            // of the edge a swing leaves him: what it takes away is not his weight going over
            double ahead = Math.Max(0, (w.At * w.Free - stands) * Math.Sign(w.Ask * w.Free - stands));
            w.Over = Math.Max(Math.Min(1, Math.Abs(stands)), w.Over - dt / Forget);
            double pace = 1 - (1 - Start) * left * w.Over + Pull * ahead;
            double share = w.Ask + (w.At - w.Ask) * Hang * w.Over * Math.Max(0, 1 - Math.Abs(w.At));
            double most = roll * pace * dt;
            double goes = Math.Max(-most, Math.Min(most, (share * w.Free * w.Full - edge) * Math.Min(1, dt * EdgeEase)));
            // it waits for him, and is never pulled back to him
            double way = Geom2D.Sign(goes), room = Math.Max(0, (w.At * w.Free - stands) * way + tune.Ankle) * w.Full;
            edge += way * Math.Min(Math.Abs(goes), room);
        }

        /// <summary>
        /// the edge `lead` seconds from now if the stick holds, or sends him to `ask`, and the most of it his weight stands on by then
        /// </summary>
        internal static double Ahead(Rider r, double lead, double roll, double? ask, out double stands)
        {
            var w = r.WeightAcross;
            w.Ask = ask ?? w.Ask;
            int n = (int)Math.Ceiling(lead / 0.02);
            double e = r.Edge, pace = Pace(r, roll);
            var tune = Tune(r);
            for (int i = 0; i < n; i++) Move(ref w, ref e, pace, tune, lead / n);
            stands = Stands(r, w, e);
            return e;
        }

        /// <summary>how far his weight is ahead of the board on its way over, + to its right (-1 to 1)</summary>
        internal static double Lead(Rider r)
        {
            var w = r.WeightAcross;
            return w.Full <= 0 ? 0 : Math.Max(-1, Math.Min(1, w.At * w.Free - r.Edge / w.Full));
        }
    }
}
