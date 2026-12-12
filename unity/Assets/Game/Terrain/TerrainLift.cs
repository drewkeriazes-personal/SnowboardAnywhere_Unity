using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// How far forested ground stands up by its canopy past the drawn trees (port of game/src/terrain/Terrain.ts's lift):
    /// past the impostors nothing stands on a forested ridge, so the shader raises the ground there and the ridge keeps a
    /// treed skyline. Only chunks without the mask carry it; the shader holds it at 0 inside the trees' reach.
    /// </summary>
    public static class TerrainLift
    {
        /// <summary>share of the canopy height the surface rises by (crowns are cones; the gaps let light through)</summary>
        public const double LiftK = 0.7;
        /// <summary>m: a cover canopy height below this is blur from neighbouring open cells (G is bilinear), not a stand</summary>
        public const double MinCanopyH = 2;
        /// <summary>m: the canopy height where the cover has forest but no height</summary>
        public const double CanopyDefault = 16;

        [ThreadStatic] static double[] _sample;

        /// <summary>
        /// The lift (m) at (x, y) from the cover levels: their forest times their canopy height, blended by how much of the
        /// point they cover. TS starts from its procedural forest where no level has data; Unity draws no procedural forest,
        /// so there is no lift there either. Any thread, once the levels are loaded (0 before).
        /// </summary>
        public static double At(CoverSet cover, double x, double y)
        {
            if (cover == null) return 0;
            var s = _sample ??= new double[4];
            double w = cover.Sample(x, y, s);
            if (w <= 0) return 0;
            double canopyH = CanopyDefault + ((s[1] > MinCanopyH ? s[1] : CanopyDefault) - CanopyDefault) * w;
            return s[0] * w * canopyH * LiftK;
        }
    }
}
