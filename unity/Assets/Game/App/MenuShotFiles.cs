using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>The conditions a menu shot is drawn in (TS AttractShot.conditions): a number hour, or null for the pack's.</summary>
    public struct ShotWeather
    {
        public string Clouds, NewSnow, SnowDay;
        public double? Hour;
        public int Month;
        public bool ValleyFog;
    }

    /// <summary>
    /// The eye camera's view written as the resort's main menu shot: shots.json in an attract folder, listed in its
    /// index.json, the old shot's generated takes, still and look removed with it. Port of TS session/devSaves.ts
    /// saveMenuShot and tools/attract_files.mjs (cleanShot, saveShot, removeShotFiles), which the dev server ran.
    /// The entry is either the game's own folder's (index.json keyed by slug) or a pack's attract/ (the index is the entry).
    /// </summary>
    public static class MenuShotFiles
    {
        /// <summary>the drift every saved shot gets (m, degrees, s)</summary>
        public const double Dolly = 4, Pan = 1.5, Period = 26;
        const int MaxId = 40, MaxLabel = 60, MaxNote = 400, MaxWord = 20;
        static readonly Regex Slug = new Regex("^[a-z0-9][a-z0-9_-]*$");

        /// <summary>the name typed in the form as a file-safe id (TS MenuShotForm done): "" when nothing is left</summary>
        public static string SlugOf(string typed) =>
            Regex.Replace(Regex.Replace((typed ?? "").Trim().ToLowerInvariant(), "[^a-z0-9_-]+", "-"), "^-+|-+$", "");

        /// <summary>
        /// The shot for this view: the heading set half the pan right of it, so the drift starts on exactly what was framed
        /// (TS saveMenuShot), checked and rounded as cleanShot does. Throws on a bad name or a non-finite pose.
        /// </summary>
        public static JObject Shot(EyePose eye, string id, string place, string region, ShotWeather w)
        {
            var posted = new JObject
            {
                ["id"] = id, ["place"] = place, ["region"] = region,
                ["x"] = eye.x, ["y"] = eye.y, ["h"] = eye.h + Pan / 2, ["pitch"] = eye.pitch, ["fov"] = eye.fov, ["eye"] = eye.eye,
                ["dolly"] = Dolly, ["pan"] = Pan, ["period"] = Period,
                ["conditions"] = new JObject
                {
                    ["clouds"] = w.Clouds, ["timeOfDay"] = w.Hour.HasValue ? (JToken)w.Hour.Value : "pack", ["month"] = w.Month,
                    ["newSnow"] = w.NewSnow ?? "none", ["snowDay"] = w.SnowDay ?? "mid", ["valleyFog"] = w.ValleyFog, ["cloudTime"] = 0,
                },
            };
            return Clean(posted);
        }

        /// <summary>a shot checked, rounded and with the drift's and conditions' defaults filled in (TS cleanShot)</summary>
        public static JObject Clean(JObject s)
        {
            string id = Str(s["id"], int.MaxValue).Trim().ToLowerInvariant();
            if (!Slug.IsMatch(id) || id.Length > MaxId)
                throw new ArgumentException($"the shot name: lower case letters, digits, - and _ (up to {MaxId})");
            foreach (string k in new[] { "x", "y", "h", "pitch", "fov", "eye" })
                if (Num(s[k]) == null) throw new ArgumentException($"the shot's {k} is not a number");
            var c = s["conditions"] as JObject ?? new JObject();
            string place = Str(s["place"], MaxLabel);
            var shot = new JObject
            {
                ["id"] = id, ["x"] = Round(s["x"], 1), ["y"] = Round(s["y"], 1), ["h"] = Round(s["h"], 1),
                ["pitch"] = Round(s["pitch"], 1), ["fov"] = Round(s["fov"], 1), ["eye"] = Round(s["eye"], 2),
                ["place"] = place.Length > 0 ? place : id, ["region"] = Str(s["region"], MaxLabel),
            };
            if (s["elev"] is JObject e && Num(e["m"]) is double m)
                shot["elev"] = new JObject { ["m"] = Math.Round(m, MidpointRounding.AwayFromZero), ["where"] = Str(e["where"], MaxLabel) };
            shot["dolly"] = Num(s["dolly"]) ?? Dolly;
            shot["pan"] = Num(s["pan"]) ?? Pan;
            shot["period"] = Num(s["period"]) ?? Period;
            shot["conditions"] = new JObject
            {
                ["clouds"] = Str(c["clouds"] ?? "few", MaxWord),
                ["timeOfDay"] = Num(c["timeOfDay"]) is double h ? (JToken)h : "pack",
                ["month"] = Num(c["month"]) ?? 2,
                ["newSnow"] = Str(c["newSnow"] ?? "none", MaxWord), ["snowDay"] = Str(c["snowDay"] ?? "mid", MaxWord),
                ["valleyFog"] = Truthy(c["valleyFog"]), ["cloudTime"] = Num(c["cloudTime"]) ?? 0,
            };
            if (Truthy(s["note"])) shot["note"] = Str(s["note"], MaxNote);
            return shot;
        }

        /// <summary>
        /// <paramref name="shot"/> (from <see cref="Shot"/>) written as the only shot in <paramref name="dir"/>/shots.json and
        /// the entry marked as having shots. The old shot's generated takes, its still and its look go with it (they were
        /// made for its camera); the same pose saved again keeps them, and a recorded take-* is never touched.
        /// <paramref name="slug"/> null: the index in <paramref name="dir"/> is the entry (a pack's attract/), else the
        /// index in the folder above is keyed by slug (the game's own). index.json and shots.json are read before anything
        /// is written, so a corrupt one throws with nothing changed. Returns shots.json and the files removed.
        /// </summary>
        public static (string file, List<string> removed) Save(string dir, string slug, JObject shot)
        {
            string indexFile = slug == null ? Path.Combine(dir, "index.json") : Path.Combine(Path.GetDirectoryName(dir), "index.json");
            var index = File.Exists(indexFile) ? JObject.Parse(File.ReadAllText(indexFile)) : new JObject();
            var entry = slug == null ? index : index[slug] as JObject;
            if (entry == null) index[slug] = entry = new JObject();
            string shotsFile = Path.Combine(dir, "shots.json");
            var old = File.Exists(shotsFile) ? (JToken.Parse(File.ReadAllText(shotsFile)) as JArray)?.FirstOrDefault() as JObject : null;
            bool same = old != null && JToken.DeepEquals(Camera(Clean(old)), Camera(shot));
            var removed = old != null && !same ? RemoveShotFiles(dir, entry, Clean(old)["id"].ToString()) : new List<string>();
            Directory.CreateDirectory(dir);
            File.WriteAllText(shotsFile, Pretty(new JArray(shot)));
            entry["shots"] = true;
            File.WriteAllText(indexFile, Pretty(index));
            return (shotsFile, removed);
        }

        /// <summary>the shot less its note (the note isn't the camera)</summary>
        static JObject Camera(JObject s)
        {
            var c = (JObject)s.DeepClone();
            c.Remove("note");
            return c;
        }

        /// <summary>the takes generated for shot <paramref name="id"/>, its still and its look: out of the entry and the folder</summary>
        static List<string> RemoveShotFiles(string dir, JObject entry, string id)
        {
            var generated = (entry["shotGhosts"]?[id] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
            var removed = new List<string>();
            // only plain names: an index entry never reaches outside the folder
            foreach (string f in generated.Where(f => f != null && Path.GetFileName(f) == f))
            {
                File.Delete(Path.Combine(dir, f));
                removed.Add(f);
            }
            if (entry["ghosts"] is JArray ghosts) entry["ghosts"] = new JArray(ghosts.Where(g => !generated.Contains((string)g)));
            (entry["shotGhosts"] as JObject)?.Remove(id);
            if (entry["stills"] is JArray stills && stills.Any(s => (string)s == id))
            {
                entry["stills"] = new JArray(stills.Where(s => (string)s != id));
                File.Delete(Path.Combine(dir, id + ".jpg"));
                removed.Add(id + ".jpg");
            }
            (entry["looks"] as JObject)?.Remove(id);
            return removed;
        }

        /// <summary>two-space JSON with LF endings on every OS, as the files are in git (TS JSON.stringify(v, null, 2) + "\n")</summary>
        internal static string Pretty(JToken t) => t.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";

        static double? Num(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return null;
            double v = (double)t;
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        static double Round(JToken t, int places) => Math.Round((double)t, places, MidpointRounding.AwayFromZero);

        /// <summary>TS String(v ?? '').slice(0, max)</summary>
        static string Str(JToken t, int max)
        {
            string s = t == null || t.Type == JTokenType.Null ? "" : t.Type == JTokenType.String ? (string)t
                : t.Type == JTokenType.Float ? ((double)t).ToString("R", CultureInfo.InvariantCulture) : t.ToString(Formatting.None);
            return s.Length > max ? s.Substring(0, max) : s;
        }

        /// <summary>JS truthiness for the values a shot holds</summary>
        static bool Truthy(JToken t) => t != null && t.Type switch
        {
            JTokenType.Null => false,
            JTokenType.Boolean => (bool)t,
            JTokenType.String => ((string)t).Length > 0,
            JTokenType.Integer or JTokenType.Float => (double)t != 0 && !double.IsNaN((double)t),
            _ => true,
        };
    }
}
