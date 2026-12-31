using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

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
            var o = JsonOut.parse(json) as Dictionary<string, object>;
            if (o == null || !(o.TryGetValue("format", out var f) && f as string == FORMAT)) { r.error = "not a SnowboardAnywhere save export"; return r; }
            double version = JsonOut.numOr(o, "version", 0);
            if (version != VERSION) { r.error = version > VERSION ? $"made by a newer game (save export version {version})" : "not a SnowboardAnywhere save export"; return r; }
            if (!(o.TryGetValue("saves", out var sv) && sv is Dictionary<string, object> saves)) { r.error = "the file has no saves"; return r; }
            foreach (var kv in saves)
            {
                string key = kv.Key;
                object value = kv.Value;
                if (!KEYS.Contains(key) && !PREFIXES.Any(p => key.StartsWith(p, StringComparison.Ordinal))) { r.skipped.Add(key); continue; }
                if (key.StartsWith("ghost:", StringComparison.Ordinal) && key.Split(':').Length == 3)
                {
                    // BUG-055: a best from before bests were per jump mode
                    if (!(value is Dictionary<string, object> g)) { r.skipped.Add(key); continue; }
                    string mode = g.TryGetValue("jumpMode", out var jm) && jm is string s ? s
                        : string.CompareOrdinal(g.TryGetValue("date", out var d) ? d as string ?? "" : "", TimeTrial.REAL_SINCE) < 0 ? "arcade" : "real";
                    g = new Dictionary<string, object>(g) { ["jumpMode"] = mode };
                    key = $"{key}:{mode}"; value = g;
                }
                object have = JsonOut.read(store, key);
                object merged = merge(key, have, value, out bool ownBetter);
                if (merged == null) { r.skipped.Add(kv.Key); continue; }
                if (ownBetter) { r.kept.Add(key); continue; }
                store.setItem(key, JsonOut.value(merged));
                r.imported.Add(key);
            }
            return r;
        }

        /// <summary>what to store at `key` given the store's `have` and the file's `got` (null: `got` is not a save of that kind)</summary>
        static object merge(string key, object have, object got, out bool ownBetter)
        {
            ownBetter = false;
            var h = have as Dictionary<string, object>;
            var g = got as Dictionary<string, object>;
            // a time trial best by its time (lower wins), an Outrun best by its score (higher wins)
            bool ghost = key.StartsWith("ghost:", StringComparison.Ordinal);
            if (ghost || key.StartsWith("outrun:", StringComparison.Ordinal))
            {
                string field = ghost ? "time" : "score";
                if (g == null || !(g.TryGetValue(field, out var v) && v is double gv)) return null;
                ownBetter = h != null && h.TryGetValue(field, out var hv) && hv is double hd && (ghost ? hd <= gv : hd >= gv);
                return got;
            }
            if (key.StartsWith("pressBest:", StringComparison.Ordinal))
            {
                if (!(got is double p)) return null;
                ownBetter = have is double hp && hp >= p;
                return got;
            }
            if (key == "run-pbs")
            {
                if (g == null) return null;
                if (h == null) return got;
                // RunStats: per run the fastest time and the top speed, each on its own
                var all = new Dictionary<string, object>(h);
                foreach (var run in g)
                {
                    if (!(run.Value is Dictionary<string, object> nv)) continue;
                    if (!(all.TryGetValue(run.Key, out var ov) && ov is Dictionary<string, object> old)) { all[run.Key] = nv; continue; }
                    all[run.Key] = new Dictionary<string, object>
                    {
                        ["time"] = Math.Min(JsonOut.numOr(old, "time", double.PositiveInfinity), JsonOut.numOr(nv, "time", double.PositiveInfinity)),
                        ["speed"] = Math.Max(JsonOut.numOr(old, "speed", 0), JsonOut.numOr(nv, "speed", 0)),
                    };
                }
                return all;
            }
            if (key == FunTried)
            {
                if (!(got is List<object> more)) return null;
                return (have as List<object> ?? new List<object>()).Concat(more).OfType<string>().Distinct().Cast<object>().ToList();
            }
            return got;
        }
    }
}
