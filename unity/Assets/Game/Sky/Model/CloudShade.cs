using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The shade the cumulus throw on the mountain: how much of the direct sun (or moon) reaches a place through the
    /// clouds drawn overhead. The look's numbers are here, for the shaders' map too (CloudShadePass). <see cref="Share"/>
    /// is the CPU's twin of that map (Shaders/CloudDensity.hlsl), for what is lit without one: the spray and the flakes.
    /// </summary>
    public sealed class CloudShade
    {
        /// <summary>
        /// the most a cloud takes of the direct sun. A real one takes all of it and gives a quarter to a third back as light
        /// from all round; kept as sun, that share still models the bumps, so the run ahead reads in the shade
        /// </summary>
        public const double Strength = 0.75;
        /// <summary>
        /// 1/m at full density: under a third of the drawn clouds' (0.09), as most of what a droplet scatters goes on down.
        /// Lower lets more light through the thin rims, so the edges are softer
        /// </summary>
        public const double Extinction = 0.025;
        /// <summary>degrees of sun: no cloud shade under the first, all of it from the second. A shadow at a low sun is
        /// smeared over many km and comes from clouds past the map's edge</summary>
        const double LowSun = 4, FullSun = 11;
        /// <summary>m: the map's side, round the camera, and its outer share over which the shade eases out</summary>
        public const double MapSize = 32000, MapEase = 0.25;
        /// <summary>the map's side in texels, and the steps through the clouds for each</summary>
        public const int MapTexels = 640, Steps = 20;

        /// <summary>m above the sea: the drawn clouds' floor and top (CloudDensity.hlsl)</summary>
        public const double Floor = 4700, Top = 6300;

        /// <summary>the mean of the fine noise that wears the drawn clouds' edges: finer than the map, it dots a shadow's</summary>
        const double DetailMean = 0.473;

        /// <summary>CloudNoise.Make's Base</summary>
        readonly byte[] _noise;

        public CloudShade(byte[] baseNoise) => _noise = baseNoise;

        /// <summary>
        /// How much of the direct light the thickest cloud takes, 0 to 1: none without cumulus, under a deck (no shadows
        /// at all) or by a sun near the horizon
        /// </summary>
        public static double StrengthOf(SkyLight l, Cover drawn) => Weather.Coverage(drawn) <= 0 ? 0
            : Strength * l.Shadow * Geom2D.SmoothStep(Math.Asin(Math.Clamp(l.LightDirPack[2], -1, 1)) * 180 / Math.PI, LowSun, FullSun);

        /// <summary>
        /// The share of the direct light at a pack point: 1 in the open, 1 - <paramref name="strength"/> under a thick cloud.
        /// <paramref name="light"/> points toward the sun or moon (pack axes, unit), <paramref name="time"/> is the clouds'
        /// seconds of wind, <paramref name="cover"/> their coverage.
        /// </summary>
        public double Share(double x, double y, double z, double[] light, double time, double cover, double strength)
        {
            if (strength <= 0 || cover <= 0 || light[2] <= 0) return 1;
            double step = (Top - Floor) / Steps, depth = 0;
            for (int i = 0; i < Steps; i++)
            {
                double h = Floor + (i + 0.5) * step, along = (h - z) / light[2];
                depth += Density(x + light[0] * along, h, -(y + light[1] * along), time, cover);
            }
            return 1 - strength * (1 - Math.Exp(-depth * Extinction * step / light[2]));
        }

        /// <summary>1/m at full density, as SkyClouds.shader draws the clouds (its SIGMA)</summary>
        const double DrawnExtinction = 0.09;
        /// <summary>as SkyClouds.shader draws them: none this low in the sky (the sine of the height) and all from the second,
        /// none farther than this, and no more than this of a level way through them (m)</summary>
        const double DrawnFrom = 0.003, DrawnFull = 0.06, DrawnFar = 120000, DrawnPath = 14000;

        /// <summary>
        /// The share of the sun's disc an eye at a pack point sees through the clouds drawn: <see cref="Share"/>'s clouds with
        /// the drawn ones' thickness and limits, so at a low sun only those on the screen count.
        /// </summary>
        public double SunSeen(double x, double y, double z, double[] sun, double time, double cover)
        {
            double from = Math.Max(0, Floor - z) / sun[2];
            if (cover <= 0 || sun[2] < DrawnFrom || z > Top || from > DrawnFar) return 1;
            double step = Math.Min((Top - z) / sun[2] - from, DrawnPath) / Steps, depth = 0;
            for (int i = 0; i < Steps; i++)
            {
                double along = from + (i + 0.5) * step;
                depth += Density(x + sun[0] * along, z + sun[2] * along, -(y + sun[1] * along), time, cover);
            }
            return 1 - Geom2D.SmoothStep(sun[2], DrawnFrom, DrawnFull) * (1 - Math.Exp(-depth * DrawnExtinction * step));
        }

        /// <summary>the share of the sun's disc in the sky before any cumulus: none under a deck or in a storm, and none once the
        /// true sun (deg) is down, though its light and direction stop at <see cref="SkyClock.SunFloor"/></summary>
        public static double SunUp(SkyLight l, double trueElevation) =>
            l.Storm || l.Deck[3] > 0.5 ? 0 : Geom2D.SmoothStep(trueElevation, 0, 1);

        /// <summary>CloudDensity.hlsl's, in its axes (x east, y up, z south)</summary>
        double Density(double x, double y, double z, double time, double cover)
        {
            double h = (y - Floor) / (Top - Floor), wx = time * 7, wz = time * 2.5;
            if (h <= 0 || h >= 1) return 0;
            double place = Read(1, (x + wx * 0.5) * 0.00007, 0.37, (z + wz * 0.5) * 0.00007);
            double cov = Clamp01((place - (1 - cover - 0.08)) / 0.3);
            if (cov <= 0) return 0;
            double tall = 0.45 + 0.55 * cov;
            double grad = Geom2D.SmoothStep(h, 0, 0.07) * (1 - Geom2D.SmoothStep(h, tall * 0.55, tall));
            const double k = 0.00032;
            double r = Read(0, (x + wx) * k, y * k, (z + wz) * k), g = Read(1, (x + wx) * k, y * k, (z + wz) * k);
            double shape = (r - (g - 1)) / (2 - g) * grad;
            double c = Clamp01((shape - (1 - cov)) / cov) * cov;
            if (c <= 0) return 0;
            double worn = (DetailMean + (1 - 2 * DetailMean) * Clamp01(h * 4)) * 0.45;
            return Clamp01((c - worn) / (1 - worn));
        }

        /// <summary>one channel of the noise as the GPU reads it: repeated, blended between texel centres</summary>
        double Read(int channel, double u, double v, double w)
        {
            const int n = CloudNoise.BaseN;
            static double Axis(double a, out int i0, out int i1)
            {
                double p = (a - Math.Floor(a)) * n - 0.5, f = Math.Floor(p);
                i0 = ((int)f + n) % n;
                i1 = (i0 + 1) % n;
                return p - f;
            }
            double fx = Axis(u, out int x0, out int x1), fy = Axis(v, out int y0, out int y1), fz = Axis(w, out int z0, out int z1);
            double At(int x, int y, int z) => _noise[((z * n + y) * n + x) * 2 + channel];
            double Row(int y, int z) => At(x0, y, z) + (At(x1, y, z) - At(x0, y, z)) * fx;
            double Slice(int z) => Row(y0, z) + (Row(y1, z) - Row(y0, z)) * fy;
            return (Slice(z0) + (Slice(z1) - Slice(z0)) * fz) / 255;
        }

        static double Clamp01(double v) => Math.Min(1, Math.Max(0, v));
    }
}
