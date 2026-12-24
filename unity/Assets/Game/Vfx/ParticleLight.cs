using System;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: TS world/ParticleLight.ts (BUG-046). The spray is unlit, so it takes the light flat snow at the rider would
    /// have (three.js Lambert: albedo / pi times sun plus sky irradiance, in TS light units), with the sun dropped when a
    /// ridge between the rider and the sun puts the rider in shade (eased over 0.35 s so it does not pop at a shadow edge).
    /// </summary>
    public sealed class ParticleLight
    {
        const double SnowAlbedo = 0.9, ShadeEase = 0.35;
        /// <summary>1 in the sun, 0 in a ridge's shadow, eased</summary>
        double sunlit = 1;
        /// <summary>the colour <see cref="Update"/> fills and returns, kept so the render loop makes no garbage</summary>
        readonly double[] color = new double[3];
        /// <summary>the two halves of the last <see cref="Update"/>, for particles that shade themselves: the sun square on
        /// (no N.L, the ridge's shade in it) and the sky, over pi as URP takes them, so the shader's snow albedo is the terrain's</summary>
        public readonly double[] Sun = new double[3], Sky = new double[3];

        /// <summary>
        /// The colour (linear, TS units, before tone mapping). <paramref name="ground"/> is the terrain height in pack
        /// metres (NaN where nothing is loaded); x, y, z the rider in pack metres; <paramref name="dt"/> 0 snaps the shade.
        /// The array is reused: the next call overwrites it.
        /// </summary>
        public double[] Update(double dt, SkyLight L, Func<double, double, double> ground, double x, double y, double z)
        {
            var d = L.LightDirPack; // the sun, or the moon at night
            double target = InSun(d, ground, x, y, z) ? 1 : 0;
            sunlit = dt <= 0 ? target : sunlit + (target - sunlit) * Math.Min(1, dt / ShadeEase);
            double nDotL = Math.Max(0, d[2]); // flat snow, normal straight up
            for (int i = 0; i < 3; i++)
            {
                Sun[i] = L.SunColor[i] * L.SunIntensity * sunlit / Math.PI;
                Sky[i] = L.HemiColor[i] * L.HemiIntensity / Math.PI;
                color[i] = (L.HemiColor[i] * L.HemiIntensity + L.SunColor[i] * L.SunIntensity * nDotL * sunlit) * SnowAlbedo / Math.PI;
            }
            return color;
        }

        /// <summary>march toward the sun over the heightfield: any ground above the ray means a ridge shades the rider</summary>
        static bool InSun(double[] d, Func<double, double, double> ground, double x, double y, double z)
        {
            if (d[2] <= 0) return false;
            for (double s = 4; s < 3000; s *= 1.35)
                if (ground(x + d[0] * s, y + d[1] * s) > z + 1 + d[2] * s) return false;
            return true;
        }
    }
}
