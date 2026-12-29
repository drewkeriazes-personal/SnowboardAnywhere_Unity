using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Pack
{
    // features.json `trailSigns` (MapPacker's docs/pack-format.md): the trail signs of the resort and where each stands. The game's
    // own rule makes them when the pack is built (dotnet/SnowboardAnywhere.SignPlan writes these classes). Null in a pack built
    // before that, and then the game asks the rule itself; a block with no signs means the resort has none.

    /// <summary>why a sign is there: at a lift's top, above a split, or at the top of a run no other sign names</summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum TrailSignReason { Unknown, LiftTop, Split, RunTop }

    [JsonConverter(typeof(KnownOrUnknown))]
    public enum TrailPanelKind { Unknown, Run, Lift }

    /// <summary>
    /// why a sign the rule asks for is not in the pack: what most of the places tried for it ran into. Gate is a gateway or a
    /// trial's gate too, Sign a SLOW row or another trail sign, Sight that no rider sees it in time; NoGround has no tiles there
    /// </summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum TrailSignLeftWhy { Unknown, OffMap, NoGround, Trees, Rock, Bank, Run, Lift, Building, Park, Gate, Sign, Sight }

    public sealed class TrailSignsBlock
    {
        /// <summary>the one shape this game reads</summary>
        public const int Known = 1;

        [JsonProperty("version")] public int Version = Known;
        /// <summary>why the block can't be used, null when it can: the game then asks the rule as if the pack had none</summary>
        [JsonIgnore] public string Problem;
        /// <summary>the places are worked out, not surveyed</summary>
        [JsonProperty("estimated")] public bool Estimated;
        [JsonProperty("signs", Required = Required.Always)] public readonly List<PackTrailSign> Signs = new List<PackTrailSign>();
        [JsonProperty("left")] public readonly List<PackTrailSignLeft> Left = new List<PackTrailSignLeft>();
    }

    public sealed class PackTrailSign
    {
        /// <summary>stable from build to build while its runs keep their names: "split Born Free, Cub's Way"</summary>
        [JsonProperty("id", Required = Required.Always)] public string Id;
        [JsonProperty("reason")] public TrailSignReason Reason;
        /// <summary>its middle, between the posts (pack metres)</summary>
        [JsonProperty("x", Required = Required.Always)] public double X;
        [JsonProperty("y", Required = Required.Always)] public double Y;
        /// <summary>the way its reader faces (degrees clockwise from north)</summary>
        [JsonProperty("heading", Required = Required.Always)] public double Heading;
        /// <summary>from the top</summary>
        [JsonProperty("panels", Required = Required.Always)] public readonly List<PackTrailPanel> Panels = new List<PackTrailPanel>();
    }

    public sealed class PackTrailPanel
    {
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("kind")] public TrailPanelKind Kind;
        /// <summary>the run's own word (<see cref="RunFeature.Difficulty"/>); null on a lift, or a run with none</summary>
        [JsonProperty("difficulty", NullValueHandling = NullValueHandling.Ignore)] public string Difficulty;
        [JsonProperty("groomed", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Groomed;
        /// <summary>the way it goes from the sign (degrees clockwise from north); its arrow is this from the sign's heading</summary>
        [JsonProperty("leaves", Required = Required.Always)] public double Leaves;
    }

    public sealed class PackTrailSignLeft
    {
        [JsonProperty("id")] public string Id;
        /// <summary>the place it was asked for (pack metres)</summary>
        [JsonProperty("x")] public double X;
        [JsonProperty("y")] public double Y;
        [JsonProperty("why")] public TrailSignLeftWhy Why;
    }

    /// <summary>
    /// reads a block of the known version. One of another version, or with something missing or wrong in it, comes back empty with
    /// its <see cref="TrailSignsBlock.Problem"/>: signs are no reason to refuse the whole pack
    /// </summary>
    sealed class KnownTrailSigns : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(TrailSignsBlock);
        public override bool CanWrite => false;

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            var token = JToken.Load(reader);
            if (token.Type == JTokenType.Null) return null;
            var version = (token as JObject)?["version"];
            var block = new TrailSignsBlock
            {
                Version = version?.Type is JTokenType.Integer or JTokenType.Float ? (int)(double)version : 0,
            };
            if (block.Version != TrailSignsBlock.Known)
            {
                block.Problem = $"are version {block.Version}, not {TrailSignsBlock.Known}";
                return block;
            }
            try
            {
                serializer.Populate(token.CreateReader(), block);
                if (!block.Signs.TrueForAll(Finite)) throw new JsonSerializationException("a place or a heading is not a number");
                return block;
            }
            catch (JsonException e) { return new TrailSignsBlock { Problem = $"can't be read ({e.Message})" }; }
        }

        static bool Finite(PackTrailSign s)
        {
            double sum = s.X + s.Y + s.Heading;
            foreach (var p in s.Panels) sum += p.Leaves;
            return !double.IsNaN(sum) && !double.IsInfinity(sum);
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
    }
}
