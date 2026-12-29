using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>FEAT-159: the day's snowpack (sim/Snowpack.ts SnowpackState)</summary>
    public sealed class SnowpackState
    {
        /// <summary>settled base at REF_Z (m)</summary>
        public double @base;
        /// <summary>new and loose snow on top, the same everywhere (m)</summary>
        public double fresh;
        /// <summary>how much a south face loses at most (0..1)</summary>
        public double sun;
        /// <summary>one depth everywhere (m), or null</summary>
        public double? @override;
    }

    /// <summary>
    /// FEAT-159: how deep the snowpack is at a spot (m from the ground to the snow surface): sim/Snowpack.ts line for line
    /// (the design notes are there). The shader half (SNOWPACK_GLSL, snowpackUniform) and snowpackChanged stay with the
    /// renderer.
    /// </summary>
    public static class Snowpack
    {
        /// <summary>settled base at REF_Z (m) by month 1..12 (index 0 repeats December)</summary>
        static readonly double[] SEASON_BASE = { 1.0, 1.25, 1.45, 1.6, 1.4, 0.6, 0.05, 0, 0, 0, 0.1, 0.45, 1.0 };
        const double REF_Z = 3000;
        const double Z_LO = 2450, K_LO = 0.35, K_PER_KM = 1.18, K_MIN = 0.2, K_MAX = 1.25;
        const double SOUTH = 0.4, SOUTH_SPRING = 0.6, NORTH = 0.1;
        const double ASPECT_SLOPE = 0.35;
        const double NEW_SNOW = 0.35, FRESH_DAY = 0.1;
        // canopy interception (docs/research/canopy-snow.md section 2): a closed stand holds up to HoldShare of a storm,
        // at most HoldMax (m, about 10 mm of water), and has BaseLoss less settled base (Fraser, Colorado: 20 to 36 % less)
        const double HoldShare = 0.6, HoldMax = 0.12, BaseLoss = 0.3;

        static double clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>the day's snowpack: month 1..12, FEAT-077's snow conditions, FEAT-105's new snow cover 0..1</summary>
        public static SnowpackState snowpackState(double month, SnowDay day, double newSnow, double? @override = null)
        {
            double m = Math.Floor(month + 0.5);
            int i = m >= 1 && m <= 12 ? (int)m : 0;
            return new SnowpackState
            {
                @base = SEASON_BASE[i] / elevationK(REF_Z),
                fresh = NewSnow(newSnow, day),
                sun = day == SnowDay.spring ? SOUTH_SPRING : SOUTH,
                @override = @override,
            };
        }

        /// <summary>
        /// <paramref name="day"/> with no new snow, for what is placed in the snowpack: a storm grows the new snow every frame,
        /// and following it would place it all again
        /// </summary>
        public static SnowpackState Settled(SnowpackState day) =>
            new SnowpackState { @base = day.@base, fresh = 0, sun = day.sun, @override = day.@override };

        /// <summary>whether two snowpacks are the same but for their new snow</summary>
        public static bool SameSettled(SnowpackState a, SnowpackState b) =>
            a.@base == b.@base && a.sun == b.sun && a.@override == b.@override;

        /// <summary>the new and loose snow on open ground (m) from a new snow cover 0..1 and the snow conditions</summary>
        public static double NewSnow(double cover, SnowDay day) => NEW_SNOW * clamp(cover, 0, 1) + (day == SnowDay.fresh ? FRESH_DAY : 0);

        /// <summary>
        /// How much of <paramref name="newSnow"/> (m on open ground) a stand of canopy score <paramref name="stand"/> (the
        /// pack's 10 m canopy grid, 0 open .. 1 closed and tall) holds in its crowns (m): nearly the closure share of a small
        /// storm, less of a big one once the boughs are full. A stand past 1 reads as 1; below 0 or NaN as 0.
        /// </summary>
        public static double Held(double stand, double newSnow) => Stand(stand) * Math.Min(HoldShare * newSnow, HoldMax);

        /// <summary>the share of <paramref name="newSnow"/> (m) reaching the ground under <paramref name="stand"/>; 1 with none</summary>
        public static double ReachesGround(double stand, double newSnow) => newSnow > 0 ? 1 - Held(stand, newSnow) / newSnow : 1;

        /// <summary>a canopy score clamped to 0..1, NaN read as open ground</summary>
        public static double Stand(double c) => c > 0 ? Math.Min(1, c) : 0;

        /// <summary>the elevation's share of the reference base</summary>
        public static double elevationK(double z) => clamp(K_LO + K_PER_KM * (z - Z_LO) / 1000, K_MIN, K_MAX);

        /// <summary>[south, north] aspect weights 0..1 from the ground normal's horizontal part (pack: x east, y north)</summary>
        public static double[] aspectOf(double nx, double ny, double[] @out = null)
        {
            @out ??= new double[2];
            double s = Geom2D.Length(nx, ny);
            if (s < 1e-4) { @out[0] = @out[1] = 0; return @out; }
            double k = Math.Min(1, s / ASPECT_SLOPE), south = -ny / s; // the normal leans south on a south-facing slope
            @out[0] = Math.Max(0, south) * k; @out[1] = Math.Max(0, -south) * k;
            return @out;
        }

        /// <summary>
        /// The snowpack depth (m) at height z on a slope with aspect weights [south, north] (aspectOf), under a stand of
        /// canopy score <paramref name="stand"/>: 0, open ground, is the depth without the canopy exactly. One depth
        /// everywhere ignores the stand, as it ignores the aspect.
        /// </summary>
        public static double snowpackDepth(SnowpackState st, double z, double south, double north, double stand = 0)
        {
            if (st.@override.HasValue) return Math.Max(0, st.@override.Value);
            double b = st.@base * elevationK(z) * (1 - st.sun * south + NORTH * north) * (1 - BaseLoss * Stand(stand));
            return Math.Max(0, b) + st.fresh - Held(stand, st.fresh);
        }
    }
}
