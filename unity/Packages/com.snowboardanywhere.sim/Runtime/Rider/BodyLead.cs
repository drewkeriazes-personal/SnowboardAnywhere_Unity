using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How the body turns about its own length for what the board is asked to do, for the drawn pose (rad, + right): the chest goes
    /// first, the hips half as far, the board after them, and the head looks further round still. Nothing in the ride reads it.
    /// </summary>
    public readonly struct BodyLead
    {
        /// <summary>how far ahead of a spin the chest is (s of it), and the head past the chest (s, and its most in rad)</summary>
        const double ChestAhead = 0.16, HeadAhead = 0.1, HeadMost = 0.5;
        /// <summary>the chest starts this far (rad) toward the side of a full squeeze, less as the board comes round to it</summary>
        const double Kick = 0.45;

        /// <summary>the chest ahead of the board, and the head ahead of the chest</summary>
        public readonly double Chest, Head;
        /// <summary>the board turned under him in the air, his chest left along his travel: how far</summary>
        public readonly double Under;

        internal BodyLead(double chest, double head, double under) { Chest = chest; Head = head; Under = under; }

        /// <summary>of the step just taken; `rate` is the air's spin (rad/s, 0 on the snow)</summary>
        internal static BodyLead Of(Rider r, double rate)
        {
            var s = r.Triggers;
            if (!Swing.On(r) || r.Crashed > 0 || r.Grinding) return new BodyLead(rate * ChestAhead, Ahead(rate), 0);
            // spun on the snow, the turn is the board's own
            if (s.Flat) rate = s.TurnRate;
            double want = r.OnGround ? (s.Buttering ? 0 : s.Side * Swing.Across(s.Depth)) : s.Spinning ? 0 : s.Spin;
            double turned = r.BrakeSide * Geom2D.SmoothStep(r.BrakeAmt, 0, 1);
            double left = want == 0 || (want - turned) * want < 0 ? 0 : want - turned;
            bool round = Math.Abs(want) >= 1; // on his way into a spin: all of him goes
            double under = r.OnGround || round || s.Spinning ? 0 : RiderMath.Wrap(r.BoardYaw - r.Heading);
            return new BodyLead(rate * ChestAhead + left * Kick, Ahead(rate), under);
        }

        static double Ahead(double rate) => Math.Max(-HeadMost, Math.Min(HeadMost, rate * HeadAhead));
    }
}
