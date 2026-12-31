using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// How a rider in the air would land if he came down as he is, by the limits <see cref="LandingJudge"/> judges with. Only
    /// read, by the HUD and the pad. Unity-only (no TS twin).
    /// </summary>
    public static class LandingAim
    {
        /// <summary>the board this far off his travel (rad) slides round to it; any further across it snaps</summary>
        internal static readonly double SlidesTo = Math.Acos(Tricks.CleanAlong);
        /// <summary>how long before the snow he is told to bend his legs (s): the soak's own time and some to react in</summary>
        const double LowFrom = 0.9;
        static readonly double[] N = new double[3];

        static bool OnTheHill(Rider r) => r.LandTune.On && r.Pipe.Air == null;

        /// <summary>the board this far off its travel (rad), either way round, still lands clean</summary>
        public static double Clean(Rider r) => OnTheHill(r) ? r.LandTune.Clean * D2R : SlidesTo;

        /// <summary>how far the board is off his travel to its nearer end (rad, -PI/2 to PI/2, + turned right)</summary>
        public static double Off(Rider r)
        {
            // out of a pipe the board turns with his line, so with no spin it lands along his travel (PipeAir)
            double off = r.Pipe.Air != null ? r.Spin : Geom2D.Length(r.Vx, r.Vy) > 0.5 ? r.Heading - Math.Atan2(r.Vx, r.Vy) : 0;
            return off - Math.Round(off / Math.PI) * Math.PI;
        }

        /// <summary>the board's turn lands clean: near enough his travel, or hardly spun</summary>
        public static bool Lined(Rider r)
        {
            if (Math.Abs(Off(r)) < Clean(r)) return true;
            if (r.Rail.Crooked) return false;
            return OnTheHill(r) ? Math.Abs(r.Spin) < Tricks.CleanSpin : r.Pipe.Air == null && Tricks.OffWhole(r.Spin) < Tricks.CleanSpin;
        }

        /// <summary>his flip lands clean</summary>
        public static bool Upright(Rider r) => Tricks.OffWhole(r.Flip) <= FlipClean;

        /// <summary>
        /// how long until he is down (s), over snow `ground` high under him that goes on at its slope there. Out of a pipe, whose
        /// snow is not that, 0 once he is falling
        /// </summary>
        public static double Time(Rider r, double ground)
        {
            if (r.Pipe.Air != null) return r.Vz < 0 ? 0 : double.PositiveInfinity;
            return Time(r, r.Normal, r.Z - ground);
        }

        /// <summary>until he meets a plane of normal `n`, `over` m over it now</summary>
        static double Time(Rider r, double[] n, double over)
        {
            double rise = r.Vz + (r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]);
            return (rise + Math.Sqrt(rise * rise + 2 * G * Math.Max(0, over))) / G;
        }

        /// <summary>
        /// his legs are straight and he is about to come down too hard for that. The snow is read where he will meet it: under him
        /// now it may still be the lip he left
        /// </summary>
        public static bool GetLow(Rider r)
        {
            if (r.OnGround || r.Soaking || r.Crashed > 0 || r.Unstrapped || !OnTheHill(r) || OntoJib(r)
                || r.PoppedKicker || r.OffKicker && r.AirTune.Drop > 0) return false; // off a kicker bent legs change no limit
            double x = r.X, y = r.Y, t = 0;
            for (int i = 0; i < 3; i++)
            {
                double z = r.Pack.groundHeight(x, y);
                r.Pack.groundNormal(x, y, N);
                double up = Math.Max(0.2, N[2]);
                t = Time(r, N, r.Z - z + (N[0] * (r.X - x) + N[1] * (r.Y - y)) / up);
                if (!(t < 2 * LowFrom)) return false;
                x = r.X + r.Vx * t; y = r.Y + r.Vy * t;
            }
            double into = -(r.Vx * N[0] + r.Vy * N[1] + (r.Vz - G * t) * N[2]);
            return t <= LowFrom && into > 0
                && LandTune.Drop(into) >= LandingJudge.HardFrom * r.LandTune.Limit(0, Jumps.Bumps(r));
        }

        /// <summary>he is coming onto a rail or box, which takes the board by its own rules</summary>
        public static bool OntoJib(Rider r) => r.Rail.Asked || r.Rail.BoundAt >= 0 && r.Rail.BoundAt >= r.Steps - 1;
    }
}
