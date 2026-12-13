using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// The first person goggles' pictures, rasterised once as alpha masks (row 0 at the top): the frame round the screen
    /// edge with a nose bridge at the bottom, the lens tint toward its edge, the lens outline and a glare, and the corner
    /// frost. Port of the SVG and makeFrost in game/src/ui/GoggleView.ts. The SVG is drawn on a 1000 unit square stretched
    /// to the window (`preserveAspectRatio="none"`), so a square mask stretched over the HUD is the same picture.
    /// </summary>
    public static class GoggleArt
    {
        /// <summary>the SVG's units across the square</summary>
        const double View = 1000;
        /// <summary>the frame's fill opacity and its blur (SVG units)</summary>
        const double FrameAlpha = 0.96, FrameBlur = 3.5;
        /// <summary>the tint's radial gradient (shares of the lens's box): centre, radius, clear inside, opacity at the rim</summary>
        const double TintCx = 0.5, TintCy = 0.46, TintR = 0.72, TintClear = 0.55, TintRim = 0.16;
        /// <summary>the lens outline: width (units) and opacity; the glare from the top left corner</summary>
        const double OutlineWidth = 3, OutlineAlpha = 0.08, GlareAlpha = 0.07, GlareEnd = 0.35;
        /// <summary>sub-rows per pixel row when filling the lens</summary>
        const int Samples = 4;

        /// <summary>the lens opening (SVG path, units): quadratic curves and lines from its first point, closed</summary>
        static readonly double[][] LensPath =
        {
            new double[] { 45, 55 }, new double[] { 500, 0, 955, 55 }, new double[] { 992, 62, 994, 140 }, new double[] { 994, 790 },
            new double[] { 992, 905, 910, 935 }, new double[] { 770, 968, 615, 955 }, new double[] { 565, 950, 545, 905 },
            new double[] { 500, 830, 455, 905 }, new double[] { 435, 950, 385, 955 }, new double[] { 230, 968, 90, 935 },
            new double[] { 8, 905, 6, 790 }, new double[] { 6, 140 }, new double[] { 8, 62, 45, 55 },
        };

        /// <summary>the three masks of the frame picture, <paramref name="size"/> px square</summary>
        public sealed class Frame
        {
            /// <summary>the dark frame (drawn black)</summary>
            public float[] Dark;
            /// <summary>the tint toward the lens edge (drawn in the lens's colour)</summary>
            public float[] Tint;
            /// <summary>the lens outline and the glare (drawn white, over the tint)</summary>
            public float[] Light;
            public int Size;
        }

        /// <summary>the lens opening as a polygon in SVG units</summary>
        public static List<(double x, double y)> Lens()
        {
            const int steps = 24;
            var pts = new List<(double x, double y)> { (LensPath[0][0], LensPath[0][1]) };
            for (int i = 1; i < LensPath.Length; i++)
            {
                var c = LensPath[i];
                var (x0, y0) = pts[pts.Count - 1];
                if (c.Length == 2) { pts.Add((c[0], c[1])); continue; }
                for (int s = 1; s <= steps; s++)
                {
                    double t = (double)s / steps, u = 1 - t;
                    pts.Add((u * u * x0 + 2 * u * t * c[0] + t * t * c[2], u * u * y0 + 2 * u * t * c[1] + t * t * c[3]));
                }
            }
            return pts;
        }

        public static Frame BuildFrame(int size)
        {
            var lens = Lens();
            double scale = size / View;
            var px = lens.ConvertAll(p => (p.x * scale, p.y * scale));
            var inside = Fill(px, size, size);
            var dark = new float[size * size];
            for (int i = 0; i < dark.Length; i++) dark[i] = (float)(FrameAlpha * (1 - inside[i]));
            Blur(dark, size, size, FrameBlur * scale);
            return new Frame { Dark = dark, Tint = Tint(px, inside, size), Light = Light(px, size, scale), Size = size };
        }

        /// <summary>the tint: an elliptical radial gradient over the lens's box, clear inside 55%, the rim's opacity past it</summary>
        static float[] Tint(List<(double x, double y)> px, float[] inside, int size)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var (x, y) in px) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            double cx = x0 + TintCx * (x1 - x0), cy = y0 + TintCy * (y1 - y0), rx = TintR * (x1 - x0), ry = TintR * (y1 - y0);
            var tint = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double dx = (x + 0.5 - cx) / rx, dy = (y + 0.5 - cy) / ry, t = Math.Sqrt(dx * dx + dy * dy);
                    double a = t <= TintClear ? 0 : t >= 1 ? TintRim : TintRim * (t - TintClear) / (1 - TintClear);
                    tint[y * size + x] = (float)(a * inside[y * size + x]);
                }
            return tint;
        }

        /// <summary>the lens outline, then the glare over the whole square, both white</summary>
        static float[] Light(List<(double x, double y)> px, int size, double scale)
        {
            var light = new float[size * size];
            for (int i = 0; i < px.Count; i++)
            {
                var a = px[i];
                var b = px[(i + 1) % px.Count];
                Line(light, size, size, a.x, a.y, b.x, b.y, OutlineWidth * scale, OutlineAlpha);
            }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double t = ((x + 0.5) + (y + 0.5)) / (2.0 * size);
                    if (t >= GlareEnd) continue;
                    double g = GlareAlpha * (1 - t / GlareEnd);
                    int i = y * size + x;
                    light[i] = (float)(light[i] + g * (1 - light[i]));
                }
            return light;
        }

        /// <summary>
        /// The corner frost for a lens <paramref name="w"/> by <paramref name="h"/> px: a soft haze from each corner and short
        /// branching crystals, dense at the corners and fading toward the middle (TS makeFrost)
        /// </summary>
        public static float[] Frost(int w, int h, Func<double> random)
        {
            var a = new float[w * h];
            double reach = Math.Min(w, h) * 0.42;
            var corners = new[] { (0, 0), (w, 0), (0, h), (w, h) };
            foreach (var (cx, cy) in corners)
            {
                Haze(a, w, h, cx, cy, reach);
                for (int i = 0; i < 260; i++) Crystal(a, w, h, cx, cy, reach, random);
            }
            return a;
        }

        /// <summary>a radial haze from a corner: 0.55 at the corner, 0.12 at 60% of the reach, clear at the reach</summary>
        static void Haze(float[] a, int w, int h, int cx, int cy, double reach)
        {
            int r = (int)Math.Ceiling(reach);
            for (int y = Math.Max(0, cy - r); y < Math.Min(h, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x < Math.Min(w, cx + r); x++)
                {
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy, t = Math.Sqrt(dx * dx + dy * dy) / reach;
                    if (t >= 1) continue;
                    double s = t < 0.6 ? 0.55 + (0.12 - 0.55) * t / 0.6 : 0.12 * (1 - (t - 0.6) / 0.4);
                    int i = y * w + x;
                    a[i] = (float)(a[i] + s * (1 - a[i]));
                }
        }

        static void Crystal(float[] a, int w, int h, int cx, int cy, double reach, Func<double> random)
        {
            double d = reach * Math.Pow(random(), 1.6);
            double ang = random() * Math.PI / 2; // a quarter circle into the screen from this corner
            double x = cx != 0 ? cx - Math.Cos(ang) * d : Math.Cos(ang) * d, y = cy != 0 ? cy - Math.Sin(ang) * d : Math.Sin(ang) * d;
            double len = 4 + random() * 14 * (1 - d / reach);
            double dir = random() * Math.PI * 2;
            double alpha = 0.15 + 0.35 * (1 - d / reach);
            double width = 0.6 + random();
            Line(a, w, h, x, y, x + Math.Cos(dir) * len, y + Math.Sin(dir) * len, width, alpha);
            double mx = x + Math.Cos(dir) * len * 0.5, my = y + Math.Sin(dir) * len * 0.5;
            foreach (double b in new[] { -0.7, 0.7 })
                Line(a, w, h, mx, my, mx + Math.Cos(dir + b) * len * 0.4, my + Math.Sin(dir + b) * len * 0.4, width, alpha);
        }

        /// <summary>a soft round dot, opaque at the centre and clear at its edge (a flake's gradient), <paramref name="size"/> px</summary>
        public static float[] Dot(int size)
        {
            var a = new float[size * size];
            double c = size / 2.0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double t = Math.Sqrt((x + 0.5 - c) * (x + 0.5 - c) + (y + 0.5 - c) * (y + 0.5 - c)) / c;
                    a[y * size + x] = (float)Math.Max(0, 1 - t);
                }
            return a;
        }

        /// <summary>an antialiased line with round caps, laid over the mask (source over)</summary>
        public static void Line(float[] a, int w, int h, double x0, double y0, double x1, double y1, double width, double alpha)
        {
            double half = width / 2;
            int bx0 = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - half - 1));
            int bx1 = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, x1) + half + 1));
            int by0 = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - half - 1));
            int by1 = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, y1) + half + 1));
            double dx = x1 - x0, dy = y1 - y0, len2 = dx * dx + dy * dy;
            for (int y = by0; y <= by1; y++)
                for (int x = bx0; x <= bx1; x++)
                {
                    double px = x + 0.5 - x0, py = y + 0.5 - y0;
                    double t = len2 > 0 ? Math.Max(0, Math.Min(1, (px * dx + py * dy) / len2)) : 0;
                    double ex = px - t * dx, ey = py - t * dy;
                    // a line under a pixel wide covers less of it, as a canvas stroke does
                    double cover = Math.Max(0, Math.Min(1, half + 0.5 - Math.Sqrt(ex * ex + ey * ey))) * Math.Min(1, width);
                    if (cover <= 0) continue;
                    int i = y * w + x;
                    double c = cover * alpha;
                    a[i] = (float)(a[i] + c * (1 - a[i]));
                }
        }

        /// <summary>how much of each pixel is inside the polygon (even-odd), sampled on sub-rows with exact spans across</summary>
        public static float[] Fill(List<(double x, double y)> poly, int w, int h)
        {
            var cover = new float[w * h];
            var xs = new List<double>();
            for (int y = 0; y < h; y++)
            {
                for (int s = 0; s < Samples; s++)
                {
                    double sy = y + (s + 0.5) / Samples;
                    xs.Clear();
                    for (int i = 0; i < poly.Count; i++)
                    {
                        var a = poly[i];
                        var b = poly[(i + 1) % poly.Count];
                        if ((a.y <= sy) == (b.y <= sy)) continue;
                        xs.Add(a.x + (sy - a.y) / (b.y - a.y) * (b.x - a.x));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2) Span(cover, y * w, w, xs[k], xs[k + 1], 1f / Samples);
                }
            }
            return cover;
        }

        static void Span(float[] cover, int row, int w, double from, double to, float weight)
        {
            from = Math.Max(0, from);
            to = Math.Min(w, to);
            if (to <= from) return;
            int x0 = (int)Math.Floor(from), x1 = (int)Math.Floor(to);
            if (x0 == x1) { cover[row + x0] += (float)((to - from) * weight); return; }
            cover[row + x0] += (float)((x0 + 1 - from) * weight);
            for (int x = x0 + 1; x < x1 && x < w; x++) cover[row + x] += weight;
            if (x1 < w) cover[row + x1] += (float)((to - x1) * weight);
        }

        /// <summary>a gaussian blur of <paramref name="sigma"/> px, the edges held (the frame runs off every side)</summary>
        public static void Blur(float[] a, int w, int h, double sigma)
        {
            if (sigma <= 0) return;
            int r = (int)Math.Ceiling(sigma * 3);
            var k = new double[2 * r + 1];
            double sum = 0;
            for (int i = -r; i <= r; i++) sum += k[i + r] = Math.Exp(-i * i / (2 * sigma * sigma));
            for (int i = 0; i < k.Length; i++) k[i] /= sum;
            var tmp = new float[a.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double v = 0;
                    for (int i = -r; i <= r; i++) v += k[i + r] * a[y * w + Math.Max(0, Math.Min(w - 1, x + i))];
                    tmp[y * w + x] = (float)v;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double v = 0;
                    for (int i = -r; i <= r; i++) v += k[i + r] * tmp[Math.Max(0, Math.Min(h - 1, y + i)) * w + x];
                    a[y * w + x] = (float)v;
                }
        }
    }
}
