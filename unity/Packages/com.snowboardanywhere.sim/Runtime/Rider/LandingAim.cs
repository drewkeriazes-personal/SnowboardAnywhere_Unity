using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>what made a landing a slam</summary>
    public enum SlamReason { Hard, Sideways, Flip }

    /// <summary>
    /// How a rider in the air would land if he came down as he is, by the limits <see cref="Tricks.Touch"/> judges with. Only
    /// read, by the HUD. Unity-only (no TS twin).
    /// </summary>
    public static class LandingAim
    {
        /// <summary>the board this far off its travel (rad), either way round, still lands clean</summary>
        public static readonly double Clean = Math.Acos(Tricks.CleanAlong);

        /// <summary>how far the board is off his travel to its nearer end (rad, -PI/2 to PI/2, + turned right)</summary>
        public static double Off(Rider r)
        {
            // out of a pipe the board turns with his line, so with no spin it lands along his travel (PipeAir)
            double off = r.Pipe.Air != null ? r.Spin : Geom2D.Length(r.Vx, r.Vy) > 0.5 ? r.Heading - Math.Atan2(r.Vx, r.Vy) : 0;
            return off - Math.Round(off / Math.PI) * Math.PI;
        }

        /// <summary>the board's turn lands clean: near enough his travel, or hardly spun</summary>
        public static bool Lined(Rider r)
            => Math.Abs(Off(r)) < Clean || r.Pipe.Air == null && Tricks.OffWhole(r.Spin) < Tricks.CleanSpin;

        /// <summary>his flip lands clean</summary>
        public static bool Upright(Rider r) => Tricks.OffWhole(r.Flip) <= FlipClean;

        /// <summary>
        /// how long until he is down (s), over snow `ground` high under him that goes on at its slope there. Out of a pipe, whose
        /// snow is not that, 0 once he is falling
        /// </summary>
        public static double Time(Rider r, double ground)
        {
            if (r.Pipe.Air != null) return r.Vz < 0 ? 0 : double.PositiveInfinity;
            var n = r.Normal;
            double rise = r.Vz + (r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]);
            return (rise + Math.Sqrt(rise * rise + 2 * G * Math.Max(0, r.Z - ground))) / G;
        }

        /// <summary>
        /// why the landing `l` was a slam. A drop too big is judged before the angle: straight, he would have gone down too
        /// </summary>
        public static SlamReason Slam(in Landing l) =>
            Tricks.OffWhole(l.Flip * D2R) > FlipCrash ? SlamReason.Flip
            : l.Impact <= Tricks.SlamImpact && l.Off * D2R > Clean ? SlamReason.Sideways : SlamReason.Hard;

        /// <summary>he is coming onto a rail or box, which takes the board by its own rules</summary>
        public static bool OntoJib(Rider r) => r.Rail.Asked || r.Rail.BoundAt >= 0 && r.Rail.BoundAt >= r.Steps - 1;
    }
}
