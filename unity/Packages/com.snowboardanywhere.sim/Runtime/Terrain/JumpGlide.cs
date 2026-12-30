using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A straight glide on groomed snow in plain energy, by the ride's own snow and upright air drag: down or up the hill a metre
    /// at a time, up a kicker, and off its lip. Speeds down the hill are over the map, which is what gravity and drag change there.
    /// </summary>
    public static class JumpGlide
    {
        const double G = 9.81, D2R = Math.PI / 180;
        internal static readonly double Snow = new SnowState().drag0;
        static readonly double Air = Tuning.FeelBoard.Aero;

        /// <summary>
        /// how fast the speed over the map grows (m/s²) at `v` on snow that falls `drop` m a metre: what the squares below add up
        /// </summary>
        public static double Pull(double v, double drop) => G * drop / (1 + drop * drop) - Snow - Air * v * v;

        /// <summary>the squared speed a metre further down, after a fall of `drop` m over it; 0: he stops</summary>
        public static double Down(double v2, double drop) => Over(v2, drop, 1);

        /// <summary>as above over `length` m</summary>
        public static double Over(double v2, double drop, double length) => Down(v2, drop, Snow, length);

        /// <summary>as above on snow of another drag, over `length` m that fall `drop` m each</summary>
        public static double Down(double v2, double drop, double snow, double length) =>
            Math.Max(0, v2 * Math.Exp(-2 * Air * length) + 2 * length * (G * drop / (1 + drop * drop) - snow));

        /// <summary>the squared speed a metre back up, before a fall of `drop` m; 0 or less: from a standstill within that metre</summary>
        public static double Up(double v2, double drop) => Up(v2, drop, Snow);

        /// <summary>as above on snow of another drag, over `length` m that fall `drop` m each</summary>
        public static double Up(double v2, double drop, double snow, double length = 1) =>
            (v2 - 2 * length * (G * drop / (1 + drop * drop) - snow)) * Math.Exp(2 * Air * length);

        /// <summary>
        /// The speed at a lip of `lipDeg` (horizontal m/s, what the rider's Speed reads there) for `start` m/s at the run-in's start
        /// on a hill of `hillDeg`: the kicker's `climb` and its drag over `length` m
        /// </summary>
        public static double ToLip(double start, double hillDeg, double lipDeg, double climb, double length) =>
            ToLip(start, hillDeg, lipDeg, climb, length, Snow);

        public static double ToLip(double start, double hillDeg, double lipDeg, double climb, double length, double snow)
        {
            double v = start / Math.Cos(hillDeg * D2R); // up the kicker it is his speed along the snow
            return UpFace(v * v, lipDeg, climb, length, snow);
        }

        /// <summary>the speed over the map at the lip from `v2` (squared, along the kicker), with `climb` and `length` left</summary>
        public static double UpFace(double v2, double lipDeg, double climb, double length, double snow)
        {
            v2 = v2 * Math.Exp(-2 * Air * length) - 2 * (G * climb + snow * length);
            return v2 > 0 ? Math.Sqrt(v2) * Math.Cos(lipDeg * D2R) : 0;
        }

        /// <summary>the squared speed at the run-in's start that gives `lip` m/s at the lip: <see cref="ToLip"/> the other way</summary>
        public static double FromLip(double lip, double hillDeg, double lipDeg, double climb, double length)
        {
            double v = lip / Math.Cos(lipDeg * D2R), level = Math.Cos(hillDeg * D2R);
            return (v * v + 2 * (G * climb + Snow * length)) * Math.Exp(2 * Air * length) * level * level;
        }

        /// <summary>
        /// The horizontal speed at the lip that flies `ahead` m on to a point `rise` m over it (projectile physics, leaving up `slope`
        /// with `boost` times the speed); NaN when no speed does
        /// </summary>
        public static double LipSpeed(double ahead, double rise, double slope, double boost)
        {
            double lift = ahead * slope - rise;
            return lift > 0 ? Math.Sqrt(G * ahead * ahead / (2 * lift)) / boost : double.NaN;
        }
    }
}
