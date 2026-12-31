using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>one line of the marker: points on the face (m), how wide it is, and how much ink (1 black, less a smudge)</summary>
    public sealed class MarkerStroke
    {
        public List<(double x, double y)> Points;
        public double Wide, Ink = 1;
    }

    /// <summary>
    /// One person's handwriting with a marker: how it leans, how wide, bold and shaky it is, and whether his lines climb. Each letter
    /// comes out a little different every time he writes it. The same seed writes the same again.
    /// </summary>
    public sealed class MarkerHand
    {
        /// <summary>a gap between words, and between letters (in capitals' heights)</summary>
        const double Space = 0.34, Between = 0.17;
        const int Curve = 4; // pieces from one point of a curve to the next

        readonly Rng _rng;
        readonly double _lean, _wide, _wobble, _uneven, _climb, _bold, _first;

        /// <param name="neat">for what must be read right: upright and even</param>
        public MarkerHand(uint seed, bool neat)
        {
            _rng = new Rng(seed);
            double shaky = neat ? 0.35 : 1;
            _lean = neat ? Pick(-0.02, 0.05) : Pick(-0.08, 0.26);
            _wide = Pick(0.84, 1.06);
            _wobble = shaky * Pick(0.02, 0.05);
            _uneven = shaky * Pick(0.04, 0.1);
            _climb = shaky * Pick(-0.05, 0.09);
            _bold = Pick(0.16, 0.2);
            _first = !neat && _rng.next() < 0.35 ? 1.2 : 1; // some write a word's first letter bigger
        }

        double Pick(double from, double to) => from + (to - from) * _rng.next();

        /// <summary>as he writes it: capitals, no accents</summary>
        public static string Plain(string text) => new string(text.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => c == '\u2019' || c == '\u2018' ? '\''
                : c == '\u2013' || c == '\u2014' ? '-' : char.ToUpperInvariant(c)).ToArray());

        /// <summary>has he a letter for all of it?</summary>
        public static bool Writes(string plain) => plain.All(c => c == ' ' || MarkerLetters.Of(c.ToString()) != null);

        /// <summary>how long a line is (in capitals' heights)</summary>
        public double Length(string plain) => Letters(plain).Sum(l => l.wide);

        IEnumerable<(MarkerShape shape, double wide, double high)> Letters(string plain)
        {
            char before = ' ';
            foreach (char c in plain)
            {
                double high = before == ' ' ? _first : 1;
                var shape = c == ' ' ? null : MarkerLetters.Of(c.ToString());
                yield return (shape, _wide * (c == ' ' ? Space : (shape.Wide + Between) * high), high);
                before = c;
            }
        }

        /// <summary>a line about (x, y), its letters `cap` m high, in `room` m at most: past that the last are squeezed in</summary>
        public void Line(List<MarkerStroke> to, string plain, double x, double y, double cap, double room)
        {
            var letters = Letters(plain).ToList();
            double full = letters.Sum(l => l.wide) * cap, over = Math.Max(0, full - room), pen = x - Math.Min(full, room) / 2;
            // he only sees it coming in the last half of the line
            int from = letters.Count / 2;
            double late = letters.Skip(from).Sum(l => l.wide) * cap;
            for (int i = 0; i < letters.Count; i++)
            {
                var (shape, wide, high) = letters[i];
                double squeeze = i < from ? 1 : Math.Max(0.45, 1 - over / late);
                if (shape != null)
                {
                    double size = cap * high * (1 + _uneven * (2 * _rng.next() - 1));
                    double rise = (pen - x) * _climb + cap * 0.5 * _uneven * (2 * _rng.next() - 1);
                    Shape(to, shape, pen, y - cap / 2 + rise, size, _wide * squeeze, _bold * cap, 0);
                }
                pen += wide * cap * squeeze;
            }
        }

        /// <summary>a drawing `size` m high about (x, y), turned `eighths` of a circle clockwise</summary>
        public void Draw(List<MarkerStroke> to, string name, double x, double y, double size, double tip, int eighths = 0)
        {
            var shape = MarkerLetters.Of(name);
            Shape(to, shape, x - shape.Wide * size / 2, y - size / 2, size, 1, tip, eighths);
        }

        void Shape(List<MarkerStroke> to, MarkerShape shape, double left, double foot, double size, double wide, double tip, int eighths)
        {
            double a = eighths * Math.PI / 4, cos = Math.Cos(a), sin = Math.Sin(a);
            // the first and the last point of strokes that meet stay together: they are the same place, shaken once
            var shaken = new Dictionary<(double, double), (double x, double y)>();
            (double x, double y) Put((double x, double y) p)
            {
                if (shaken.TryGetValue(p, out var put)) return put;
                double u = p.x + _wobble * (2 * _rng.next() - 1) - shape.Wide / 2, v = p.y + _wobble * (2 * _rng.next() - 1) - 0.5;
                (u, v) = (u * cos + v * sin, v * cos - u * sin);
                double lean = eighths == 0 ? _lean : 0;
                return shaken[p] = (left + (u + shape.Wide / 2 + lean * v) * size * wide, foot + (v + 0.5) * size);
            }
            foreach (var (round, points) in shape.Strokes)
            {
                var line = points.Select(Put).ToList();
                to.Add(new MarkerStroke { Points = round ? Smooth(line) : line, Wide = tip * (0.9 + 0.2 * _rng.next()) });
            }
        }

        /// <summary>the curve through these points (Catmull-Rom)</summary>
        static List<(double x, double y)> Smooth(List<(double x, double y)> p)
        {
            var curve = new List<(double, double)> { p[0] };
            for (int i = 0; i + 1 < p.Count; i++)
            {
                var (a, b, c, d) = (p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Count - 1, i + 2)]);
                for (int k = 1; k <= Curve; k++)
                {
                    double t = (double)k / Curve;
                    double At(double a0, double b0, double c0, double d0) =>
                        0.5 * (2 * b0 + (c0 - a0) * t + (2 * a0 - 5 * b0 + 4 * c0 - d0) * t * t + (3 * b0 - a0 - 3 * c0 + d0) * t * t * t);
                    curve.Add((At(a.x, b.x, c.x, d.x), At(a.y, b.y, c.y, d.y)));
                }
            }
            return curve;
        }
    }
}
