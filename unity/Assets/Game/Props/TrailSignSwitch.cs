using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.Props
{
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
