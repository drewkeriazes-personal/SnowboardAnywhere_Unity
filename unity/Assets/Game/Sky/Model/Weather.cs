using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>TS world/Clouds.ts CloudCover: the Weather setting, ?weather= and a spot.json's weather</summary>
    public enum Cover { Off, Cirrus, Few, Scattered, Broken, Overcast, Flurries, Storm }

    /// <summary>
    /// The weather presets (TS Clouds.ts COVER, parseWeather and isOvercast, and what Session.ts applySettings sets per
    /// weather): the sky flags for <see cref="SkyLight"/>, the cumulus coverage, and the numbers other cards read.
    /// </summary>
    public static class Weather
    {
        /// <summary>TS COVER: the ray-marched cumulus coverage (0: none; cirrus and overcast are drawn by the sky)</summary>
        public static double Coverage(Cover c) => c == Cover.Few ? 0.22 : c == Cover.Scattered ? 0.3 : c == Cover.Broken ? 0.42 : 0;

        /// <summary>full overcast: the deck is drawn by the sky, not ray marched</summary>
        public static bool IsOvercast(Cover c) => c == Cover.Overcast || c == Cover.Flurries;

        /// <summary>TS parseWeather: a ?weather= / spot.json value ("clear" is "off"), or null when unknown</summary>
        public static Cover? Parse(string w)
        {
            int i = Array.IndexOf(Names, w == "clear" ? "off" : w);
            return i < 0 ? (Cover?)null : (Cover)i;
        }

        /// <summary>the TS names, in <see cref="Cover"/> order</summary>
        public static readonly string[] Names = { "off", "cirrus", "few", "scattered", "broken", "overcast", "flurries", "storm" };

        /// <summary>TS Session applySettings: set the light's weather flags (call SkyRig.Apply after)</summary>
        public static void Set(SkyLight light, Cover c, bool valleyFog)
        {
            bool storm = c == Cover.Storm, overcast = IsOvercast(c);
            light.Bluebird = !storm && !overcast; // deep blue behind the cumulus too
            light.Storm = storm;
            light.Overcast = overcast;
            light.Cirrus = c == Cover.Cirrus;
            light.ValleyFog = valleyFog;
        }

        /// <summary>the camera's far plane (m): nothing past the storm's fog is drawn</summary>
        public static double FarPlane(Cover c) => c == Cover.Storm ? 1200 : 300000;

        /// <summary>U-42 hook (TS terrain.setFlatLight): how flat the snow surface reads</summary>
        public static double FlatLight(Cover c) => c == Cover.Storm ? 1 : IsOvercast(c) ? 0.85 : 0;

        /// <summary>U-50 hook: the share of the quality's falling flakes (TS 16000 / 9000 / 4500) drawn; 0 hides them</summary>
        public static double FallingSnow(Cover c) => c == Cover.Storm ? 1 : c == Cover.Flurries ? 1 / 6.0 : 0;

        /// <summary>U-49 hook (TS Tracks.ts FILL_RATE): how fast old tracks fill in</summary>
        public static double TrackFill(Cover c) => c == Cover.Storm ? 5 : c == Cover.Flurries ? 2 : 1;

        /// <summary>U-47 hook (TS RideFrame.ts CLEAR): how much sun reaches the trees' snow</summary>
        public static double Clear(Cover c)
        {
            switch (c)
            {
                case Cover.Few: return 0.9;
                case Cover.Scattered: return 0.7;
                case Cover.Broken: return 0.4;
                case Cover.Overcast: return 0.1;
                case Cover.Flurries: return 0.05;
                case Cover.Storm: return 0;
                default: return 1;
            }
        }

        /// <summary>
        /// TS Clouds.render: the march's light (linear, three.js units) from the sky: sun, sky ambient on the tops, and the
        /// sunlit snow bounced onto the bases. The canopy never dims the clouds, so these use the light in the open.
        /// </summary>
        public static (double[] sun, double[] sky, double[] ground) CloudLight(SkyLight l)
        {
            double s = Math.Max(0.04, l.BaseSun);
            var sun = new double[3]; var sky = new double[3]; var ground = new double[3];
            double snow = 0.8 * (Math.Max(0, l.SunDirThree[1]) * s + l.BaseHemi) / Math.PI;
            for (int i = 0; i < 3; i++)
            {
                sun[i] = l.SunColor[i] * s;
                sky[i] = l.BaseHemiColor[i] * l.BaseHemi * 0.9;
                ground[i] = (l.SunColor[i] + (l.BaseHemiColor[i] - l.SunColor[i]) * 0.4) * snow;
            }
            return (sun, sky, ground);
        }
    }
}
