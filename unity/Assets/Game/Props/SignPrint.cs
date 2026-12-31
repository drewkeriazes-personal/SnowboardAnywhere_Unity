using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// What is printed on a sign's faces, gathered without Unity: a rectangle of the atlas and a colour a glyph, drawn in order, so
    /// a symbol goes on its white tile. The face looks back along -z, x to the reader's right.
    /// </summary>
    public sealed class SignPrint
    {
        public readonly List<Float3> Pos = new List<Float3>();
        public readonly List<(float u, float v)> Uv = new List<(float, float)>();
        /// <summary>linear</summary>
        public readonly List<(float r, float g, float b)> Col = new List<(float, float, float)>();
        public readonly List<int> Tri = new List<int>();
        readonly SignFont _font;

        public SignPrint(SignFont font) { _font = font; }

        /// <summary>a symbol filling a square of `side` m about (x, y), turned `eighths` of a circle clockwise</summary>
        public void Symbol(string name, double x, double y, double z, double side, (float, float, float) colour, int eighths = 0)
        {
            var g = _font.Symbol(name);
            double k = side / _font.Em, a = eighths * Math.PI / 4, c = Math.Cos(a), s = Math.Sin(a);
            double x0 = g.Left * k - side / 2, y0 = g.Low * k - side / 2;
            Glyph(g, colour, (u, v) =>
            {
                double px = x0 + u * g.Wide * k, py = y0 + v * g.High * k;
                return new Float3((float)(x + px * c + py * s), (float)(y - px * s + py * c), (float)z);
            });
        }

        /// <summary>a line of capitals `cap` m high about (x, y), its letters `squeeze` as wide as drawn</summary>
        public void Line(string text, double x, double y, double z, double cap, double squeeze, (float, float, float) colour)
        {
            var (letters, wide) = _font.Line(text);
            double em = cap / _font.CapHeight, k = em / _font.Em, left = x - wide * em * squeeze / 2, low = y - cap / 2;
            foreach (var (g, pen) in letters)
                Glyph(g, colour, (u, v) => new Float3((float)(left + (pen * em + (g.Left + u * g.Wide) * k) * squeeze),
                    (float)(low + (g.Low + v * g.High) * k), (float)z));
        }

        /// <summary>
        /// the line round a panel `wide` by `high` m about (x, y): the "frame" symbol with its corners as if it were `side` m
        /// across, and its sides stretched between them
        /// </summary>
        public void Frame(double x, double y, double z, double wide, double high, double side, (float, float, float) colour)
        {
            // past the corners' round and the field round it, short of the middle
            const double Corner = 0.35;
            var g = _font.Symbol("frame");
            double k = side / _font.Em, pad = -g.Left * k, corner = Corner * g.Wide * k;
            var cuts = new[] { 0, Corner, 1 - Corner, 1 };
            double[] Stops(double middle, double size) => new[]
            {
                middle - size / 2 - pad, middle - size / 2 - pad + corner, middle + size / 2 + pad - corner, middle + size / 2 + pad,
            };
            double[] xs = Stops(x, wide), ys = Stops(y, high);
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    if (i == 1 && j == 1) continue; // nothing is printed inside the line
                    Cell(g, (cuts[i], cuts[i + 1]), (cuts[j], cuts[j + 1]), colour, (u, v) =>
                        new Float3((float)xs[u == cuts[i] ? i : i + 1], (float)ys[v == cuts[j] ? j : j + 1], (float)z));
                }
        }

        void Glyph(SignGlyph g, (float, float, float) colour, Func<double, double, Float3> at) => Cell(g, (0, 1), (0, 1), colour, at);

        /// <summary>the part of a glyph's box between two shares of its width and of its height</summary>
        void Cell(SignGlyph g, (double from, double to) across, (double from, double to) up, (float, float, float) colour,
            Func<double, double, Float3> at)
        {
            int o = Pos.Count;
            float side = _font.Side;
            foreach (var (u, v) in new[]
            {
                (across.from, up.from), (across.from, up.to), (across.to, up.to), (across.to, up.from),
            })
            {
                Pos.Add(at(u, v));
                // the picture's first row is v = 1
                Uv.Add(((float)(g.X + u * g.Wide) / side, 1 - (float)(g.Y + (1 - v) * g.High) / side));
                Col.Add(colour);
            }
            Tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
        }
    }
}
