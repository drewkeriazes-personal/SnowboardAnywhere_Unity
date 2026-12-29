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

    /// <summary>why a sign the rule asks for is not in the pack</summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum TrailSignLeftWhy { Unknown, OffMap, NoRoom, NoGround }

    public sealed class TrailSignsBlock
    {
        /// <summary>the one shape this game reads</summary>
        public const int Known = 1;

        [JsonProperty("version")] public int Version = Known;
        /// <summary>the places are worked out, not surveyed</summary>
        [JsonProperty("estimated")] public bool Estimated;
        [JsonProperty("signs")] public readonly List<PackTrailSign> Signs = new List<PackTrailSign>();
        [JsonProperty("left")] public readonly List<PackTrailSignLeft> Left = new List<PackTrailSignLeft>();
    }

    public sealed class PackTrailSign
    {
        /// <summary>stable from build to build while its runs keep their names: "split Born Free, Cub's Way"</summary>
        [JsonProperty("id")] public string Id;
        [JsonProperty("reason")] public TrailSignReason Reason;
        /// <summary>its middle, between the posts (pack metres)</summary>
        [JsonProperty("x")] public double X;
        [JsonProperty("y")] public double Y;
        /// <summary>the way its reader faces (degrees clockwise from north)</summary>
        [JsonProperty("heading")] public double Heading;
        /// <summary>from the top</summary>
        [JsonProperty("panels")] public readonly List<PackTrailPanel> Panels = new List<PackTrailPanel>();
    }

    public sealed class PackTrailPanel
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("kind")] public TrailPanelKind Kind;
        /// <summary>the run's own word (<see cref="RunFeature.Difficulty"/>); null on a lift, or a run with none</summary>
        [JsonProperty("difficulty", NullValueHandling = NullValueHandling.Ignore)] public string Difficulty;
        [JsonProperty("groomed", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Groomed;
        /// <summary>the way it goes from the sign (degrees clockwise from north); its arrow is this from the sign's heading</summary>
        [JsonProperty("leaves")] public double Leaves;
    }

    public sealed class PackTrailSignLeft
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("why")] public TrailSignLeftWhy Why;
    }

    /// <summary>
    /// reads a block of the known version; of any other only the version, so a later shape can't make the pack unreadable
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
            var block = new TrailSignsBlock { Version = version?.Type is JTokenType.Integer or JTokenType.Float ? (int)version : 0 };
            if (block.Version == TrailSignsBlock.Known) serializer.Populate(token.CreateReader(), block);
            return block;
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
    }
}
