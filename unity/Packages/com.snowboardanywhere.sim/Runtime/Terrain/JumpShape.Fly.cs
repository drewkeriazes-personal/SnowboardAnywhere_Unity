using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The jump as another rider takes it, by the numbers it was built with: the speed a glide brings to the lip, the speed to
    /// have further up for that, and the flight.
    /// </summary>
    public sealed partial class JumpShape
    {
        /// <summary>
        /// the flight is stepped at this until it meets the snow, then halved down to it (s); no jump keeps anyone up longer
        /// </summary>
        const double FlyStep = 0.02, MaxFly = 10;

        /// <summary>
        /// The speed at the lip (m/s, as <see cref="ClearSpeed"/>) of a rider `s` m along the line, before the lip, at `v` over the map
        /// who glides straight on without pumping; 0 when he never gets there
        /// </summary>
        public double LipFrom(double s, double v, IGround ground)
        {
            var still = new PumpGlide();
            still.Start(s, 0, PumpTune.Off);
            return GlideFrom(s, v * v, ground, JumpGlide.Snow, still);
        }

        /// <summary>
        /// the speed over the map `back` m above the run-in that glides to `lip` m/s at the lip; 0: a standing start does
        /// </summary>
        public double SpeedAbove(double lip, double back, IGround ground)
        {
            double Height(double up) { PointAt(-up, out double x, out double y); return ground.groundHeight(x, y); }
            double v2 = RunInSquare(lip), below = Height(0);
            for (double up = 0; up < back && v2 > 0;)
            {
                double step = Math.Min(1, back - up), here = Height(up += step);
                v2 = JumpGlide.Up(v2, (here - below) / step, JumpGlide.Snow, step);
                below = here;
            }
            return Math.Sqrt(Math.Max(0, v2));
        }

        /// <summary>the flight of a rider with `lip` m/s at the lip, straight down the line; an empty one when he has no speed</summary>
        public JumpFlight Fly(double lip)
        {
            double speed = lip * Spec.LipBoost, up = speed * LipSlope;
            if (!(speed > 0)) return default;
            double Over(double t) => LipRise + up * t - G * t * t / 2 - Level(LipS + speed * t);
            double after = FlyStep;
            while (after < MaxFly && Over(after) >= 0) after += FlyStep;
            double before = after - FlyStep;
            for (int i = 0; i < 30; i++)
            {
                double mid = (before + after) / 2;
                if (Over(mid) >= 0) before = mid; else after = mid;
            }
            double down = LipS + speed * after;
            const double either = 0.1;
            double slope = (Level(down + either) - Level(down - either)) / (2 * either);
            return new JumpFlight(speed, up, after, down, Landed(speed, up - G * after, slope));
        }

        /// <summary>the speed over the map he keeps coming down clean at `vx` along and `vz` up on snow of `slope`</summary>
        static double Landed(double vx, double vz, double slope)
        {
            double square = 1 + slope * slope, into = Math.Max(0, vx * slope - vz) / Math.Sqrt(square);
            return (vx + vz * slope) / square * Math.Max(0, 1 - Tricks.CleanCost - into * Tricks.CleanCostPerImpact);
        }
    }
}
