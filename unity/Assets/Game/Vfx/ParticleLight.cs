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
        double sunlit = 1;
        /// <summary>1 in the sun, 0 in a ridge's shadow, part of it under a cloud, eased</summary>
        public double Sunlit => sunlit;
        /// <summary>the colour <see cref="Update"/> fills and returns, kept so the render loop makes no garbage</summary>
        readonly double[] color = new double[3];

        /// <summary>
        /// The colour (linear, TS units, before tone mapping). <paramref name="ground"/> is the terrain height in pack
        /// metres (NaN where nothing is loaded); x, y, z the rider in pack metres; <paramref name="dt"/> 0 snaps the shade.
        /// <paramref name="mountainSun"/> is the share of the sun the snow under him is drawn with; null (no shade is drawn)
        /// looks for a ridge over the loaded ground instead. <paramref name="cloudSun"/> is the share the clouds leave of it.
        /// The array is reused: the next call overwrites it.
        /// </summary>
        public double[] Update(double dt, SkyLight L, Func<double, double, double> ground, double x, double y, double z,
            double? mountainSun = null, double cloudSun = 1)
        {
            var d = L.LightDirPack; // the sun, or the moon at night
            double target = (mountainSun ?? (InSun(d, ground, x, y, z) ? 1 : 0)) * cloudSun;
            sunlit = dt <= 0 ? target : sunlit + (target - sunlit) * Math.Min(1, dt / ShadeEase);
            double nDotL = Math.Max(0, d[2]); // flat snow, normal straight up
            for (int i = 0; i < 3; i++)
                color[i] = (L.HemiColor[i] * L.HemiIntensity + L.SunColor[i] * L.SunIntensity * nDotL * sunlit) * SnowAlbedo / Math.PI;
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
