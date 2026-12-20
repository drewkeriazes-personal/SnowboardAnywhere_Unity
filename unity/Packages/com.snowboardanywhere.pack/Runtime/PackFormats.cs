using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// The pack formats this game reads: <c>{ "reads": [lo, hi] }</c>, both ends included, in the game's own reads.json
    /// beside its contract copy (MapPacker's docs/pack-format.md > Contract > Readable formats). MapPacker's
    /// pipeline/contract.py reads the same file from this repo's main, so a format bump lands here first. A meta.json
    /// without <c>formatVersion</c> was built before formats existed and counts as 0.
    /// </summary>
    public sealed class PackFormats
    {
        /// <summary>where the file sits under StreamingAssets (and beside each dotnet test assembly)</summary>
        public const string RelativePath = "pack/reads.json";

        /// <summary>the oldest and the newest format read</summary>
        public int Lowest { get; }
        public int Newest { get; }

        public PackFormats(int lowest, int newest)
        {
            if (lowest < 1 || newest < lowest) throw new ArgumentException($"want 1 <= lowest <= newest, got [{lowest}, {newest}]");
            Lowest = lowest;
            Newest = newest;
        }

        public bool Reads(int format) => format >= Lowest && format <= Newest;

        /// <summary>"1" for one format, "1 to 2" for a range, as the messages print it</summary>
        public override string ToString() => Lowest == Newest ? $"{Lowest}" : $"{Lowest} to {Newest}";

        sealed class ReadsFile
        {
            [JsonProperty("reads", Required = Required.Always)] public List<double> Reads { get; private set; }
        }

        /// <summary>throws <see cref="InvalidDataException"/> for any shape but two whole numbers, 1 &lt;= lo &lt;= hi</summary>
        public static PackFormats Parse(string json)
        {
            List<double> r;
            try { r = JsonConvert.DeserializeObject<ReadsFile>(json)?.Reads; }
            catch (JsonException e) { throw new InvalidDataException($"want {{\"reads\": [lo, hi]}}: {e.Message}", e); }
            bool whole(double v) => v == Math.Floor(v) && v >= 1 && v <= int.MaxValue;
            if (r == null || r.Count != 2 || !whole(r[0]) || !whole(r[1]) || r[1] < r[0])
            {
                string got = r == null ? "null" : JsonConvert.SerializeObject(r);
                throw new InvalidDataException($"want {{\"reads\": [lo, hi]}}, whole numbers, 1 <= lo <= hi; got {got}");
            }
            return new PackFormats((int)r[0], (int)r[1]);
        }

        /// <summary>the file under <paramref name="folder"/> (StreamingAssets, or a test assembly's folder)</summary>
        public static PackFormats Load(string folder) => Parse(File.ReadAllText(Path.Combine(folder, RelativePath)));

        /// <summary>
        /// Why this game can't read a pack of <paramref name="format"/>, saying which side is behind, or null when it
        /// can: "the vail pack is format 0, this game reads 1: rebuild it in MapPacker".
        /// </summary>
        public string Problem(string slug, int format)
        {
            if (format < Lowest) return $"the {slug} pack is format {format}, this game reads {this}: rebuild it in MapPacker";
            if (format > Newest) return $"the {slug} pack is format {format}, newer than this game's {this}: update the game";
            return null;
        }
    }
}
