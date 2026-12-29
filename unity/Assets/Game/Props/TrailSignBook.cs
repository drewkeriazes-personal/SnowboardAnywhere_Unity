using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a sign put right by hand: any of its place (pack metres), its heading (degrees clockwise from north), or gone</summary>
    public sealed class TrailSignFix
    {
        [JsonProperty("x")] public double? X { get; private set; }
        [JsonProperty("y")] public double? Y { get; private set; }
        [JsonProperty("heading")] public double? Heading { get; private set; }
        [JsonProperty("hide")] public bool Hide { get; private set; }
    }

    /// <summary>
    /// The hand file for packs that carry no signs (Resources/TrailSigns.json): corners put right by hand, by resort and
    /// <see cref="TrailSignSite.Id"/>. A pack with its own signs has its fixes in them already (MapPacker's
    /// resorts/&lt;slug&gt;/signs.json), so this class and its file can go once Vail's published pack carries `trailSigns`.
    /// </summary>
    public sealed class TrailSignBook
    {
        [JsonProperty("fixes")] public IReadOnlyDictionary<string, TrailSignFix> Fixes { get; private set; } = new Dictionary<string,
            TrailSignFix>();

        /// <summary>the page for `slug`, an empty one when the file has none; a file that can't be read is one with no pages</summary>
        public static TrailSignBook For(string json, string slug, Action<string> warn)
        {
            try
            {
                var pages = JsonConvert.DeserializeObject<Dictionary<string, TrailSignBook>>(json ?? "{}");
                if (pages != null && pages.TryGetValue(slug, out var page) && page?.Fixes != null) return page;
            }
            catch (JsonException e) { warn($"TrailSigns.json can't be read, so no hand fixes: {e.Message}"); }
            return new TrailSignBook();
        }

        /// <summary>the ids this page names that the rule did not make: a run was renamed, or a typing slip</summary>
        public IEnumerable<string> Unknown(ICollection<string> ids)
        {
            foreach (string id in Fixes.Keys) if (!ids.Contains(id)) yield return id;
        }
    }

    /// <summary>-trailSigns: which signs are drawn, and how big</summary>
    public readonly struct TrailSignSwitch
    {
        /// <summary>Rule: work the signs out here, whatever the pack carries</summary>
        public readonly bool Off, Rule;
        public readonly double Size;

        TrailSignSwitch(bool off, bool rule, double size) { Off = off; Rule = rule; Size = size; }

        /// <summary>off, rule, size=0.67, or some of them with commas; nothing: the pack's signs, as designed</summary>
        public static TrailSignSwitch Parse(string text, Action<string> warn)
        {
            bool off = false, rule = false;
            double size = 1;
            foreach (string word in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                const string Sized = "size=";
                if (word == "off") off = true;
                else if (word == "rule") rule = true;
                else if (word.StartsWith(Sized, StringComparison.Ordinal)
                    && double.TryParse(word.Substring(Sized.Length), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double n) && n >= 0.3 && n <= 3) size = n;
                else warn($"-trailSigns: {word} is not off, rule or size=0.3 to 3");
            }
            return new TrailSignSwitch(off, rule, size);
        }
    }
}
