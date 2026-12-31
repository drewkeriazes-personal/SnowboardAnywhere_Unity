using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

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

        /// <summary>
        /// a pen's line `wide` m across along `line` (x, y) at `z`: the atlas's I pulled along it, so its edges are as sharp as a
        /// letter's from any distance, with that letter's square ends. It is cut where it turns sharply, each part with its own ends
        /// </summary>
        public void Stroke(IReadOnlyList<(double x, double y)> line, double z, double wide, (float, float, float) colour)
        {
            // half of the I's stem (texels), and the least cosine of a turn a line can follow with no gap on its outside
            const double Stem = 3.7, Turn = 0.5;
            var g = _font.Symbol("I");
            double texel = wide / 2 / Stem, middle = (g.Advance * _font.Em / 2 - g.Left) / g.Wide;
            // from the stem's end to the box's (texels), and where in the box a line starts, as deep in the stem as its middle is.
            // It stays there: a short piece that ran up the stem would squeeze it into a pixel or two, and blur
            double field = _font.Spread, end = (Stem + field) / g.High;
            double left = middle * g.Wide * texel, right = (1 - middle) * g.Wide * texel;
            var part = new List<(double x, double y)>();
            for (int i = 0; i < line.Count; i++)
            {
                int n = part.Count;
                if (n > 0 && Geom2D.Length(line[i].x - part[n - 1].x, line[i].y - part[n - 1].y) < 1e-6) continue;
                part.Add(line[i]);
                n++;
                if (n < 3 || Dot(Way(part[n - 3], part[n - 2]), Way(part[n - 2], part[n - 1])) >= Turn) continue;
                Part(part.GetRange(0, n - 1));
                part = part.GetRange(n - 2, 2);
            }
            if (part.Count > 1) Part(part);

            (double x, double y) Way((double x, double y) a, (double x, double y) b)
            {
                double dx = b.x - a.x, dy = b.y - a.y, l = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                return (dx / l, dy / l);
            }
            double Dot((double x, double y) a, (double x, double y) b) => a.x * b.x + a.y * b.y;
            void Part(List<(double x, double y)> p)
            {
                int from = Pos.Count, last = p.Count - 1;
                (double x, double y) first = Way(p[0], p[1]), stop = Way(p[last - 1], p[last]);
                double past = (Stem + field) * texel;
                Across((p[0].x - first.x * past, p[0].y - first.y * past), first, 1, 0);
                for (int i = 0; i <= last; i++)
                {
                    var before = i == 0 ? first : Way(p[i - 1], p[i]);
                    var after = i == last ? stop : Way(p[i], p[i + 1]);
                    double x = before.x + after.x, y = before.y + after.y, l = Math.Sqrt(x * x + y * y);
                    // wider at a corner, so the line stays as wide on both sides of it
                    Across(p[i], (x / l, y / l), 2 / l, end);
                }
                Across((p[last].x + stop.x * past, p[last].y + stop.y * past), stop, 1, 0); // the I is the same upside down
                for (int o = from; o + 3 < Pos.Count; o += 2) Tri.AddRange(new[] { o, o + 2, o + 3, o, o + 3, o + 1 });
            }
            void Across((double x, double y) at, (double x, double y) way, double stretch, double v)
            {
                foreach (var (side, u) in new[] { (-left, 0.0), (right, 1.0) })
                {
                    Pos.Add(new Float3((float)(at.x + way.y * side * stretch), (float)(at.y - way.x * side * stretch), (float)z));
                    Atlas(g, u, v);
                    Col.Add(colour);
                }
            }
        }

        /// <summary>a place in a glyph's box; the picture's first row is v = 1</summary>
        void Atlas(SignGlyph g, double u, double v) =>
            Uv.Add(((float)(g.X + u * g.Wide) / _font.Side, 1 - (float)(g.Y + (1 - v) * g.High) / _font.Side));

        void Glyph(SignGlyph g, (float, float, float) colour, Func<double, double, Float3> at) => Cell(g, (0, 1), (0, 1), colour, at);

        /// <summary>the part of a glyph's box between two shares of its width and of its height</summary>
        void Cell(SignGlyph g, (double from, double to) across, (double from, double to) up, (float, float, float) colour,
            Func<double, double, Float3> at)
        {
            int o = Pos.Count;
            foreach (var (u, v) in new[]
            {
                (across.from, up.from), (across.from, up.to), (across.to, up.to), (across.to, up.from),
            })
            {
                Pos.Add(at(u, v));
                Atlas(g, u, v);
                Col.Add(colour);
            }
            Tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
        }
    }
}
