using System;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// The sun's glare in the goggles: a halo round it, and faint ghosts where the lens's own faces throw it back, on the
    /// line from the sun through the middle of the view. Where they fall and how strong they are; GoggleLens.shader draws
    /// them. Lengths are half-heights of the picture from its middle, x right and y up.
    /// </summary>
    public static class LensGlare
    {
        /// <summary>one reflection of the sun: where it falls as a share of the sun's offset, its radius and its strength</summary>
        public readonly struct Ghost
        {
            public readonly double Along, Radius, Peak;
            public Ghost(double along, double radius, double peak) { Along = along; Radius = radius; Peak = peak; }
        }

        /// <summary>the wider a ghost is spread, the fainter: the widest falls on the slope under a high sun</summary>
        public static readonly Ghost[] Ghosts = { new Ghost(0.5, 0.06, 0.2), new Ghost(-0.35, 0.1, 0.13), new Ghost(-0.8, 0.17, 0.07) };

        /// <summary>the halo's light at the sun, and how far out it is half that; past it, it falls with the square of the way</summary>
        public const double HaloPeak = 0.9, HaloSize = 0.1;
        /// <summary>the share of the halo that falls on snow and trees: open sky takes it all, however dark its blue</summary>
        public const double GroundHalo = 0.4;
        /// <summary>the share of the glare a black pixel on the ground takes (a white one takes it all): shade and trees stay dark, so the
        /// snow ahead keeps its shape</summary>
        public const double DarkShare = 0.1;
        /// <summary>radians round the sun's middle that must be clear for all of the glare: the disc drawn is 0.0085, and the
        /// margin softens a trunk's edge crossing it</summary>
        const double SunReach = 1.5 * 0.0085;
        /// <summary>the share of the way to the picture's edge where the glare starts to go; at the edge there is none</summary>
        const double EdgeFrom = 0.85;
        /// <summary>the sun this near the middle has fainter ghosts, and none at the middle, where they would pile up on it</summary>
        const double GhostsFrom = 0.4;

        /// <summary>the glare for one view</summary>
        public readonly struct View
        {
            /// <summary>the sun's place in the picture</summary>
            public readonly double X, Y;
            /// <summary>0 (none) to 1, before what stands in front of the sun</summary>
            public readonly double Strength;
            /// <summary>the radius round the sun to look for things in front of it</summary>
            public readonly double Reach;
            /// <summary>how much of the ghosts there is, 0 to 1</summary>
            public readonly double GhostShare;

            public View(double x, double y, double strength, double reach, double ghostShare)
            {
                X = x; Y = y; Strength = strength; Reach = reach; GhostShare = ghostShare;
            }
        }

        /// <summary>
        /// The glare of a sun at (<paramref name="right"/>, <paramref name="up"/>, <paramref name="forward"/>) in the
        /// camera's axes. <paramref name="tanHalf"/>: of half the vertical field of view. <paramref name="light"/>: 0 to 1,
        /// the sun the sky lets through times the lens strength. None with the sun behind or outside the picture.
        /// </summary>
        public static View Of(double right, double up, double forward, double tanHalf, double aspect, double light)
        {
            if (!(forward > 1e-4 && light > 0 && tanHalf > 0 && aspect > 0)) return default; // and for a NaN
            double x = right / (forward * tanHalf), y = up / (forward * tanHalf);
            double inside = 1 - Smooth(EdgeFrom, 1, Math.Max(Math.Abs(x) / aspect, Math.Abs(y)));
            if (!(inside > 0)) return default;
            return new View(x, y, Math.Min(1, light) * inside, SunReach / tanHalf, Smooth(0, GhostsFrom, Math.Sqrt(x * x + y * y)));
        }

        /// <summary>the ghosts' colour, linear: the lens as it looks from outside (<see cref="Lenses.Swatch"/>), half way to white</summary>
        public static double[] Colour(string lens)
        {
            int rgb = Lenses.Swatch(lens);
            double Half(int shift) => 0.5 + 0.5 * LensContrast.Linear((byte)(rgb >> shift));
            return new[] { Half(16), Half(8), Half(0) };
        }

        static double Smooth(double from, double to, double v)
        {
            double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
            return t * t * (3 - 2 * t);
        }
    }
}
