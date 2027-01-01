using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>where the mask's rock still shows with a winter's snow on it: the mask's own is a summer's, whole alps of it</summary>
    static class BareRock
    {
        /// <summary>the share of rock from which a place is rock, and a settled winter's snow (m)</summary>
        const double Rock = 0.3, Snow = 1.2;

        /// <param name="scratch">four numbers to read the mask into</param>
        public static bool At(IPropGround ground, (double x, double y) p, double[] scratch)
        {
            if (!ground.HasMask || !ground.MaskHas(p.x, p.y)) return false;
            double rock = ground.MaskSample(p.x, p.y, scratch)[0];
            if (rock <= Rock) return false;
            const double Near = 2; // the mask's own cell
            var snow = new RockSnow(Snow, RockSnow.Cliff(Slope(ground, p, Exposure.RIDGE_D), Exposure.RIDGE_D));
            return snow.Mask(rock, Slope(ground, p, Near), Near) > Rock;
        }

        /// <summary>the slope between the heights `d` m either side (radians)</summary>
        static double Slope(IPropGround ground, (double x, double y) p, double d) => Math.Atan(Geom2D.Length(
            ground.Height(p.x + d, p.y) - ground.Height(p.x - d, p.y),
            ground.Height(p.x, p.y + d) - ground.Height(p.x, p.y - d)) / (2 * d));
    }
}
