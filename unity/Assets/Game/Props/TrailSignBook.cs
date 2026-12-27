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
    /// The one hand file of the trail signs (Resources/TrailSigns.json): for each resort the signs drawn while the rest wait to
    /// be looked at, and famous corners put right, by <see cref="TrailSignSite.Id"/>.
    /// </summary>
    public sealed class TrailSignBook
    {
        [JsonProperty("shown")] public IReadOnlyList<string> Shown { get; private set; } = Array.Empty<string>();
        [JsonProperty("fixes")] public IReadOnlyDictionary<string, TrailSignFix> Fixes { get; private set; } = new Dictionary<string,
            TrailSignFix>();

        /// <summary>the page for `slug`, an empty one when the file has none; a file that can't be read is one with no pages</summary>
        public static TrailSignBook For(string json, string slug, Action<string> warn)
        {
            try
            {
                var pages = JsonConvert.DeserializeObject<Dictionary<string, TrailSignBook>>(json ?? "{}");
                if (pages != null && pages.TryGetValue(slug, out var page) && page?.Shown != null && page.Fixes != null) return page;
            }
            catch (JsonException e) { warn($"TrailSigns.json can't be read, so no hand fixes: {e.Message}"); }
            return new TrailSignBook();
        }

        /// <summary>the ids this page names that the rule did not make: a run was renamed, or a typing slip</summary>
        public IEnumerable<string> Unknown(ICollection<string> ids)
        {
            foreach (string id in Shown) if (!ids.Contains(id)) yield return id;
            foreach (string id in Fixes.Keys) if (!ids.Contains(id)) yield return id;
        }
    }

    /// <summary>-trailSigns: which signs are drawn, and how big</summary>
    public readonly struct TrailSignSwitch
    {
        public readonly bool All, Off;
        public readonly double Size;

        TrailSignSwitch(bool all, bool off, double size) { All = all; Off = off; Size = size; }

        /// <summary>all, off, size=0.67, or some of them with commas; nothing: the signs the hand file shows, as designed</summary>
        public static TrailSignSwitch Parse(string text, Action<string> warn)
        {
            bool all = false, off = false;
            double size = 1;
            foreach (string word in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                const string Sized = "size=";
                if (word == "all") all = true;
                else if (word == "off") off = true;
                else if (word.StartsWith(Sized, StringComparison.Ordinal)
                    && double.TryParse(word.Substring(Sized.Length), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double n) && n >= 0.3 && n <= 3) size = n;
                else warn($"-trailSigns: {word} is not all, off or size=0.3 to 3");
            }
            return new TrailSignSwitch(all, off, size);
        }
    }
}
