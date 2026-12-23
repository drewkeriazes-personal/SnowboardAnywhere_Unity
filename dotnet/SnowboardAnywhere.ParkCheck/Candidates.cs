using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>
    /// Proposed parks for a pack, in the shape of its `parks` block or only the list of parks. A feature without x and y is
    /// placed by its `at` and `offset` on its park's line, as MapPacker's pipeline/parks.py places it in a pack.
    /// </summary>
    public static class Candidates
    {
        /// <summary>throws a JsonException or an <see cref="InvalidDataException"/> for a list that can't be read or placed</summary>
        public static ParksBlock Parse(string json, ParksBlock pack)
        {
            var root = JToken.Parse(json);
            if (root is JArray list) root = new JObject { ["parks"] = list };
            if (!((root as JObject)?["parks"] is JArray))
                throw new InvalidDataException("want a list of parks, or an object with one in \"parks\"");
            if (root.SelectTokens("$..*").Any(t => t.Type == JTokenType.Null && t.Parent is JArray))
                throw new InvalidDataException("a null in a list");
            var block = Features.Parse(new JObject { ["parks"] = root }.ToString()).Parks;
            for (int p = 0; p < block.Parks.Count; p++)
                for (int l = 0; l < block.Parks[p].Lines.Count; l++)
                    for (int f = 0; f < block.Parks[p].Lines[l].Features.Count; f++)
                    {
                        var given = root["parks"][p]["lines"][l]["features"][f];
                        if (given["x"] == null || given["y"] == null || given["heading"] == null)
                            Place(block.Parks[p], block.Parks[p].Lines[l].Features[f], given["at"] != null, $"parks[{p}].lines[{l}].features[{f}]");
                    }
            // a pack's pipes stand whatever is proposed beside them
            if (root["pipes"] == null && pack != null) block.Pipes.AddRange(pack.Pipes);
            return block;
        }

        static void Place(Park park, ParkFeature f, bool hasAt, string where)
        {
            if (!hasAt || park.Line.Length < 2)
                throw new InvalidDataException($"{where}: no x, y and heading, nor an \"at\" on a park with a line");
            var path = new JumpLine.Path(park.Line);
            if (!(f.At >= 0 && f.At <= path.Length))
                throw new InvalidDataException(FormattableString.Invariant($"{where}: at {f.At} is not on its line (0 to {path.Length:F0} m)"));
            // a hair on, so that a place on a bend takes the way on from it, as the pipeline does
            path.At(f.At + 1e-6, out double x, out double y, out double heading);
            f.X = Math.Round(x + f.Offset * Math.Cos(heading), 2);
            f.Y = Math.Round(y - f.Offset * Math.Sin(heading), 2);
            f.Heading = Math.Round((heading * 180 / Math.PI + 360) % 360, 1);
        }
    }
}
