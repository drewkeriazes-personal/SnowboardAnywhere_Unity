using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Pack
{
    /// <summary>FEAT-334: one baked tree line</summary>
    public sealed class BakedTreeLine
    {
        /// <summary>x, y (pack metres), half-width (m), strength (0..1) per point, a point every Step m</summary>
        [JsonProperty("p")] public double[] P = new double[0];
        /// <summary>the metres from the start the forest gate does not apply (an entrance off a cat track); null: none</summary>
        [JsonProperty("open")] public double? Open;
    }

    /// <summary>
    /// FEAT-334: treeLines.json (MapPacker pipeline/tree_lines.py; TS pack/types.ts BakedTreeLines), the glade tree lines
    /// traced from the terrain. Only the data: the trench, wear and moguls the TS TreeLines builds from it come with U-22.
    /// </summary>
    public sealed class BakedTreeLines
    {
        /// <summary>the only version the TS game reads</summary>
        public const int Version = 1;

        [JsonProperty("step")] public double Step;
        [JsonProperty("lines")] public BakedTreeLine[] Lines;

        /// <summary>null for an unknown version or shape (the TS game then plans its lines from the runs)</summary>
        public static BakedTreeLines Parse(string json)
        {
            // the version is checked before the lines are typed: another version may shape them differently
            var root = JsonConvert.DeserializeObject<JToken>(json, PackJson.Settings);
            if (!(root is JObject o) || !(o["lines"] is JArray)) return null;
            var version = o["version"];
            bool number = version != null && (version.Type == JTokenType.Integer || version.Type == JTokenType.Float);
            if (!number || (double)version != Version) return null;
            return o.ToObject<BakedTreeLines>(JsonSerializer.Create(PackJson.Settings));
        }
    }
}
