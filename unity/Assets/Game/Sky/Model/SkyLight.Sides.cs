using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The fill's two sides past TS: shade that faces the sun's half of the sky is warmer and brighter, shade that faces
    /// away is bluer. They are the parts of the sky's L2 spherical harmonics that turn with the compass, added to the
    /// hemisphere fill, so flat snow and the mean round the compass keep the hemisphere's light. For a normal
    /// with u up, t toward the sun along the ground and s across it:
    /// fill = hemisphere + Side t + SideUp u t + SideAcross (t t - s s).
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>
        /// The share of flat snow's sky light that comes from close round the sun, in the sun's colour. The table has
        /// next to none of it (single scattering in clean air), and alone its two sides look alike. Measured clear skies
        /// have 0.28 with the sun at 10 deg and 0.4 at a winter noon (Perez et al. 1990, Solar Energy 44(5), F1 in the
        /// clearest bin). About half, as what throws the shade hides part of it too.
        /// </summary>
        public const double RoundSun = 0.15;
        /// <summary>the most of any colour of the fill that a side facing away may lose: a tree seen against the sun stays readable</summary>
        public const double SideMost = 0.5;
        /// <summary>Perez's floor under the sine of the sun's height (85 deg from overhead)</summary>
        const double LowestSun = 0.087;
        /// <summary>false draws the same fill on every side, for a before still</summary>
        public bool Sides = true;

        /// <summary>linear RGB in the units of <see cref="HemiColor"/> times <see cref="HemiIntensity"/>, after the canopy; all 0
        /// under a deck, in a storm and at night</summary>
        public readonly double[] Side = new double[3], SideUp = new double[3], SideAcross = new double[3];

        // the table's light on flat snow, and its part of each side term
        readonly double[] tableFlat = new double[3], tableSide = new double[3], tableUp = new double[3], tableAcross = new double[3];
        int sidesVersion;

        /// <summary>a clamped cosine's L2 terms over directions (Ramamoorthi and Hanrahan 2001): 2 pi/3 and pi/4 times
        /// each harmonic's own factor squared</summary>
        const double KSide = 1.0 / 2, KUp = 15.0 / 16, KAcross = 15.0 / 64;

        void ReadTableSides()
        {
            sidesVersion = SkyViewVersion;
            for (int c = 0; c < 3; c++) tableFlat[c] = tableSide[c] = tableUp[c] = tableAcross[c] = 0;
            for (int y = Scattering.SkyH / 2; y < Scattering.SkyH; y++)
            {
                double low = Scattering.RowElevation(y), high = Scattering.RowElevation(y + 1), mid = (low + high) / 2;
                // a table column stands for its mirror image across the sun's plane too
                double solid = (Math.Sin(high) - Math.Sin(low)) * 2 * Math.PI / Scattering.SkyW;
                double up = Math.Sin(mid), flat = Math.Cos(mid);
                for (int x = 0; x < Scattering.SkyW; x++)
                {
                    double phi = (x + 0.5) / Scattering.SkyW * Math.PI, toward = flat * Math.Cos(phi), across = flat * Math.Sin(phi);
                    for (int c = 0; c < 3; c++)
                    {
                        double light = SkyView[(y * Scattering.SkyW + x) * 4 + c] * solid;
                        tableFlat[c] += light * up;
                        tableSide[c] += light * toward * KSide;
                        tableUp[c] += light * up * toward * KUp;
                        tableAcross[c] += light * (toward * toward - across * across) * KAcross;
                    }
                }
            }
        }

        void UpdateSides()
        {
            for (int c = 0; c < 3; c++) Side[c] = SideUp[c] = SideAcross[c] = 0;
            if (sidesVersion != SkyViewVersion) ReadTableSides();
            double there = Sides && !Storm && !Overcast ? 1 - Night : 0;
            double lum = Lum(tableFlat[0], tableFlat[1], tableFlat[2]), sunLum = Lum(AtmoSunColor[0], AtmoSunColor[1], AtmoSunColor[2]);
            if (there <= 0 || lum <= 0) return; // no such sky, or no table yet
            // it goes with the sun, which is hue alone in AtmoSunColor
            double round = sunLum > 0 ? RoundSun * lum / sunLum * Geom2D.SmoothStep(Elevation, -1, 1) : 0;
            double sinSun = Math.Max(LowestSun, SunDirThree[1]);
            double cosSun = Math.Sqrt(Math.Max(0, 1 - SunDirThree[1] * SunDirThree[1])), keep = 1;
            for (int c = 0; c < 3; c++)
            {
                double onFlat = AtmoSunColor[c] * round, beam = onFlat / sinSun, sky = HemiColor[c] * HemiIntensity;
                double scale = there * sky / Math.Max(1e-9, tableFlat[c] + onFlat);
                Side[c] = scale * (tableSide[c] + KSide * beam * cosSun);
                SideUp[c] = scale * (tableUp[c] + KUp * onFlat * cosSun);
                SideAcross[c] = scale * (tableAcross[c] + KAcross * beam * cosSun * cosSun);
                keep = Math.Min(keep, SideMost / Math.Max(SideMost, MostLost(c, sky, HemiGround[c] * HemiIntensity)));
            }
            for (int c = 0; c < 3; c++) { Side[c] *= keep; SideUp[c] *= keep; SideAcross[c] *= keep; } // one share, so the hue holds
        }

        /// <summary>the largest share of the fill in colour <paramref name="c"/> that the sides take from any normal</summary>
        double MostLost(int c, double sky, double ground)
        {
            const double step = Math.PI / 12;
            double most = 0;
            for (int i = 1; i < 12; i++)
            {
                double u = Math.Cos(i * step), flat = Math.Sin(i * step), even = (sky + ground) / 2 + (sky - ground) / 2 * u;
                for (int j = 0; j <= 12; j++)
                {
                    double t = flat * Math.Cos(j * step), s = flat * Math.Sin(j * step);
                    most = Math.Max(most, -(Side[c] * t + SideUp[c] * u * t + SideAcross[c] * (t * t - s * s)) / even);
                }
            }
            return most;
        }
    }
}
