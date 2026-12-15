using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>An sRGB colour with alpha, 8 bits a channel (the canvas's colours; Unity's side converts to Color32).</summary>
    public readonly struct Rgba : IEquatable<Rgba>
    {
        public readonly byte R, G, B, A;

        public Rgba(byte r, byte g, byte b, byte a) { R = r; G = g; B = b; A = a; }

        /// <summary>0xrrggbb and an alpha 0 to 1</summary>
        public static Rgba Hex(int rgb, float a = 1) => new Rgba((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)Math.Round(a * 255));

        public bool Equals(Rgba o) => R == o.R && G == o.G && B == o.B && A == o.A;
        public override bool Equals(object o) => o is Rgba c && Equals(c);
        public override int GetHashCode() => (R << 24) | (G << 16) | (B << 8) | A;
        public override string ToString() => $"({R}, {G}, {B}, {A})";
    }

    /// <summary>
    /// A CPU canvas over a <see cref="MapGrid"/>: an RGBA byte buffer, row 0 north, with canvas-style antialiased strokes
    /// (round joins and caps) and discs, and even-odd polygon fills sampled at pixel centres. Each shape blends once, so a
    /// path's overlapping segments don't darken where they meet.
    /// </summary>
    public sealed class MapCanvas
    {
        public MapGrid Grid { get; }
        /// <summary>RGBA, 4 bytes a pixel, row 0 north</summary>
        public byte[] Pixels { get; }

        readonly float[] _cover;
        readonly List<int> _touched = new List<int>();

        public MapCanvas(MapGrid grid)
        {
            Grid = grid;
            Pixels = new byte[grid.Width * grid.Height * 4];
            _cover = new float[grid.Width * grid.Height];
        }

        public Rgba this[int x, int y]
        {
            get { int i = (y * Grid.Width + x) * 4; return new Rgba(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]); }
            set
            {
                int i = (y * Grid.Width + x) * 4;
                Pixels[i] = value.R; Pixels[i + 1] = value.G; Pixels[i + 2] = value.B; Pixels[i + 3] = value.A;
            }
        }

        public void Clear(Rgba c)
        {
            for (int y = 0; y < Grid.Height; y++)
                for (int x = 0; x < Grid.Width; x++) this[x, y] = c;
        }

        /// <summary>a polyline of pack points, <paramref name="width"/> px wide</summary>
        public void Stroke(double[][] pts, double width, Rgba c)
        {
            if (pts == null || pts.Length < 2) return;
            int w = Grid.Width, h = Grid.Height;
            double r = width / 2;
            for (int k = 1; k < pts.Length; k++)
            {
                var (ax, ay) = Grid.ToPixel(pts[k - 1][0], pts[k - 1][1]);
                var (bx, by) = Grid.ToPixel(pts[k][0], pts[k][1]);
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - r - 1));
                int x1 = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(ax, bx) + r + 1));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - r - 1));
                int y1 = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(ay, by) + r + 1));
                double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        double qx = x + 0.5 - ax, qy = y + 0.5 - ay;
                        double t = l2 > 0 ? Math.Max(0, Math.Min(1, (qx * dx + qy * dy) / l2)) : 0;
                        double ex = qx - t * dx, ey = qy - t * dy;
                        Cover(y * w + x, (float)Math.Min(1, r + 0.5 - Math.Sqrt(ex * ex + ey * ey)));
                    }
            }
            Blend(c);
        }

        /// <summary>a disc of radius <paramref name="r"/> px about pixel point (cx, cy)</summary>
        public void Disc(double cx, double cy, double r, Rgba c)
        {
            for (int y = Math.Max(0, (int)(cy - r - 1)); y <= Math.Min(Grid.Height - 1, (int)(cy + r + 1)); y++)
                for (int x = Math.Max(0, (int)(cx - r - 1)); x <= Math.Min(Grid.Width - 1, (int)(cx + r + 1)); x++)
                {
                    double ex = x + 0.5 - cx, ey = y + 0.5 - cy;
                    Cover(y * Grid.Width + x, (float)Math.Min(1, r + 0.5 - Math.Sqrt(ex * ex + ey * ey)));
                }
            Blend(c);
        }

        /// <summary>a polygon of pack points, even-odd, sampled at pixel centres, not antialiased</summary>
        public void Fill(double[][] pts, Rgba c)
        {
            if (pts == null || pts.Length < 3) return;
            var ys = new double[pts.Length]; var xs = new double[pts.Length];
            double top = double.MaxValue, bot = double.MinValue;
            for (int i = 0; i < pts.Length; i++)
            {
                (xs[i], ys[i]) = Grid.ToPixel(pts[i][0], pts[i][1]);
                top = Math.Min(top, ys[i]); bot = Math.Max(bot, ys[i]);
            }
            var cross = new List<double>();
            for (int y = Math.Max(0, (int)Math.Floor(top)); y <= Math.Min(Grid.Height - 1, (int)Math.Ceiling(bot)); y++)
            {
                double sy = y + 0.5;
                cross.Clear();
                for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                    if ((ys[i] > sy) != (ys[j] > sy)) cross.Add(xs[i] + (sy - ys[i]) / (ys[j] - ys[i]) * (xs[j] - xs[i]));
                cross.Sort();
                for (int k = 0; k + 1 < cross.Count; k += 2)
                {
                    int from = Math.Max(0, (int)Math.Ceiling(cross[k] - 0.5));
                    int to = Math.Min(Grid.Width - 1, (int)Math.Floor(cross[k + 1] - 0.5));
                    for (int x = from; x <= to; x++) Cover(y * Grid.Width + x, 1);
                }
            }
            Blend(c);
        }

        void Cover(int i, float a)
        {
            if (a <= 0) return;
            if (_cover[i] == 0) _touched.Add(i);
            if (a > _cover[i]) _cover[i] = a;
        }

        void Blend(Rgba c)
        {
            foreach (int i in _touched)
            {
                float a = _cover[i] * c.A / 255f;
                int p = i * 4;
                byte r = Pixels[p], g = Pixels[p + 1], b = Pixels[p + 2];
                Pixels[p] = (byte)(r + (c.R - r) * a);
                Pixels[p + 1] = (byte)(g + (c.G - g) * a);
                Pixels[p + 2] = (byte)(b + (c.B - b) * a);
                Pixels[p + 3] = 255;
                _cover[i] = 0;
            }
            _touched.Clear();
        }
    }
}
