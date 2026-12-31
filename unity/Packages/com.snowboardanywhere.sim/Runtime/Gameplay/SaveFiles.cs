using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-28: the saves on disk, one file per key in `dir` (the game passes `Application.persistentDataPath/saves`, see
    /// <see cref="inFolder"/>). A file holds the key's value as TS kept it in localStorage (JSON text). The file name is
    /// the key with every character but a-z, 0-9, '-', '_' and '.' written %XX (UTF-8), so `ghost:vail:simba:real` is
    /// `ghost%3Avail%3Asimba%3Areal.json` and no two keys meet on a case-blind disk. A write goes to a temp file first and
    /// then replaces the old one, so a crash mid-write leaves the old save.
    /// </summary>
    public sealed class FileSaveStore : ISaveStore
    {
        public readonly string dir;

        public FileSaveStore(string dir) { this.dir = dir; }

        /// <summary>the store in the game's save folder: `&lt;persistentDataPath&gt;/saves`</summary>
        public static FileSaveStore inFolder(string persistentDataPath) => new FileSaveStore(Path.Combine(persistentDataPath, "saves"));

        public string pathOf(string key)
        {
            var sb = new StringBuilder();
            foreach (byte b in Encoding.UTF8.GetBytes(key))
            {
                char c = (char)b;
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.') sb.Append(c);
                else sb.Append('%').Append(b.ToString("X2"));
            }
            return Path.Combine(dir, sb.Append(".json").ToString());
        }

        public string getItem(string key)
        {
            string p = pathOf(key);
            try { return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public void setItem(string key, string value)
        {
            Directory.CreateDirectory(dir);
            string p = pathOf(key), tmp = p + ".tmp";
            File.WriteAllText(tmp, value, new UTF8Encoding(false));
            if (File.Exists(p)) File.Replace(tmp, p, null);
            else File.Move(tmp, p);
        }

        public void removeItem(string key)
        {
            string p = pathOf(key);
            if (File.Exists(p)) File.Delete(p);
        }
    }

    /// <summary>
    /// U-28: reads the browser's save export (TS core/saveExport.ts, FEAT-417; the format is in the TS repo's
    /// docs/developer-guide.md > Save export) into a save store. Each save goes in under its own key with its JSON; a
    /// legacy `ghost:&lt;slug&gt;:&lt;course&gt;` best goes to its jump mode's key (TimeTrial.legacyMode), as TS moves it on load.
    /// Where the store already has a save, the better one stays: the faster time trial best, the higher Outrun score and
    /// press, and per run the faster time and the higher top speed; what was tried on either side
    /// stays tried. The rest (the day's totals, favourites, drop-in
    /// starts) are replaced by the file's.
    /// </summary>
    public static class SaveImport
    {
        public const string FORMAT = "snowboardanywhere-saves";
        public const int VERSION = 1;
        public static readonly string[] PREFIXES = { "ghost:", "outrun:", "pressBest:", "spawn:" };
        public static readonly string[] KEYS = { "run-pbs", "session-day", "favoriteResorts", FunTried };
        /// <summary>the ids of the What's new page's things already tried, a JSON list; the browser game has none</summary>
        public const string FunTried = "funTried";

        public sealed class Result
        {
            /// <summary>why nothing was read (not an export, a newer version, not JSON), else null</summary>
            public string error;
            /// <summary>keys written, as stored (a legacy ghost under its mode's key)</summary>
            public readonly List<string> imported = new List<string>();
            /// <summary>keys where the store's own save was better and stayed</summary>
            public readonly List<string> kept = new List<string>();
            /// <summary>keys in the file that are not saves, or not the shape of one</summary>
            public readonly List<string> skipped = new List<string>();
        }

        public static Result importFile(string path, ISaveStore store) => import(File.ReadAllText(path, Encoding.UTF8), store);

        public static Result import(string json, ISaveStore store)
        {
            var r = new Result();
            var o = GameJson.Parse(json) as JObject;
            if (GameJson.Str(o?["format"]) != FORMAT) { r.error = "not a SnowboardAnywhere save export"; return r; }
            double version = GameJson.Num(o["version"]) ?? 0;
            if (version != VERSION) { r.error = version > VERSION ? $"made by a newer game (save export version {version})" : "not a SnowboardAnywhere save export"; return r; }
            if (!(o["saves"] is JObject saves)) { r.error = "the file has no saves"; return r; }
            foreach (var kv in saves)
            {
                string key = kv.Key;
                JToken value = kv.Value;
                if (!KEYS.Contains(key) && !PREFIXES.Any(p => key.StartsWith(p, StringComparison.Ordinal))) { r.skipped.Add(key); continue; }
                if (key.StartsWith("ghost:", StringComparison.Ordinal) && key.Split(':').Length == 3)
                {
                    // BUG-055: a best from before bests were per jump mode
                    if (!(value is JObject g)) { r.skipped.Add(key); continue; }
                    string mode = GameJson.Str(g["jumpMode"])
                        ?? (string.CompareOrdinal(GameJson.Str(g["date"]) ?? "", TimeTrial.REAL_SINCE) < 0 ? "arcade" : "real");
                    g["jumpMode"] = mode;
                    key = $"{key}:{mode}"; value = g;
                }
                JToken have = GameJson.Parse(store.getItem(key));
                JToken merged = merge(key, have, value, out bool ownBetter);
                // an export writes null for a save it could not read
                if (merged == null || merged.Type == JTokenType.Null) { r.skipped.Add(kv.Key); continue; }
                if (ownBetter) { r.kept.Add(key); continue; }
                store.setItem(key, GameJson.Write(merged));
                r.imported.Add(key);
            }
            return r;
        }

        /// <summary>what to store at `key` given the store's `have` and the file's `got` (null: `got` is not a save of that kind)</summary>
        static JToken merge(string key, JToken have, JToken got, out bool ownBetter)
        {
            ownBetter = false;
            var h = have as JObject;
            var g = got as JObject;
            // a time trial best by its time (lower wins), an Outrun best by its score (higher wins)
            bool ghost = key.StartsWith("ghost:", StringComparison.Ordinal);
            if (ghost || key.StartsWith("outrun:", StringComparison.Ordinal))
            {
                string field = ghost ? "time" : "score";
                if (!(GameJson.Num(g?[field]) is double gv)) return null;
                ownBetter = GameJson.Num(h?[field]) is double hd && (ghost ? hd <= gv : hd >= gv);
                return got;
            }
            if (key.StartsWith("pressBest:", StringComparison.Ordinal))
            {
                if (!(GameJson.Num(got) is double p)) return null;
                ownBetter = GameJson.Num(have) is double hp && hp >= p;
                return got;
            }
            if (key == "run-pbs")
            {
                if (g == null) return null;
                if (h == null) return got;
                // RunStats: per run the fastest time and the top speed, each on its own
                foreach (var run in g)
                {
                    if (!(run.Value is JObject nv)) continue;
                    if (!(h[run.Key] is JObject old)) { h[run.Key] = nv; continue; }
                    h[run.Key] = new JObject
                    {
                        ["time"] = Math.Min(GameJson.Num(old["time"]) ?? double.PositiveInfinity, GameJson.Num(nv["time"]) ?? double.PositiveInfinity),
                        ["speed"] = Math.Max(GameJson.Num(old["speed"]) ?? 0, GameJson.Num(nv["speed"]) ?? 0),
                    };
                }
                return h;
            }
            if (key == FunTried)
            {
                if (!(got is JArray more)) return null;
                return new JArray((have as JArray ?? new JArray()).Concat(more).Select(GameJson.Str).Where(id => id != null).Distinct());
            }
            return got;
        }
    }
}
