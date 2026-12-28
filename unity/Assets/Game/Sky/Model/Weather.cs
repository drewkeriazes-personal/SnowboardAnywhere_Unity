using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// TS world/Clouds.ts CloudCover: the Weather setting, ?weather= and a spot.json's weather. SunnySnow is Unity's own: light
    /// flakes out of a blue sky, the sun and its shadows as on a day of few clouds
    /// </summary>
    public enum Cover { Off, Cirrus, Few, Scattered, Broken, Overcast, Flurries, Storm, SunnySnow }

    /// <summary>
    /// The weather presets (TS Clouds.ts COVER, parseWeather and isOvercast, and what Session.ts applySettings sets per
    /// weather): the sky flags for <see cref="SkyLight"/>, the cumulus coverage, and the numbers other cards read.
    /// </summary>
    public static class Weather
    {
        /// <summary>
        /// TS COVER: the ray-marched cumulus coverage (0: none; cirrus and overcast are drawn by the sky). Sunny snow has a few
        /// more than Few: at Few's, one of their shadows was in sight of Vail's bowls an eighth of the time, here three quarters
        /// </summary>
        public static double Coverage(Cover c) =>
            c == Cover.SunnySnow ? 0.31 : c == Cover.Few ? 0.22 : c == Cover.Scattered ? 0.3 : c == Cover.Broken ? 0.42 : 0;

        /// <summary>
        /// Seconds of wind the clouds have had when their clock is at 0. Sunny snow's are the first a new player sees: from 0,
        /// one 3 km across stands over the start in Vail's bowls for seven minutes of a 9:30 morning. From here the start is in
        /// the sun for eleven, with the shadows coming up the bowls ahead
        /// </summary>
        public static double CloudsFrom(Cover c) => c == Cover.SunnySnow ? 3450 : 0;

        /// <summary>full overcast: the deck is drawn by the sky, not ray marched</summary>
        public static bool IsOvercast(Cover c) => c == Cover.Overcast || c == Cover.Flurries;

        /// <summary>TS parseWeather: a ?weather= / spot.json value ("clear" is "off"), or null when unknown</summary>
        public static Cover? Parse(string w)
        {
            int i = Array.IndexOf(Names, w == "clear" ? "off" : w);
            return i < 0 ? (Cover?)null : (Cover)i;
        }

        /// <summary>the TS names and Unity's own, in <see cref="Cover"/> order</summary>
        public static readonly string[] Names =
            { "off", "cirrus", "few", "scattered", "broken", "overcast", "flurries", "storm", "sunnysnow" };

        /// <summary>TS Session applySettings: set the light's weather flags (call SkyRig.Apply after)</summary>
        public static void Set(SkyLight light, Cover c, bool valleyFog)
        {
            bool storm = c == Cover.Storm, overcast = IsOvercast(c);
            light.Bluebird = !storm && !overcast; // deep blue behind the cumulus too
            light.Storm = storm;
            light.Overcast = overcast;
            light.Cirrus = c == Cover.Cirrus;
            light.Snowy = c == Cover.SunnySnow;
            light.ValleyFog = valleyFog;
        }

        /// <summary>the eye camera's far plane in a storm (m): nothing past its fog is drawn (else EyeCamera.Far)</summary>
        public const double StormFar = 1200;

        /// <summary>
        /// The cover drawn for the setting <paramref name="c"/>. From the map's mountain view (<paramref name="overview"/>) a
        /// storm or flurries reads as overcast: the storm's 400 m whiteout and 1200 m far plane hide the resort from km out,
        /// and the falling flakes ride round the camera, so from up high they only veil the view. Sunny snow keeps its sky.
        /// </summary>
        public static Cover Drawn(Cover c, bool overview) => !overview ? c
            : c == Cover.Storm || c == Cover.Flurries ? Cover.Overcast : c == Cover.SunnySnow ? Cover.Few : c;

        /// <summary>how flat the light leaves the snow (TS terrain.setFlatLight): 1 hides the most of its shape</summary>
        public static double FlatLight(Cover c) => c == Cover.Storm ? 1 : IsOvercast(c) ? 0.85 : 0;

        /// <summary>
        /// how much of the direct light a mountain's shade takes away, 0 to 1: as strong as a cast shadow, and none where the
        /// light comes from all round
        /// </summary>
        public static double MountainShade(SkyLight l, Cover c) => l.Shadow * (1 - FlatLight(c));

        /// <summary>
        /// U-50 hook: the share of the quality's falling flakes (TS 16000 / 9000 / 4500) drawn; 0 hides them. Sunny snow has
        /// them all, as each of its flakes is much smaller.
        /// </summary>
        public static double FallingSnow(Cover c) =>
            c == Cover.Storm || c == Cover.SunnySnow ? 1 : c == Cover.Flurries ? 1 / 6.0 : 0;

        /// <summary>
        /// TS Clouds.render: the march's light (linear, three.js units) from the sky: sun, sky ambient on the tops, and the
        /// sunlit snow bounced onto the bases. The canopy never dims the clouds, so these use the light in the open.
        /// </summary>
        public static (double[] sun, double[] sky, double[] ground) CloudLight(SkyLight l)
        {
            double s = Math.Max(0.04, l.BaseSun);
            var sun = new double[3]; var sky = new double[3]; var ground = new double[3];
            double snow = 0.8 * (Math.Max(0, l.LightDirThree[1]) * s + l.BaseHemi) / Math.PI; // the moon lights them at night
            for (int i = 0; i < 3; i++)
            {
                sun[i] = l.SunColor[i] * s;
                sky[i] = l.BaseHemiColor[i] * l.BaseHemi * 0.9;
                ground[i] = l.BaseHemiColor[i] * snow; // the sky's blue: a base over snow is blue-grey, not the sun's cream
            }
            return (sun, sky, ground);
        }
    }
}
