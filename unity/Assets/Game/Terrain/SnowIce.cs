using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The day's part of how icy the snow is, as the terrain shader takes it (Shaders/TerrainIce.hlsl IceShare): the
    /// ice drawn is the ice under the board (<see cref="SnowConditions.snowAt"/>), so a hard patch can be seen before it is
    /// ridden. The place's part (height, slope, aspect, trees, the stand overhead, grooming) the shader has per pixel.
    /// </summary>
    public readonly struct SnowIce
    {
        /// <summary>the lowest ground (pack z, m) and one over the mountain's height</summary>
        public readonly double Low, PerHeight;
        /// <summary>0..1: the night's refreeze still on the snow, and new snow over it</summary>
        public readonly double Refreeze, Fresh;
        /// <summary>the day's warmth in full shade at the bottom, and how much more a face in full sun gets</summary>
        public readonly double Warm, Sun;

        public SnowIce(SnowWorld w)
        {
            double afternoon = Clamp01((w.hour - 12) / 4), morning = Clamp01((9.5 - w.hour) / 2.5);
            Low = w.zLow;
            PerHeight = 1 / Math.Max(1, w.zHigh - w.zLow);
            Fresh = Clamp01(w.newSnow + w.storm * 0.5);
            Refreeze = (w.day == SnowDay.spring ? 0.7 : w.day == SnowDay.mid ? 0.2 : 0.05) * morning;
            Warm = (w.day == SnowDay.spring ? 0.55 + 0.45 * afternoon : (w.day == SnowDay.mid ? 0.35 : 0.15) * afternoon)
                * (1 - Fresh) * (1 - morning);
            Sun = 1 - w.storm;
        }

        /// <summary>
        /// The shader's IceShare: the share of the snow that is ice where the ground stands at <paramref name="z"/> with the
        /// unit normal's east and north parts, under <paramref name="canopy"/> and <paramref name="groomed"/> of the mask and
        /// <paramref name="stand"/> of the canopy grid
        /// </summary>
        public double Share(double z, double east, double north, double canopy, double groomed, double stand)
        {
            double fall = Math.Sqrt(east * east + north * north);
            double shade = Clamp01(0.5 + 0.5 * north / Math.Max(0.2, fall)), steep = Clamp01((fall - 0.25) / 0.4);
            double e = Clamp01((z - Low) * PerHeight), trees = Clamp01((canopy - 0.15) / 0.3);
            double scoured = e * e * (1 - trees) * (0.6 + 0.4 * steep) * (1 - 0.6 * shade) * (1 - 0.7 * groomed);
            stand = Snowpack.Stand(stand);
            double sun = Sun * (1 - SnowConditions.CanopySun * stand), refreeze = Refreeze * (1 - SnowConditions.StandRefreeze * stand);
            double slush = Clamp01(1.4 * Warm * (0.35 + 0.65 * sun * (1 - shade)) * (1 - 0.75 * e) - 0.25);
            return Clamp01(Math.Max(refreeze, 0.8 * scoured) * (1 - Fresh)) * (1 - slush);
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
