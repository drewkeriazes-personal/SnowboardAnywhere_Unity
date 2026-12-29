using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>aerosol state (TS scattering.ts Air)</summary>
    public struct Air
    {
        /// <summary>Mie (aerosol) density multiplier: 1 = clean mountain air</summary>
        public double mie;
        /// <summary>Mie phase asymmetry</summary>
        public double g;
        /// <summary>cheap isotropic multiple-scattering factor (brightens the horizon and twilight)</summary>
        public double ms;
        public Air(double mie, double g, double ms) { this.mie = mie; this.g = g; this.ms = ms; }
    }

    /// <summary>
    /// Single-scattering atmosphere on the CPU (TS world/scattering.ts): Rayleigh + Mie + ozone over a spherical Earth. The
    /// caller owns the <see cref="TransmittanceTable"/> for its aerosol density; the sky-view table (radiance per view
    /// direction, azimuth from the sun) is built per sun elevation. Values are radiance per unit sun illuminance.
    /// </summary>
    public static class Scattering
    {
        public const double RG = 6360e3, RT = 6460e3;
        /// <summary>Rayleigh extinction per metre at sea level and its scale height (the shader's analytic air layer)</summary>
        public static readonly double[] RayleighSea = { 5.802e-6, 13.558e-6, 33.1e-6 };
        public const double RayleighH = 8000;
        const double BM_S = 3.996e-6, BM_E = 4.40e-6, HM = 1200;
        static readonly double[] BO = { 0.650e-6, 1.881e-6, 0.085e-6 };
        static readonly double[] BR = RayleighSea;
        const double HR = RayleighH;

        static double Ozone(double h) => Math.Max(0, 1 - Math.Abs(h - 25000) / 15000);

        static double DistToTop(double r, double mu)
        {
            double d = r * r * (mu * mu - 1) + RT * RT;
            return Math.Max(0, -r * mu + Math.Sqrt(Math.Max(0, d)));
        }

        static double DistToGround(double r, double mu)
        {
            if (mu >= 0) return -1;
            double d = r * r * (mu * mu - 1) + RG * RG;
            return d < 0 ? -1 : -r * mu - Math.Sqrt(d);
        }

        // ------------------------------------------------------------ transmittance table
        internal const int TH = 48, TM = 192;
        static double HOf(int i) { double x = i / (double)(TH - 1); return x * x * (RT - RG); }
        static double MuOf(int j) { double s = -0.5 + 1.5 * j / (TM - 1); return Math.Sign(s) * s * s; }

        /// <summary><see cref="TransmittanceTable"/>'s values for Mie density <paramref name="mie"/></summary>
        internal static float[] BuildTransmittance(double mie)
        {
            var t = new float[TH * TM * 3];
            const int steps = 40;
            for (int i = 0; i < TH; i++)
            {
                double r = RG + HOf(i);
                for (int j = 0; j < TM; j++)
                {
                    double mu = MuOf(j);
                    int o = (i * TM + j) * 3;
                    if (DistToGround(r, mu) >= 0) continue; // the Earth blocks the sun: zero
                    double len = DistToTop(r, mu), ds = len / steps;
                    double dr = 0, dm = 0, dz = 0;
                    for (int k = 0; k < steps; k++)
                    {
                        double s = (k + 0.5) * ds;
                        double h = Math.Sqrt(r * r + s * s + 2 * r * mu * s) - RG;
                        dr += Math.Exp(-h / HR) * ds; dm += Math.Exp(-h / HM) * ds; dz += Ozone(h) * ds;
                    }
                    for (int c = 0; c < 3; c++) t[o + c] = (float)Math.Exp(-(BR[c] * dr + BM_E * mie * dm + BO[c] * dz));
                }
            }
            return t;
        }

        // ------------------------------------------------------------ sky radiance
        /// <summary>single-scattered radiance (per unit sun illuminance) seen from altitude <paramref name="alt"/> looking at
        /// elevation <paramref name="el"/> and azimuth <paramref name="phi"/> from the sun's (radians), sun at <paramref name="sunEl"/></summary>
        public static double[] SkyRadiance(double alt, double el, double phi, double sunEl, double[] o, Air air, TransmittanceTable trans,
            int steps = 32)
        {
            double r0 = RG + alt;
            double dx = Math.Cos(el) * Math.Cos(phi), dy = Math.Sin(el), dz = Math.Cos(el) * Math.Sin(phi);
            double sx = Math.Cos(sunEl), sy = Math.Sin(sunEl);
            double nu = dx * sx + dy * sy; // cos of the scattering angle
            double phR = 3 / (16 * Math.PI) * (1 + nu * nu);
            double g = air.g, g2 = g * g;
            double phM = 3 / (8 * Math.PI) * (1 - g2) * (1 + nu * nu) / ((2 + g2) * Math.Pow(1 + g2 - 2 * g * nu, 1.5));
            double ground = DistToGround(r0, dy);
            double len = ground >= 0 ? ground : DistToTop(r0, dy);
            o[0] = o[1] = o[2] = 0;
            var T = new double[] { 1, 1, 1 };
            var tmp = new double[3];
            // steps bunched near the viewer, where the air is densest
            double prev = 0;
            for (int k = 0; k < steps; k++)
            {
                double u = (k + 1) / (double)steps, s1 = len * u * u, ds = s1 - prev, s = prev + ds * 0.5;
                prev = s1;
                double px = dx * s, py = r0 + dy * s, pz = dz * s;
                double r = Math.Sqrt(px * px + py * py + pz * pz), h = r - RG;
                double muS = (px * sx + py * sy) / r;
                double rhoR = Math.Exp(-h / HR), rhoM = Math.Exp(-h / HM) * air.mie, rhoO = Ozone(h);
                trans.Sample(h, muS, tmp);
                // isotropic multiple-scattering stand-in, fading softly across the Earth's shadow line
                double msLit = Math.Min(1, Math.Max(0, (muS + 0.25) / 0.3));
                for (int c = 0; c < 3; c++)
                {
                    double sR = BR[c] * rhoR, sM = BM_S * rhoM;
                    double ext = BR[c] * rhoR + BM_E * rhoM + BO[c] * rhoO;
                    double S = tmp[c] * (sR * phR + sM * phM) + (sR + sM) * air.ms * msLit * (0.25 + 0.75 * tmp[c]) / (4 * Math.PI);
                    double tr = Math.Exp(-ext * ds);
                    o[c] += T[c] * S * (1 - tr) / Math.Max(ext, 1e-12);
                    T[c] *= tr;
                }
            }
            return o;
        }

        /// <summary>sky-view table layout: x = azimuth from the sun 0..pi, y = elevation, squeezed toward the horizon</summary>
        public const int SkyW = 32, SkyH = 64;
        static double ElOfV(double v) { double s = (v - 0.5) * 2; return Math.Sign(s) * s * s * Math.PI / 2; }
        /// <summary>the elevation (radians) of the lower edge of a row of the table</summary>
        internal static double RowElevation(int y) => ElOfV(y / (double)SkyH);

        /// <summary>RGBA float sky-view table for a sun elevation, radiance times <paramref name="scale"/> (float32, as TS)</summary>
        public static float[] BuildSkyView(double alt, double sunEl, double scale, Air air, TransmittanceTable trans, float[] o = null)
        {
            o = o ?? new float[SkyW * SkyH * 4];
            var L = new double[3];
            for (int y = 0; y < SkyH; y++)
            {
                double el = ElOfV((y + 0.5) / SkyH);
                for (int x = 0; x < SkyW; x++)
                {
                    double phi = (x + 0.5) / SkyW * Math.PI;
                    SkyRadiance(alt, el, phi, sunEl, L, air, trans);
                    int i = (y * SkyW + x) * 4;
                    o[i] = (float)(L[0] * scale); o[i + 1] = (float)(L[1] * scale); o[i + 2] = (float)(L[2] * scale); o[i + 3] = 1;
                }
            }
            return o;
        }

        // ------------------------------------------------------------ display transform (three's ACESFilmic + sRGB)
        static double Rrt(double v) => (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.432951) + 0.238081);
        static double Srgb(double c) => c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

        /// <summary>linear radiance to the display value a three.js material outputs (ACES filmic at an exposure, sRGB);
        /// Atmosphere.hlsl's AtmoDisplay is the same on the GPU</summary>
        public static double[] ToDisplay(double[] rgb, double exposure, double[] o)
        {
            double k = exposure / 0.6;
            double r = rgb[0] * k, g = rgb[1] * k, b = rgb[2] * k;
            double a0 = Rrt(0.59719 * r + 0.35458 * g + 0.04823 * b);
            double a1 = Rrt(0.07600 * r + 0.90834 * g + 0.01566 * b);
            double a2 = Rrt(0.02840 * r + 0.13383 * g + 0.83777 * b);
            double o0 = 1.60475 * a0 - 0.53108 * a1 - 0.07367 * a2;
            double o1 = -0.10208 * a0 + 1.10813 * a1 - 0.00605 * a2;
            double o2 = -0.00327 * a0 - 0.07276 * a1 + 1.07602 * a2;
            o[0] = Srgb(Math.Min(1, Math.Max(0, o0))); o[1] = Srgb(Math.Min(1, Math.Max(0, o1))); o[2] = Srgb(Math.Min(1, Math.Max(0, o2)));
            return o;
        }
    }

    /// <summary>
    /// The sun's transmittance to space by altitude and zenith angle for one Mie (aerosol) density, float32 as TS.
    /// Immutable: the sky that uses it builds one per density (TS keeps one in a module variable).
    /// </summary>
    public sealed class TransmittanceTable
    {
        const int TH = Scattering.TH, TM = Scattering.TM;
        /// <summary>the <see cref="Air.mie"/> it was built for</summary>
        public readonly double Mie;
        readonly float[] t;

        public TransmittanceTable(double mie)
        {
            Mie = mie;
            t = Scattering.BuildTransmittance(mie);
        }

        /// <summary>transmittance from altitude <paramref name="h"/> (m above sea level) toward a direction with cosine
        /// <paramref name="mu"/> to the zenith, to space</summary>
        public double[] Sample(double h, double mu, double[] o)
        {
            double fi = Math.Sqrt(Math.Min(1, Math.Max(0, h / (Scattering.RT - Scattering.RG)))) * (TH - 1);
            double s = Math.Sign(mu) * Math.Sqrt(Math.Abs(mu));
            double fj = Math.Min(TM - 1, Math.Max(0, (s + 0.5) / 1.5 * (TM - 1)));
            int i0 = Math.Min(TH - 2, (int)Math.Floor(fi)), j0 = Math.Min(TM - 2, (int)Math.Floor(fj));
            double a = fi - i0, b = fj - j0;
            for (int c = 0; c < 3; c++)
            {
                double v00 = t[(i0 * TM + j0) * 3 + c], v01 = t[(i0 * TM + j0 + 1) * 3 + c];
                double v10 = t[((i0 + 1) * TM + j0) * 3 + c], v11 = t[((i0 + 1) * TM + j0 + 1) * 3 + c];
                o[c] = (v00 * (1 - b) + v01 * b) * (1 - a) + (v10 * (1 - b) + v11 * b) * a;
            }
            return o;
        }
    }
}
