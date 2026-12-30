using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.SignPlan
{
    /// <summary>the answer: the block a pack's features.json takes, and what the one who builds the pack wants to know</summary>
    public sealed class PlannedSigns
    {
        [JsonProperty("trailSigns")] public TrailSignsBlock TrailSigns { get; } = new TrailSignsBlock { Estimated = true };
        /// <summary>hand fixes that name no sign: a run was renamed, or a typing slip</summary>
        [JsonProperty("unknownFixes")] public List<string> UnknownFixes { get; } = new List<string>();
        /// <summary>signs placed by hand where the rule would not stand one; they stand all the same</summary>
        [JsonProperty("fixWarnings")] public List<FixWarning> FixWarnings { get; } = new List<FixWarning>();
        [JsonProperty("runs")] public RunCount Runs { get; } = new RunCount();

        /// <summary>signs a tree partly covers, as no place was clear of them</summary>
        [JsonIgnore] public IReadOnlyList<string> Partly { get; internal set; } = new string[0];
        /// <summary>how long it took (ms), for the game asks the same rule at load for a pack with no signs: which signs, the trees
        /// round them, and the places, all and the slowest</summary>
        [JsonIgnore] public Times Took { get; } = new Times();

        public sealed class Times { public double Rule, Trees, Place, Slowest; }

        public sealed class RunCount
        {
            /// <summary>different names of the pack's downhill and park runs, whether the rule can use them or not</summary>
            [JsonProperty("named")] public int Named;
            /// <summary>those on at least one sign that stands</summary>
            [JsonProperty("signed")] public int Signed;
            [JsonProperty("unsigned")] public List<UnsignedRun> Unsigned { get; } = new List<UnsignedRun>();
        }

        public sealed class UnsignedRun
        {
            [JsonProperty("name")] public string Name;
            [JsonProperty("why"), JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))] public UnsignedWhy Why;
        }

        /// <summary>no way down it could be told (<see cref="Game.Props.NoLine"/>), or no sign of it found a place, or
        /// why no lift's sign names a bowl (<see cref="Game.Props.BowlWhy"/>); Other is also one whose sign is hidden by hand</summary>
        public enum UnsignedWhy { Flat, NoHeights, Area, Other, NoPlace, Climb, Far, Lesson }

        public sealed class FixWarning
        {
            [JsonProperty("id")] public string Id;
            [JsonProperty("why"), JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
            public Game.Props.TrailSignDoubt Why;
        }

        public string Json()
        {
            using var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
            using var writer = new ShortNumbers(text) { Formatting = Formatting.Indented };
            JsonSerializer.Create().Serialize(writer, this);
            return text.ToString();
        }

        /// <summary>84, where Newtonsoft writes 84.0</summary>
        sealed class ShortNumbers : JsonTextWriter
        {
            public ShortNumbers(TextWriter to) : base(to) { }

            public override void WriteValue(double value)
            {
                if (value == Math.Floor(value)) base.WriteValue((long)value);
                else base.WriteValue(value);
            }
        }
    }
}
