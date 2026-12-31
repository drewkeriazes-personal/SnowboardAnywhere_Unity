using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// A recorded take written into the game's attract folder (index.json keyed by slug, each resort's takes beside it,
    /// as <c>AttractEntry.find</c> reads them) and listed under the resort's ghosts. Port of TS tools/attract_files.mjs
    /// (nextTakeName, saveTake), which the dev server ran for the replay viewer's L.
    /// </summary>
    public static class TakeFiles
    {
        static readonly Regex TakeName = new Regex(@"^take-(\d+)\.json$");

        /// <summary>
        /// <paramref name="json"/> written as the resort's next take and listed in index.json (made when missing; every
        /// other key kept). Returns the file written. index.json is read before the take is written, so a corrupt index
        /// throws with nothing written.
        /// </summary>
        public static string Save(string attractDir, string slug, string json)
        {
            string indexFile = Path.Combine(attractDir, "index.json");
            var index = File.Exists(indexFile) ? JObject.Parse(File.ReadAllText(indexFile)) : new JObject();
            if (!(index[slug] is JObject entry)) index[slug] = entry = new JObject();
            if (!(entry["ghosts"] is JArray ghosts)) entry["ghosts"] = ghosts = new JArray();
            string dir = Path.Combine(attractDir, slug);
            // the highest number of a take since deleted, kept by hand: git still has another run under that name
            string last = $"take-{entry["lastTake"]}.json";
            string name = NextName(ghosts.Select(g => (string)g).Append(last),
                Directory.Exists(dir) ? Directory.GetFiles(dir) : new string[0]);
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, name);
            File.WriteAllText(file, json);
            ghosts.Add(name);
            File.WriteAllText(indexFile, Pretty(index));
            return file;
        }

        /// <summary>
        /// two-space JSON with LF endings on every OS, as the attract files are in git (TS JSON.stringify(v, null, 2) + "\n");
        /// Newtonsoft indents with Environment.NewLine
        /// </summary>
        internal static string Pretty(JToken t) => t.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";

        /// <summary>
        /// one past the highest take-n listed or on disk, so a number is never reused once its file is moved out
        /// </summary>
        public static string NextName(IEnumerable<string> listed, IEnumerable<string> files)
        {
            int n = 0;
            foreach (var f in listed.Concat(files.Select(Path.GetFileName)))
            {
                var m = TakeName.Match(f ?? "");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int k)) n = Math.Max(n, k);
            }
            return $"take-{n + 1}.json";
        }
    }
}
