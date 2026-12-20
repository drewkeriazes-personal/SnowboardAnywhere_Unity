using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// Where the eye camera's P puts its shot: beside a compare spot, with the pose recorded on its view so the stills
    /// re-shoot that framing, or under a name from the pose. Port of TS session/devSaves.ts saveShot and the dev server's
    /// /__compare/save (vite.config.ts saveCompareShots).
    /// </summary>
    public static class EyeShotFiles
    {
        /// <summary>the pose as it is written: pack metres and degrees to 0.1, the eye to 0.01 (TS saveShot)</summary>
        public static EyePose Rounded(EyePose p) => new EyePose
        {
            id = p.id, weather = p.weather, x = R(p.x, 1), y = R(p.y, 1), h = R(p.h, 1), pitch = R(p.pitch, 1), fov = R(p.fov, 1),
            eye = R(p.eye, 2),
        };

        /// <summary>the shot's name with no spot: the resort and where it stands and looks (TS's download name)</summary>
        public static string Name(string slug, EyePose rounded)
        {
            var inv = CultureInfo.InvariantCulture;
            return $"{slug}_{rounded.x.ToString("0.#", inv)}_{rounded.y.ToString("0.#", inv)}_{rounded.h.ToString("0", inv)}.png";
        }

        /// <summary>the weather's spot.json spelling: a clear sky is "clear" there (the cover's "off")</summary>
        public static string SpotWeather(string cover) => cover == "off" ? "clear" : cover;

        /// <summary>
        /// <paramref name="view"/>'s `eye` in <paramref name="spotJson"/> set to this pose, the weather it was shot in, the
        /// shot's file name and the date (a missing view is added; every other view and key stays). The file is replaced
        /// whole, through a temp file, so a hand-made spot is never left half written. Returns the warning when the spot
        /// (or the view) is tagged with other weather, else null.
        /// </summary>
        public static string RecordView(string spotJson, string view, EyePose rounded, string weather, string shot, DateTime date)
        {
            var spec = JObject.Parse(File.ReadAllText(spotJson));
            if (!(spec["views"] is JArray views)) spec["views"] = views = new JArray();
            var v = views.OfType<JObject>().FirstOrDefault(e => (string)e["id"] == view);
            if (v == null) views.Add(v = new JObject { ["id"] = view });
            var eye = new JObject
            {
                ["x"] = rounded.x, ["y"] = rounded.y, ["h"] = rounded.h,
                ["pitch"] = rounded.pitch, ["fov"] = rounded.fov, ["eye"] = rounded.eye,
            };
            if (!string.IsNullOrEmpty(weather)) eye["weather"] = weather;
            eye["shot"] = shot;
            eye["date"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            v["eye"] = eye;
            string temp = spotJson + ".tmp";
            File.WriteAllText(temp, MenuShotFiles.Pretty(spec));
            File.Replace(temp, spotJson, null);
            string want = (string)v["weather"] ?? (string)spec["weather"];
            return want != null && weather != null && want != weather
                ? $"Shot taken in {weather}, but this spot is tagged {want}; set -weather {want} and press P again."
                : null;
        }

        static double R(double v, int places) => Math.Round(v, places, MidpointRounding.AwayFromZero);
    }
}
