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

        static double clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>the day's snowpack: month 1..12, FEAT-077's snow conditions, FEAT-105's new snow cover 0..1</summary>
        public static SnowpackState snowpackState(double month, SnowDay day, double newSnow, double? @override = null)
        {
            double m = Math.Floor(month + 0.5);
            int i = m >= 1 && m <= 12 ? (int)m : 0;
            return new SnowpackState
            {
                @base = SEASON_BASE[i] / elevationK(REF_Z),
                fresh = NEW_SNOW * clamp(newSnow, 0, 1) + (day == SnowDay.fresh ? FRESH_DAY : 0),
                sun = day == SnowDay.spring ? SOUTH_SPRING : SOUTH,
                @override = @override,
            };
        }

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

        /// <summary>the snowpack depth (m) at height z on a slope with aspect weights [south, north] (aspectOf)</summary>
        public static double snowpackDepth(SnowpackState st, double z, double south, double north)
        {
            if (st.@override.HasValue) return Math.Max(0, st.@override.Value);
            double b = st.@base * elevationK(z) * (1 - st.sun * south + NORTH * north);
            return Math.Max(0, b) + st.fresh;
        }
    }
}
