namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// How one weather's flakes look and fall, for the Snowfall pass (SnowParticles.shader): a flake's sprite is
    /// <see cref="Least"/> to Least + <see cref="Spread"/> metres across, the snow in it about 0.55 of that.
    /// </summary>
    public readonly struct Flakes
    {
        /// <summary>the smallest sprite, and how much wider the biggest is (m)</summary>
        public readonly double Least, Spread;
        /// <summary>the slowest fall, and how much faster the fastest is (m/s)</summary>
        public readonly double Fall, FallSpread;
        /// <summary>the share of <see cref="WindClock.Drift"/> they ride</summary>
        public readonly double Drift;
        /// <summary>
        /// the side of the cube round the camera they fall in (m), a whole share of the grey flakes' 60 so the wrap of the drift
        /// fits both: the same flakes in a smaller one are denser
        /// </summary>
        public readonly double Box;
        /// <summary>lit by the sun, dark in its shadows; else one grey for all, as under a grey sky (TS Snow.ts)</summary>
        public readonly bool Sunlit;

        Flakes(double least, double spread, double fall, double fallSpread, double drift, double box, bool sunlit)
        {
            Least = least; Spread = spread; Fall = fall; FallSpread = fallSpread; Drift = drift; Box = box; Sunlit = sunlit;
        }

        /// <summary>TS Snow.ts: big soft flakes on the wind's whole gust</summary>
        static readonly Flakes Grey = new Flakes(0.035, 0.07, 1.1, 0.9, 1, 60, false);

        /// <summary>
        /// Fine flakes in calm air, thick enough round the camera to read as snowfall against dark trees. The fall is that of real
        /// snowflakes 2 to 10 mm across, 0.8 D^0.16 (Locatelli and Hobbs 1974, aggregates of dendrites); the drift is slowed to the
        /// wind this weather sounds.
        /// </summary>
        static readonly Flakes Sunny = new Flakes(0.022, 0.03, 0.8, 0.4,
            WindClock.BaseSpeed(Cover.SunnySnow) / WindClock.DriftPeak, 30, true);

        public static Flakes Of(Cover c) => c == Cover.SunnySnow ? Sunny : Grey;
    }
}
