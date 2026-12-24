using System;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// The far versions of a built piece. A level is made by the same code as the near one with a finest size
    /// (<see cref="BuiltMesh.Finest"/>): parts under it are left out and curves are off by no more than it. A level takes over
    /// where that size is one pixel, so by construction no change is wider than a pixel, and it dithers in over a band.
    /// </summary>
    public static class BuiltDetail
    {
        /// <summary>the finest size each level keeps (m), nearest first</summary>
        static readonly double[] Sizes = { 0, 0.05, 0.14, 0.45, 1.3 };
        /// <summary>the picture height the one pixel is counted at: a 1440p screen (three quarters of a pixel at 1080p)</summary>
        public const double PixelsHigh = 1440;
        /// <summary>a level is all there by this many times the distance it starts at</summary>
        public const double Fade = 1.15;

        public static int Levels => Sizes.Length;

        public static double Finest(int level) => Sizes[level];

        /// <summary>a piece at every level, nearest first; `make` is given the finest size</summary>
        public static BuiltMesh[] Make(Func<double, BuiltMesh> make) => Array.ConvertAll(Sizes, s => make(s));

        /// <summary>how far off (m) `level` starts to take over; `tanHalf` is the tangent of half the vertical field of view</summary>
        public static double From(int level, double tanHalf) => Sizes[level] * PixelsHigh / (2 * tanHalf);

        /// <summary>
        /// where a level fades in and out (m): in from X to Y, out from Z to W. Y is 0 for the nearest, which is there from the
        /// start, and W is 0 for the last, which never goes
        /// </summary>
        public static (float x, float y, float z, float w) Band(int level, double tanHalf)
        {
            double a = From(level, tanHalf), b = level + 1 < Levels ? From(level + 1, tanHalf) : 0;
            return ((float)a, (float)(a * Fade), (float)b, (float)(b * Fade));
        }

        /// <summary>is `level` drawn at `distance`, fully or in a fade?</summary>
        public static bool Drawn(int level, double distance, double tanHalf)
        {
            var (from, to) = Reach(level, tanHalf);
            return distance > from && distance < to;
        }

        /// <summary>the distances `level` is drawn between, its fades too (m). A little generous, for the shader's own rounding</summary>
        public static (double from, double to) Reach(int level, double tanHalf)
        {
            const double Slack = 0.5;
            var (x, _, _, w) = Band(level, tanHalf);
            return (x - Slack, w <= 0 ? double.PositiveInfinity : w + Slack);
        }

        /// <summary>the one level for `distance`, with no fade</summary>
        public static int At(double distance, double tanHalf)
        {
            int level = Levels - 1;
            while (level > 0 && distance < From(level, tanHalf)) level--;
            return level;
        }

        /// <summary>the share of the picture's height a thing `size` m big fills where `level` is all there (as LODGroup counts)</summary>
        public static double Share(int level, double size) => size / (Sizes[level] * PixelsHigh * Fade);
    }
}
