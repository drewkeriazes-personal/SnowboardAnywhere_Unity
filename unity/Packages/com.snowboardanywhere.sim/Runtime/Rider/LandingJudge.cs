using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What was wrong with a landing: nothing, too hard for his legs, the squat too late to soak it, the spin short of an end of the
    /// board or past it, the board across with hardly a spin, a flip not round, or how he left a rail
    /// </summary>
    public enum LandingFault { None, Hard, LateGrab, UnderRotated, OverRotated, Across, Flip, Rail }

    /// <summary>A touchdown as it is judged. Angles in rad.</summary>
    internal struct Touchdown
    {
        /// <summary>the speed into the snow (m/s)</summary>
        public double Impact;
        /// <summary>the board along his travel (the cosine), and off it to its nearer end, + turned right</summary>
        public double Align, Off;
        public double Spin, Flip, Air;
        /// <summary>how much of it he soaks, and how much of a bump field it is (0..1)</summary>
        public double Absorb, Bumps;
        /// <summary>
        /// off a kicker, the drop over the one that is a fall (<see cref="AirTune.Drop"/>); 0 off anything else. It stands in for
        /// what straight legs take: a jump ridden at its sign's speed lands clean with nothing held
        /// </summary>
        public double Kicker;
        /// <summary>what tipping off a rail left to pay (<see cref="GrindState.TipOff"/>)</summary>
        public double TipOff;
        /// <summary>he left a rail with the board turned: landing that is the trick, so even off a small drop the angle is judged</summary>
        public bool OffRail;
        public bool Grab, Pipe;
        /// <summary>popped off a kicker (<see cref="Rider.PoppedKicker"/>)</summary>
        public bool Popped;
        /// <summary>the share of a clean landing's fixed cost he pays</summary>
        public double CleanShare;
    }

    /// <summary>How a landing went and what it does to him.</summary>
    internal struct Verdict
    {
        public LandingQuality Quality;
        public LandingFault Fault;
        /// <summary>the share of his speed it costs, when he rides it out</summary>
        public double Cost;
        /// <summary>the leading edge caught, so he goes over it sideways</summary>
        public bool Catches;
        /// <summary>the board snaps to his travel, where a smaller angle slides round</summary>
        public bool Snaps;
        /// <summary>a wobble: the jolt is at least that of one</summary>
        public bool Wobbles;
    }

    /// <summary>
    /// Judges a landing. In Realistic on the hill the drop is measured against his legs, soaked or straight, and the rotation left is
    /// clean, costs more the further off it is, then catches an edge (<see cref="LandTune"/>). Anywhere else the first rules hold:
    /// an angle that is clean or not, and one speed that is a slam.
    /// </summary>
    internal static class LandingJudge
    {
        /// <summary>the share of the drop that is a fall where a landing starts to go wrong</summary>
        internal const double HardFrom = 0.8;
        /// <summary>what a landing just short of a fall costs over a clean one, for the drop and for the angle (share of the speed)</summary>
        const double HardCost = 0.3;
        internal const double TurnCost = 0.4;
        /// <summary>the share of the cost and the jolt a full soak takes out</summary>
        internal const double SoakShare = 0.5;
        /// <summary>
        /// a hop never catches, or turning across to check speed would: a flat pop is 0.56 s of air and 2.8 m/s into the snow. The air
        /// counts too because a park jump's landing meets him softer than a hop does
        /// </summary>
        const double HopAir = 0.7, HopImpact = 3.5;

        internal static Verdict Judge(in Touchdown t, LandTune tune) => tune.On && !t.Pipe ? OnTheHill(t, tune) : FirstRules(t);

        static Verdict OnTheHill(in Touchdown t, LandTune tune)
        {
            double drop = LandTune.Drop(t.Impact), off = Math.Abs(t.Off) / D2R, flipOff = Tricks.OffWhole(t.Flip);
            bool spun = t.OffRail || Math.Abs(t.Spin) >= Tricks.CleanSpin;
            double turn = spun ? Share(off, tune.Clean, tune.Catch) : 0;
            double hit = drop / tune.Limit(t.Popped || t.Kicker > 0 ? 1 : t.Absorb, t.Bumps);
            bool rail = t.TipOff >= Grind.SketchyAt, flip = flipOff > FlipClean;
            bool hop = !t.OffRail && t.Air <= HopAir && t.Impact <= HopImpact;
            bool falls = t.TipOff >= Grind.FallAt || flipOff > FlipCrash || hit >= 1 || t.Kicker >= 1;
            // a drop too big is judged before the angle: straight, he would have gone down too
            bool catches = !falls && turn >= 1 && !hop;
            double hardAt = falls ? 1 : HardFrom, kickerAt = falls ? 1 : 0.5;
            bool hard = hit >= hardAt || t.Kicker >= kickerAt;
            bool wobbles = rail || flip || t.Kicker >= 0.5;

            var v = new Verdict { Catches = catches, Wobbles = wobbles };
            if (t.TipOff >= (falls ? Grind.FallAt : Grind.SketchyAt)) v.Fault = LandingFault.Rail;
            else if (flipOff > (falls ? FlipCrash : FlipClean)) v.Fault = LandingFault.Flip;
            else if (hard)
            {
                bool saved = t.Absorb > 0 && t.Absorb < 1 && t.Kicker < kickerAt && drop < hardAt * tune.Limit(1, t.Bumps);
                v.Fault = saved ? LandingFault.LateGrab : LandingFault.Hard;
            }
            else if (turn > 0) v.Fault = Turned(t);
            v.Quality = falls || catches ? LandingQuality.Crash : v.Fault == LandingFault.None ? LandingQuality.Clean : LandingQuality.Sketchy;
            v.Snaps = falls || !catches && (rail || flip || spun && Math.Abs(t.Off) > LandingAim.SlidesTo);
            v.Cost = (wobbles ? WobbleCost(t.Impact)
                    : Tricks.CleanCost + t.Impact * Tricks.CleanCostPerImpact + HardCost * Share(hit, HardFrom, 1) + TurnCost * turn * turn)
                * (1 - SoakShare * t.Absorb);
            return v;
        }

        static Verdict FirstRules(in Touchdown t)
        {
            // in a pipe the board's own angle is known, so having spun little excuses nothing
            double spinOff = t.Pipe ? Math.PI : Tricks.OffWhole(t.Spin), flipOff = Tricks.OffWhole(t.Flip);
            bool sketchy = flipOff > FlipClean && flipOff <= FlipCrash || t.TipOff >= Grind.SketchyAt;
            bool clean = (t.Align > Tricks.CleanAlong || spinOff < Tricks.CleanSpin && !t.OffRail) && flipOff <= FlipClean && !sketchy;
            bool slam = t.Impact > Tricks.SlamImpact || (!clean && !sketchy && t.Impact > 8 && !t.Grab) || flipOff > FlipCrash
                || t.TipOff >= Grind.FallAt || t.Kicker >= 1;
            if (t.Kicker >= 0.5) { clean = false; sketchy = true; }
            return new Verdict
            {
                // neither clean nor a slam: a wobble or an off-line touchdown, both ridden away with a speed penalty
                Quality = slam ? LandingQuality.Crash : clean ? LandingQuality.Clean : LandingQuality.Sketchy,
                Fault = t.TipOff >= (slam ? Grind.FallAt : Grind.SketchyAt) ? LandingFault.Rail
                    : flipOff > (slam ? FlipCrash : FlipClean) ? LandingFault.Flip
                    : t.Impact > Tricks.SlamImpact || t.Kicker >= 0.5 ? LandingFault.Hard
                    : clean ? LandingFault.None : Turned(t),
                Cost = clean ? Tricks.CleanCost * t.CleanShare + t.Impact * Tricks.CleanCostPerImpact
                    : sketchy ? WobbleCost(t.Impact) : 0.5 + t.Impact * 0.03,
                Snaps = !clean,
                Wobbles = sketchy,
            };
        }

        static double WobbleCost(double impact) => 0.3 + impact * 0.03;

        /// <summary>which way the board is off: short of the end it was turning to, past it, or never turned</summary>
        static LandingFault Turned(in Touchdown t) => Math.Abs(t.Spin) < Tricks.CleanSpin ? LandingFault.Across
            : t.Off * t.Spin < 0 ? LandingFault.UnderRotated : LandingFault.OverRotated;

        /// <summary>how far `x` is from `a` to `b`, 0..1</summary>
        internal static double Share(double x, double a, double b) => Math.Max(0, Math.Min(1, (x - a) / (b - a)));
    }
}
