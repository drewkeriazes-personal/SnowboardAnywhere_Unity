using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.SignPlan
{
    /// <summary>the answer: the block a pack's features.json takes, and what the one who builds the pack wants to know</summary>
    public sealed class PlannedSigns
    {
        [JsonProperty("trailSigns")] public TrailSignsBlock TrailSigns { get; } = new TrailSignsBlock { Estimated = true };
        /// <summary>hand fixes that name no sign: a run was renamed, or a typing slip</summary>
        [JsonProperty("unknownFixes")] public List<string> UnknownFixes { get; } = new List<string>();
        [JsonProperty("runs")] public RunCount Runs { get; } = new RunCount();

        public sealed class RunCount
        {
            /// <summary>different names a sign could carry</summary>
            [JsonProperty("named")] public int Named;
            /// <summary>those on at least one sign that stands</summary>
            [JsonProperty("signed")] public int Signed;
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
