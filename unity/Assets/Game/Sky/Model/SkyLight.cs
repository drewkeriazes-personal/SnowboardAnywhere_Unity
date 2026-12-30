using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The light and atmosphere for a sun and weather (TS world/Sky.ts Environment.setSun and the canopy, with
    /// world/Atmosphere.ts Atmosphere.update): sun direction, colour and intensity, the tone-mapping exposure, the
    /// hemisphere fill, the sky-view table and <see cref="Atmo"/>, the shared atmosphere uniform the sky and fog read.
    /// Numbers are TS's (three.js units: a Lambert surface reflects albedo / pi times the light); Game/Sky/SkyRig.cs
    /// turns them into URP's. Directions in <see cref="Atmo"/> and <see cref="SunDirThree"/> are three.js world (x east,
    /// y up, z south), as TS; <see cref="SunDirPack"/> is the same in pack axes. Past TS, the sun can go on down into a
    /// moonlit night (SkyLight.Night.cs), and the sky-view table can be built on a worker while the sun moves.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>
        /// under a full canopy the sky fill keeps 1 - this, cooler by CanopyCool, and the sun 1 - <see cref="SnowConditions.CanopySun"/>
        /// </summary>
        public const double CanopyHemi = 0.3;
        static readonly double[] CanopyCool = { 0.16, 0.07 };
        /// <summary>FEAT-092: the most the sun's colour may depart from neutral</summary>
        const double SunTintMax = 0.32;
        /// <summary>radiance scale: sun illuminance in renderer units (TS Atmosphere.ts SUN_E)</summary>
        const double SunE = 20;
        static readonly double[] Az = { 0, Math.PI / 4, Math.PI / 2, 3 * Math.PI / 4, Math.PI };

        /// <summary>the valley floor (pack z, m) where the haze is densest, and the altitude the sky is computed from</summary>
        public readonly double ValleyY, ViewerAlt;

        // weather (Weather.Set sets these from a preset)
        /// <summary>bluebird: a clear day, deep blue sky (less aerosol, half the valley haze)</summary>
        public bool Bluebird;
        /// <summary>snowstorm: no sky, grey dome, fog to about 400 m, flat light</summary>
        public bool Storm;
        /// <summary>overcast: grey deck, no sun disc, soft light with a bright side (SkyLight.Deck.cs), more haze</summary>
        public bool Overcast;
        /// <summary>FEAT-084: thin high cloud on the dome</summary>
        public bool Cirrus;
        /// <summary>morning valley fog (burns off as the sun climbs)</summary>
        public bool ValleyFog;

        public double Azimuth { get; private set; } = 160;
        public double Elevation { get; private set; } = 30;
        public readonly double[] SunDirThree = new double[3], SunDirPack = new double[3];
        /// <summary>toward the main light: the sun's direction, or the moon's at night (<see cref="Night"/>)</summary>
        public readonly double[] LightDirThree = new double[3], LightDirPack = new double[3];
        /// <summary>linear RGB, max 1 (TS env.sun.color), and intensity (three.js units, after the canopy)</summary>
        public readonly double[] SunColor = new double[3];
        public double SunIntensity;
        /// <summary>the main light's shadow strength: 1 in the sun, a deck's bright side, 0 in a storm</summary>
        public double Shadow;
        /// <summary>three.js toneMappingExposure</summary>
        public double Exposure;
        /// <summary>the hemisphere fill: sky colour (linear), its intensity (after the canopy), and the fixed ground colour</summary>
        public readonly double[] HemiColor = new double[3];
        public double HemiIntensity;
        public static readonly double[] HemiGround = { SrgbToLinear(0xd9), SrgbToLinear(0xe2), SrgbToLinear(0xee) };
        /// <summary>storm dome colour (display)</summary>
        public readonly double[] StormColor = new double[3];
        /// <summary>the light in the open before the canopy, and the canopy score (0..1) applied</summary>
        public double BaseSun, BaseHemi, Canopy;
        /// <summary>the hemisphere colour before the canopy</summary>
        public readonly double[] BaseHemiColor = new double[3];

        // atmosphere (TS Atmosphere)
        /// <summary>the shared uniform, 10 vec4 (layout in TS Atmosphere.ts): float32 as TS</summary>
        public readonly float[] Atmo = new float[40];
        /// <summary>the graded sky-view table (Scattering.SkyW x SkyH, RGBA), renderer units before exposure</summary>
        public readonly float[] SkyView = new float[Scattering.SkyW * Scattering.SkyH * 4];
        readonly float[] lutData = new float[Scattering.SkyW * Scattering.SkyH * 4];
        /// <summary>sun colour from the transmittance at the viewer (max 1), the sun disc's radiance, horizon haze across the sun (linear and display)</summary>
        public readonly double[] AtmoSunColor = { 1, 1, 1 }, SunDisc = new double[3], HazeLinear = new double[3], HazeDisplay = new double[3];
        /// <summary>overcast deck (display rgb, w 1 when drawn) and cirrus on (0 or 1), for the sky dome (U-57)</summary>
        public readonly double[] Deck = new double[4];
        public double CirrusOn;
        string lastKey = "";
        readonly SkyViewJob job = new SkyViewJob();
        /// <summary>build the sky-view table on a worker and swap it in when done (a moving sun); false builds it at once</summary>
        public bool DeferSkyView;
        /// <summary>the first exception a worker build threw (null while none has); the sky view stays on its last table</summary>
        public Exception SkyViewFault => job.Fault;
        /// <summary>the sun's transmittance for the current aerosol density, rebuilt when the weather changes it</summary>
        TransmittanceTable transmittance;
        /// <summary>bumped whenever the sky-view table is rebuilt (the renderer re-uploads it)</summary>
        public int SkyViewVersion { get; private set; }

        public SkyLight(double valleyY, double viewerAlt)
        {
            ValleyY = valleyY; ViewerAlt = viewerAlt;
            Atmo[28] = (float)Scattering.RayleighSea[0]; Atmo[29] = (float)Scattering.RayleighSea[1]; Atmo[30] = (float)Scattering.RayleighSea[2];
            Atmo[31] = (float)(1 / Scattering.RayleighH);
        }

        /// <summary>TS Environment.setSun: put the sun at an azimuth (clockwise from north) and elevation, in degrees</summary>
        public void Set(double azimuthDeg, double elevationDeg) => Set(azimuthDeg, elevationDeg, elevationDeg);

        /// <summary>
        /// The sun at <paramref name="elevationDeg"/> (TS's, floored at -5 by the clock) where it truly stands at
        /// <paramref name="trueElevationDeg"/>: past -6 deg the night comes on (SkyLight.Night.cs)
        /// </summary>
        public void Set(double azimuthDeg, double elevationDeg, double trueElevationDeg)
        {
            Azimuth = azimuthDeg; Elevation = elevationDeg;
            double az = azimuthDeg * Math.PI / 180, el = Math.Max(-6, elevationDeg) * Math.PI / 180;
            SunDirThree[0] = Math.Sin(az) * Math.Cos(el); SunDirThree[1] = Math.Sin(el); SunDirThree[2] = -Math.Cos(az) * Math.Cos(el);
            SunDirPack[0] = SunDirThree[0]; SunDirPack[1] = -SunDirThree[2]; SunDirPack[2] = SunDirThree[1];
            double warm = Clamp01(elevationDeg / 40), up = Clamp01((elevationDeg + 2) / 8); // up: 0 below the horizon
            SunIntensity = (1.4 + 2.3 * warm) * up;
            Exposure = 0.75 * (0.55 + 0.45 * up);
            if (!Overcast && !Storm) Exposure *= SnowExposureAt(elevationDeg); // before the haze, which is kept as displayed
            double g = 0.35 + 0.55 * up, gd = 0.3 + 0.7 * up;
            Rgb(StormColor, 0.8 * g, 0.82 * g, 0.86 * g);
            var deck = new[] { 0.72 * gd, 0.74 * gd, 0.78 * gd }; // the Mid-Vail photo's sky, about sRGB (182, 187, 197)
            UpdateAtmosphere(elevationDeg, deck, Overcast && !Storm);
            Array.Copy(AtmoSunColor, SunColor, 3);
            CapTint(SunColor, SunTintMax); // a low sun stays warm, but snow should not go orange
            HemiIntensity = 0.35 + 0.55 * up; // sky blue over snow, toward dusk blue
            Rgb(HemiColor, 0.81 * (0.7 + 0.3 * up), 0.89 * (0.75 + 0.25 * up), 1.0);
            if (Storm)
            {
                SunIntensity *= 0.18;
                HemiIntensity = 0.5 + 0.9 * up;
                Rgb(HemiColor, 0.86, 0.88, 0.92);
            }
            else if (Overcast)
            {
                SunIntensity *= 0.2;
                HemiIntensity = 0.6 + 1.8 * up;
                Rgb(HemiColor, 0.88, 0.9, 0.94);
            }
            else
            {
                double ts = SunIntensity;
                ApplyGolden(elevationDeg);
                ApplyMidday(elevationDeg, ts);
            }
            _side = Overcast && !Storm ? DeckSide * up : 0;
            Shadow = Overcast || Storm ? _side : 1;
            Array.Copy(SunDirThree, LightDirThree, 3); Array.Copy(SunDirPack, LightDirPack, 3);
            Night = NightOf(trueElevationDeg);
            if (Night > 0) ApplyNight(azimuthDeg, trueElevationDeg);
            UpdateGlow(elevationDeg);
            BaseSun = SunIntensity; BaseHemi = HemiIntensity;
            Array.Copy(HemiColor, BaseHemiColor, 3);
            ApplyCanopy();
        }

        /// <summary>FEAT-330: put the light at canopy score c (0..1); TS eases toward Pack.canopyAt under the viewer</summary>
        public void SetCanopy(double c)
        {
            c = Clamp01(c);
            if (c == Canopy) return;
            Canopy = c;
            ApplyCanopy();
        }

        void ApplyCanopy()
        {
            double c = Canopy;
            SunIntensity = BaseSun * (1 - SnowConditions.CanopySun * c);
            HemiIntensity = BaseHemi * (1 - CanopyHemi * c);
            Rgb(HemiColor, BaseHemiColor[0] * (1 - CanopyCool[0] * c), BaseHemiColor[1] * (1 - CanopyCool[1] * c), BaseHemiColor[2]);
            ApplyBrightSide();
            UpdateSides();
        }

        void UpdateAtmosphere(double elDeg, double[] deck, bool overcast)
        {
            double w = Clamp01(elDeg / 40), midday = MiddayAt(elDeg);
            var air = new Air(Bluebird ? 0.6 : 1.2, 0.8, 0.1);
            if (transmittance == null || transmittance.Mie != air.mie) transmittance = new TransmittanceTable(air.mie);
            double sunEl = elDeg * Math.PI / 180;
            Atmo[4] = (float)SunDirThree[0]; Atmo[5] = (float)SunDirThree[1]; Atmo[6] = (float)SunDirThree[2];
            string key = elDeg.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "|"
                + air.mie.ToString(System.Globalization.CultureInfo.InvariantCulture) + (Midday ? "" : "|ts");
            var L3 = new double[3];
            if (key != lastKey)
            {
                lastKey = key;
                if (DeferSkyView) job.Want(ViewerAlt, elDeg, air, transmittance, midday);
                else
                {
                    job.Cancel(); // a table built for an older sun must not land over this one
                    GradedSkyView(ViewerAlt, elDeg, air, transmittance, midday, lutData, SkyView);
                    SkyViewVersion++;
                }
                var T = transmittance.Sample(ViewerAlt, Math.Sin(sunEl), new double[3]);
                double m = Math.Max(Math.Max(T[0], T[1]), Math.Max(T[2], 1e-6));
                Rgb(AtmoSunColor, T[0] / m, T[1] / m, T[2] / m);
                // the disc: bright enough to clip to white at noon, reddened through the air near the horizon
                Rgb(SunDisc, T[0] * SunE * 40, T[1] * SunE * 40, T[2] * SunE * 40);
            }
            PumpSkyView();

            // horizon ring (display, at this exposure) for the fog and the sky's horizon blend
            var D = new double[3];
            for (int i = 0; i < 5; i++)
            {
                Scattering.SkyRadiance(ViewerAlt, 0, Az[i], sunEl, L3, air, transmittance);
                Grade(L3, w, midday);
                if (i == 2) Array.Copy(L3, HazeLinear, 3);
                Scattering.ToDisplay(L3, Exposure, D);
                if (Storm) Array.Copy(StormColor, D, 3);
                else if (overcast) Array.Copy(deck, D, 3);
                Atmo[8 + i * 4] = (float)D[0]; Atmo[9 + i * 4] = (float)D[1]; Atmo[10 + i * 4] = (float)D[2];
                if (i == 2) Array.Copy(D, HazeDisplay, 3);
            }
            // haze light: a whiter, brighter horizon (forward-scattering aerosol and water droplets)
            double hl = Lum(HazeLinear[0], HazeLinear[1], HazeLinear[2]) * 1.15;
            var hz = Scattering.ToDisplay(new[]
            {
                Lerp(HazeLinear[0], hl * AtmoSunColor[0], 0.6), Lerp(HazeLinear[1], hl * (0.5 + 0.5 * AtmoSunColor[1]), 0.6),
                Lerp(HazeLinear[2], hl * (0.4 + 0.6 * AtmoSunColor[2]), 0.6),
            }, Exposure, new double[3]);
            Atmo[36] = (float)hz[0]; Atmo[37] = (float)hz[1]; Atmo[38] = (float)hz[2]; Atmo[39] = 0.6f;

            Deck[0] = deck[0]; Deck[1] = deck[1]; Deck[2] = deck[2]; Deck[3] = overcast ? 1 : 0;
            CirrusOn = Cirrus && !overcast && !Storm ? 1 : 0;
            if (Storm)
            {
                // whiteout: uniform dense fog, visibility about 400 m, no air layer or valley structure
                Atmo[0] = 0.0103f; Atmo[1] = 0; Atmo[2] = 0; Atmo[3] = 0;
                Atmo[32] = 0; Atmo[33] = 0; Atmo[34] = 0;
                Atmo[36] = (float)StormColor[0]; Atmo[37] = (float)StormColor[1]; Atmo[38] = (float)StormColor[2]; Atmo[39] = 1;
                return;
            }
            // valley haze: about 35 km visibility scale at the valley floor, a tenth of that density 1 km up
            Atmo[0] = (float)((Bluebird ? 1 : 2) / 35000.0); Atmo[1] = (float)(1 / 450.0); Atmo[2] = (float)ValleyY; Atmo[3] = 1.6f;
            if (Snowy) ApplySnowyHaze();
            if (overcast)
            {
                Atmo[0] = (float)(5 / 35000.0); Atmo[1] = (float)(1 / 1100.0);
                Atmo[36] = (float)deck[0]; Atmo[37] = (float)deck[1]; Atmo[38] = (float)deck[2]; Atmo[39] = 1;
            }
            // morning valley fog: a layer a hundred metres deep that burns off as the sun climbs
            double fog = ValleyFog ? 0.15 + 0.85 * (1 - Geom2D.SmoothStep(elDeg, 8, 40)) : 0;
            Atmo[32] = (float)(fog / 500); Atmo[33] = (float)(1 / 100.0); Atmo[34] = (float)(ValleyY + 150);
        }

        /// <summary>
        /// Take a sky-view table the worker has finished, and start the newest one wanted; true when the table changed.
        /// Call once a frame while the sun moves (each Set calls it too).
        /// </summary>
        public bool PumpSkyView()
        {
            if (!job.TryTake(SkyView)) return false;
            SkyViewVersion++;
            UpdateSides();
            return true;
        }

        /// <summary>
        /// The graded sky-view table for a sun at <paramref name="elDeg"/> into <paramref name="table"/> (renderer units
        /// before exposure); <paramref name="lut"/> is scratch. Pure, so the worker can run it.
        /// </summary>
        internal static void GradedSkyView(double viewerAlt, double elDeg, Air air, TransmittanceTable trans, double midday,
            float[] lut, float[] table)
        {
            double w = Clamp01(elDeg / 40);
            Scattering.BuildSkyView(viewerAlt, elDeg * Math.PI / 180, 1, air, trans, lut);
            var L3 = new double[3];
            for (int i = 0; i < Scattering.SkyW * Scattering.SkyH; i++)
            {
                L3[0] = lut[i * 4]; L3[1] = lut[i * 4 + 1]; L3[2] = lut[i * 4 + 2];
                Grade(L3, w, midday);
                table[i * 4] = (float)L3[0]; table[i * 4 + 1] = (float)L3[1]; table[i * 4 + 2] = (float)L3[2]; table[i * 4 + 3] = 1;
            }
        }

        /// <summary>the colour grade before tone mapping: a high sun (w 1 at 40 deg) gets a slight cobalt tint
        /// and, short of the midday look, more saturation; scaled to renderer units and by the midday share (SkyLight.Midday.cs)</summary>
        static void Grade(double[] L, double w, double midday)
        {
            double sat = 1 + 0.9 * w * (1 - midday), tr = 1 - 0.22 * w, tg = 1 - 0.08 * w, tb = 1 + 0.06 * w;
            double l = Lum(L[0], L[1], L[2]);
            L[0] = Math.Max(0, l + (L[0] - l) * sat) * tr * SunE * Lerp(1, MiddaySky[0], midday);
            L[1] = Math.Max(0, l + (L[1] - l) * sat) * tg * SunE * Lerp(1, MiddaySky[1], midday);
            L[2] = Math.Max(0, l + (L[2] - l) * sat) * tb * SunE * Lerp(1, MiddaySky[2], midday);
        }

        /// <summary>lift a colour's weaker channels toward its brightest until its saturation is at most max (TS capTint)</summary>
        static void CapTint(double[] c, double max)
        {
            double hi = Math.Max(c[0], Math.Max(c[1], c[2])), lo = Math.Min(c[0], Math.Min(c[1], c[2]));
            if (hi <= 0) return;
            double sat = (hi - lo) / hi;
            if (sat <= max) return;
            double f = max / sat;
            Rgb(c, hi - (hi - c[0]) * f, hi - (hi - c[1]) * f, hi - (hi - c[2]) * f);
        }

        static double Lum(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        static double Clamp01(double v) => Math.Min(1, Math.Max(0, v));
        static void Rgb(double[] o, double r, double g, double b) { o[0] = r; o[1] = g; o[2] = b; }
        /// <summary>three.js SRGBToLinear of an 8-bit channel (a hex colour)</summary>
        static double SrgbToLinear(int v)
        {
            double c = v / 255.0;
            return c < 0.04045 ? c * 0.0773993808 : Math.Pow(c * 0.9478672986 + 0.0521327014, 2.4);
        }
    }
}
