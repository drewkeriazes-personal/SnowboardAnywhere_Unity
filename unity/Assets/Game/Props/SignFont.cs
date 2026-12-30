using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a letter or a symbol in the signs' atlas: its corner and size (texels, y down), where that box sits from the pen
    /// (texels, y up) and how far the pen goes on (ems)</summary>
    public readonly struct SignGlyph
    {
        public readonly int X, Y, Wide, High, Left, Low;
        public readonly double Advance;

        public SignGlyph(double[] row)
        {
            (X, Y, Wide, High, Left, Low, Advance) = ((int)row[0], (int)row[1], (int)row[2], (int)row[3], (int)row[4], (int)row[5], row[6]);
        }
    }

    /// <summary>
    /// The signs' lettering, baked by tools/signs/bake_font.py: Barlow and the trail symbols as distances to their edges in one
    /// atlas (Resources/SignFont.png), so letters stay sharp near and, with its mips, still far.
    /// </summary>
    public sealed class SignFont
    {
        [JsonProperty("side", Required = Required.Always)] public int Side { get; private set; }
        /// <summary>texels an em</summary>
        [JsonProperty("em", Required = Required.Always)] public double Em { get; private set; }
        /// <summary>texels from an edge to where the distances end: 0.5 is on the edge, 0 and 1 this far out and in</summary>
        [JsonProperty("spread", Required = Required.Always)] public double Spread { get; private set; }
        /// <summary>a capital's height (ems)</summary>
        [JsonProperty("capHeight", Required = Required.Always)] public double CapHeight { get; private set; }
        [JsonProperty("space", Required = Required.Always)] double Space { get; set; }
        [JsonProperty("glyphs", Required = Required.Always)] Dictionary<string, double[]> Rows { get; set; }
        Dictionary<string, SignGlyph> _glyphs;

        public static SignFont Parse(string json)
        {
            var font = JsonConvert.DeserializeObject<SignFont>(json);
            font._glyphs = font.Rows.ToDictionary(g => g.Key, g => new SignGlyph(g.Value));
            font.Rows = null;
            return font;
        }

        /// <summary>a symbol by its name: tile, arrow, circle, square, diamond, diamonds, oval</summary>
        public SignGlyph Symbol(string name) => _glyphs[name];

        /// <summary>
        /// each letter of `text` with where the pen stands (ems from the start), and the line's whole width. A letter the font
        /// has not is drawn without its accent, or left out.
        /// </summary>
        public (List<(SignGlyph glyph, double pen)> letters, double wide) Line(string text)
        {
            var letters = new List<(SignGlyph, double)>();
            double pen = 0;
            foreach (char c in text.Normalize()) // a letter and its accent may come as two
            {
                if (char.IsWhiteSpace(c)) { pen += Space; continue; }
                if (!_glyphs.TryGetValue(c.ToString(), out var g)
                    && !_glyphs.TryGetValue(c.ToString().Normalize(NormalizationForm.FormD).Substring(0, 1), out g)) continue;
                letters.Add((g, pen));
                pen += g.Advance;
            }
            return (letters, pen);
        }

        /// <summary>
        /// `text` in as many lines as it takes to fit `room` (ems of the one-line size) and how wide and how big to draw them
        /// (1: as designed). Letters are squeezed a little first, then a long name takes two smaller lines, as real signs do,
        /// and only then gets smaller still.
        /// </summary>
        public (string[] lines, double squeeze, double size) Fit(string text, double room)
        {
            const double Squeeze = 0.8, TwoLines = 0.62;
            double one = Line(text).wide;
            if (one * Squeeze <= room) return (new[] { text }, Math.Min(1, room / Math.Max(1e-6, one)), 1);
            string[] best = { text };
            double wide = one;
            for (int at = text.IndexOf(' '); at >= 0; at = text.IndexOf(' ', at + 1))
            {
                var halves = new[] { text.Substring(0, at).TrimEnd(' ', '-'), text.Substring(at + 1).TrimStart(' ', '-') };
                if (halves.Any(h => h.Length == 0)) continue;
                double w = halves.Max(h => Line(h).wide);
                if (w < wide) (best, wide) = (halves, w);
            }
            double most = best.Length == 1 ? 1 : TwoLines, need = room / wide;
            double size = Math.Min(most, need / Squeeze);
            return (best, Math.Min(1, need / size), size);
        }
    }
}
