using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>a UV rect of the atlas (v up)</summary>
    public struct UvRect { public double U0, V0, U1, V1; }

    /// <summary>
    /// U-45: the FEAT-156 tree atlas (TS world/trees/textures.ts), drawn in code by the Editor's kit bake, same layout: one
    /// 1024 x 1024 grey RGBA image, the top 768 px 4 x 3 cells of 256 px of branch sprays (TreeSpecies cells; a spray runs
    /// from the trunk end at u = 0 to its tip at u = 1, centred across), the bottom 256 px 8 bark swatches of 128 x 256 that
    /// wrap round and up the trunk. Transparent texels carry their cell's mean grey so mips do not fringe, and every mip
    /// rescales alpha so the share of texels over the 0.5 cutoff stays as at full size. The geometry divides its tints by
    /// the cell means.
    /// </summary>
    public sealed class TreeAtlas
    {
        public const int Size = 1024;
        const int CELLS_X = 4, CELL_PX = 256, BARK_W = 128, BARK_H = 256;

        /// <summary>the mip chain, level 0 first: RGBA bytes, row 0 at the bottom (v = 0), sRGB</summary>
        public readonly List<byte[]> Mips = new List<byte[]>();
        /// <summary>the mean linear value of each branch cell's opaque texels (12) and of each bark swatch (8)</summary>
        public double[] CellMean, BarkMean;

        public static UvRect CellRect(int cell, int inset = 3)
        {
            int cx = cell % CELLS_X, cy = cell / CELLS_X;
            double x0 = cx * CELL_PX + inset, x1 = (cx + 1) * CELL_PX - inset, y0 = cy * CELL_PX + inset, y1 = (cy + 1) * CELL_PX - inset;
            return new UvRect { U0 = x0 / Size, U1 = x1 / Size, V0 = 1 - y1 / Size, V1 = 1 - y0 / Size };
        }

        public static UvRect BarkRect(int i, int inset = 3)
        {
            double x0 = i * BARK_W + inset, x1 = (i + 1) * BARK_W - inset, y0 = 3 * CELL_PX + inset, y1 = 3 * CELL_PX + BARK_H - inset;
            return new UvRect { U0 = x0 / Size, U1 = x1 / Size, V0 = 1 - y1 / Size, V1 = 1 - y0 / Size };
        }

        /// <summary>a branch cell or a bark swatch of the atlas, in texels with y up from the bottom row (v up)</summary>
        public struct Region
        {
            /// <summary>the branch cell (TreeSpecies cells), or the bark swatch when <see cref="Bark"/></summary>
            public int Cell;
            public bool Bark;
            public int X0, Y0, W, H;
        }

        /// <summary>the 12 branch cells, then the 8 bark swatches</summary>
        public static IEnumerable<Region> Layout()
        {
            for (int c = 0; c < 12; c++)
                yield return new Region
                {
                    Cell = c, X0 = c % CELLS_X * CELL_PX, Y0 = Size - (c / CELLS_X + 1) * CELL_PX, W = CELL_PX, H = CELL_PX,
                };
            for (int i = 0; i < 8; i++) yield return new Region { Cell = i, Bark = true, X0 = i * BARK_W, Y0 = 0, W = BARK_W, H = BARK_H };
        }

        sealed class Spray
        {
            public double Droop, Twigs, TwigAngle, TwigLen, TwigDroop, NeedleLen, NeedleW, Density, Spread, Lo, Hi, Stem, Tuft;
            public Func<double, double> Outline;
            public Spray With(Action<Spray> f) { var s = (Spray)MemberwiseClone(); f(s); return s; }
        }

        static (double x, double y, double a) Curve(double x0, double y0, double cx, double cy, double x1, double y1, double t)
        {
            double it = 1 - t;
            double x = it * it * x0 + 2 * it * t * cx + t * t * x1, y = it * it * y0 + 2 * it * t * cy + t * t * y1;
            double dx = 2 * it * (cx - x0) + 2 * t * (x1 - cx), dy = 2 * it * (cy - y0) + 2 * t * (y1 - cy);
            return (x, y, Math.Atan2(dy, dx));
        }

        static void NeedleMass(GreyCanvas c, Strokes s, Func<double> r, Spray st, double x0, double y0, double cx, double cy, double x1, double y1, double from, double scale)
        {
            const int steps = 10;
            var left = new List<double>(); var right = new List<(double, double)>();
            for (int i = 0; i <= steps; i++)
            {
                double t = from + (1 - from) * i / steps;
                var (x, y, a) = Curve(x0, y0, cx, cy, x1, y1, t);
                double taper = st.Tuft > 0 ? 0.55 + 0.45 * Math.Sin(Math.PI * Math.Min(1, (double)i / steps * 0.85 + 0.15)) : 0.45 + 0.55 * Math.Sin(Math.PI * Math.Min(1, t * 0.95 + 0.05));
                double w = st.NeedleLen * scale * taper * 0.75, nx = -Math.Sin(a), ny = Math.Cos(a);
                double lx = x + nx * w * (0.7 + 0.5 * r()), ly = y + ny * w * (0.7 + 0.5 * r());
                left.Add(lx); left.Add(ly);
                double rx = x - nx * w * (0.7 + 0.5 * r()), ry = y - ny * w * (0.7 + 0.5 * r());
                right.Add((rx, ry));
            }
            double g = Math.Floor(st.Lo - 25 + 15 * r() + 0.5);
            // moveTo(left[0]), then lineTo every left point (left[0] again), the right ones back, closePath
            var poly = new List<double>(left);
            for (int i = right.Count - 1; i >= 0; i--) { poly.Add(right[i].Item1); poly.Add(right[i].Item2); }
            c.Fill(poly, g);
            double len = Geom2D.Length(x1 - x0, y1 - y0) * (1 - from);
            int n = (int)Math.Max(3, Math.Floor(len * st.Density + 0.5));
            for (int i = 0; i < n; i++)
            {
                double t = from + (1 - from) * (i + r()) / n;
                var (x, y, a) = Curve(x0, y0, cx, cy, x1, y1, t);
                double taper = 0.55 + 0.45 * Math.Sin(Math.PI * Math.Min(1, t * 1.05));
                foreach (int side in new[] { -1, 1 })
                {
                    double na = a + side * st.Spread * (0.7 + 0.5 * r());
                    double nl = st.NeedleLen * scale * taper * (0.75 + 0.6 * r());
                    s.Line(x, y, x + Math.Cos(na) * nl, y + Math.Sin(na) * nl, st.Lo + (st.Hi - st.Lo) * r(), st.NeedleW * (0.8 + 0.5 * r()));
                }
            }
        }

        static void DrawSpray(GreyCanvas c, int ox, int oy, Spray st, int seed)
        {
            var r = TreeSpecies.Rng(seed);
            var s = new Strokes(); var stems = new Strokes();
            const int W = CELL_PX, H = CELL_PX, m = 6;
            c.Clip(ox + 2, oy + 2, W - 4, H - 4);
            double x0 = ox + m, y0 = oy + H / 2.0, x1 = ox + W - m - st.NeedleLen * 0.5, y1 = oy + H / 2.0 + st.Droop * H * 0.3;
            double cx = ox + W * 0.55, cy = oy + H / 2.0 + st.Droop * H * 0.08;
            for (int i = 0; i < 16; i++)
            {
                var (ax, ay, _) = Curve(x0, y0, cx, cy, x1, y1, i / 16.0); var (bx, by, _) = Curve(x0, y0, cx, cy, x1, y1, (i + 1) / 16.0);
                stems.Line(ax, ay, bx, by, st.Stem, 4 - 2.5 * (i / 16.0));
            }
            var twigs = new List<double[]>();
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < st.Twigs; i++)
                {
                    double t = 0.06 + 0.86 * (i + (side > 0 ? 0.5 : 0) + 0.2 * r()) / st.Twigs;
                    var (bx, by, a) = Curve(x0, y0, cx, cy, x1, y1, t);
                    double half = st.Outline(t) * (H * 0.5 - 4) - st.NeedleLen * 0.5;
                    if (half < 4) continue;
                    double rel = st.TwigAngle * (0.85 + 0.3 * r()), ang = a + side * rel;
                    double L = Math.Min(W * 0.55, half / Math.Max(0.35, Math.Sin(rel))) * st.TwigLen * (0.85 + 0.25 * r());
                    double ex = bx + Math.Cos(ang) * L, ey = by + Math.Sin(ang) * L + st.TwigDroop * L * 0.4;
                    double qx = (bx + ex) / 2 + Math.Cos(a) * L * 0.12, qy = (by + ey) / 2;
                    twigs.Add(new[] { bx, by, qx, qy, ex, ey });
                    for (int k = 0; k < 4; k++)
                    {
                        var (px, py, _) = Curve(bx, by, qx, qy, ex, ey, k / 4.0); var (px2, py2, _) = Curve(bx, by, qx, qy, ex, ey, (k + 1) / 4.0);
                        stems.Line(px, py, px2, py2, st.Stem + 10, 2 - 1.2 * (k / 4.0));
                    }
                }
            stems.Flush(c);
            foreach (var w in twigs) NeedleMass(c, s, r, st, w[0], w[1], w[2], w[3], w[4], w[5], st.Tuft, 0.9);
            NeedleMass(c, s, r, st, x0, y0, cx, cy, x1, y1, st.Tuft > 0 ? 1 - st.Tuft : 0.05, 1.05);
            s.Flush(c);
            c.Unclip();
        }

        static void DrawTwigs(GreyCanvas c, int ox, int oy, int seed, int depth, double spread, double grey, double width)
        {
            var r = TreeSpecies.Rng(seed);
            var s = new Strokes();
            void Grow(double x, double y, double a, double len, double w, int d)
            {
                const int steps = 4;
                double px = x, py = y, pa = a;
                for (int i = 0; i < steps; i++)
                {
                    pa += (r() - 0.5) * 0.35;
                    double nx = px + Math.Cos(pa) * len / steps, ny = py + Math.Sin(pa) * len / steps;
                    s.Line(px, py, nx, ny, grey + (r() - 0.5) * 30, Math.Max(0.6, w * (1 - (double)i / steps * 0.35)));
                    px = nx; py = ny;
                    if (d > 0 && i >= 1 && r() < 0.55) Grow(px, py, pa + (r() < 0.5 ? -1 : 1) * spread * (0.6 + 0.6 * r()), len * (0.45 + 0.2 * r()), w * 0.65, d - 1);
                }
                if (d > 0)
                {
                    Grow(px, py, pa - spread * (0.4 + 0.5 * r()), len * (0.55 + 0.2 * r()), w * 0.7, d - 1);
                    Grow(px, py, pa + spread * (0.4 + 0.5 * r()), len * (0.55 + 0.2 * r()), w * 0.7, d - 1);
                }
            }
            Grow(ox + 8, oy + CELL_PX / 2.0, (r() - 0.5) * 0.2, CELL_PX * 0.36, width, depth);
            c.Clip(ox + 2, oy + 2, CELL_PX - 4, CELL_PX - 4);
            s.Flush(c);
            c.Unclip();
        }

        static void DrawDense(GreyCanvas c, int ox, int oy, int seed)
        {
            var r = TreeSpecies.Rng(seed);
            var s = new Strokes();
            c.Rect(ox, oy, CELL_PX, CELL_PX, 150);
            for (int i = 0; i < 1400; i++)
            {
                double x = ox + r() * CELL_PX, y = oy + r() * CELL_PX, a = Math.PI * (0.25 + 0.5 * r()) * (r() < 0.5 ? 1 : -1) + Math.PI / 2, l = 4 + 6 * r();
                s.Line(x, y, x + Math.Cos(a) * l, y + Math.Sin(a) * l, 110 + 120 * r(), 1.6);
            }
            s.Flush(c);
        }

        static void DrawBark(GreyCanvas c, int i, string kind, int seed)
        {
            var r = TreeSpecies.Rng(seed);
            int ox = i * BARK_W, oy = 3 * CELL_PX;
            const int W = BARK_W, H = BARK_H;
            c.Clip(ox, oy, W, H);
            double bas = kind == "aspen" ? 225 : kind == "smooth" ? 190 : kind == "grain" ? 185 : 150;
            c.Rect(ox, oy, W, H, bas);
            void Wrap(Action<double, double> f) { foreach (int dx in new[] { -W, 0, W }) foreach (int dy in new[] { -H, 0, H }) f(dx, dy); }
            void Blob(double x, double y, double rx, double ry, double g) =>
                Wrap((dx, dy) => c.Ellipse(ox + x + dx, oy + y + dy, rx, ry, Math.Floor(g + 0.5)));
            var s = new Strokes();
            void Line(double x0, double y0, double x1, double y1, double g, double w) => Wrap((dx, dy) => s.Line(ox + x0 + dx, oy + y0 + dy, ox + x1 + dx, oy + y1 + dy, g, w));
            if (kind == "scaly" || kind == "plates")
            {
                int n = kind == "scaly" ? 420 : 160; double sz = kind == "scaly" ? 5 : 11;
                for (int k = 0; k < n; k++) { double x = r() * W, y = r() * H, rx = sz * (0.6 + 0.8 * r()), ry = sz * (0.4 + 0.5 * r()); Blob(x, y, rx, ry, bas - 50 + 90 * r()); }
                for (int k = 0; k < n / 2; k++) { double x = r() * W, y = r() * H; double ex = x + (r() - 0.5) * 8, ey = y + 3 + 6 * r(); Line(x, y, ex, ey, 60 + 30 * r(), 1.2); }
            }
            else if (kind == "furrows")
            {
                for (int k = 0; k < 9; k++)
                {
                    double x = (k + r() * 0.5) * W / 9, w = 4 + 4 * r();
                    for (int y = 0; y < H; y += 8) { double nx = x + (r() - 0.5) * 6; Line(x, y, nx, y + 8, 40 + 25 * r(), w); x = nx; }
                }
                for (int k = 0; k < 220; k++) { double x = r() * W, y = r() * H; double ex = x + (r() - 0.5) * 3, ey = y + 5 + 10 * r(); Line(x, y, ex, ey, 175 + 50 * r(), 1.5); }
            }
            else if (kind == "aspen")
            {
                for (int k = 0; k < 60; k++) { double x = r() * W, y = r() * H; double ey = y + 10 + 30 * r(), g = 205 + 30 * r(); Line(x, y, x, ey, g, 2 + 3 * r()); }
                for (int k = 0; k < 40; k++) { double x = r() * W, y = r() * H, l = 4 + 10 * r(); Line(x - l / 2, y, x + l / 2, y, 95 + 40 * r(), 1.2); }
                for (int k = 0; k < 7; k++)
                {
                    double x = r() * W, y = r() * H, w = 9 + 8 * r();
                    Blob(x, y, w, w * 0.45, 45); Blob(x, y - w * 0.18, w * 0.75, w * 0.2, 70);
                }
            }
            else if (kind == "smooth")
            {
                for (int k = 0; k < 90; k++) { double x = r() * W, y = r() * H; double ex = x + 3 + 6 * r(); Line(x, y, ex, y, 150 + 40 * r(), 1.5); }
                for (int k = 0; k < 30; k++) { double x = r() * W, y = r() * H, rx = 2 + 2 * r(), ry = 1.5 + r(); Blob(x, y, rx, ry, 160); }
            }
            else
            {
                for (int k = 0; k < 140; k++)
                {
                    double x = r() * W, y = r() * H, g = 140 + 80 * r();
                    for (int j = 0; j < 6; j++) { double nx = x + (r() - 0.5) * 3; Line(x, y, nx, y + 8, g, 1 + r() * 1.5); x = nx; y += 8; }
                }
                for (int k = 0; k < 18; k++)
                {
                    double x = r() * W, y = r() * H;
                    for (int j = 0; j < 4; j++) { double nx = x + (r() - 0.5) * 4; Line(x, y, nx, y + 12, 70, 2); x = nx; y += 12; }
                }
            }
            s.Flush(c);
            c.Unclip();
        }

        static double SrgbToLin(int v) { double c = v / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }

        static IEnumerable<(int x, int y, int w, int h)> Regions()
        {
            for (int c = 0; c < 12; c++) yield return ((c % CELLS_X) * CELL_PX, c / CELLS_X * CELL_PX, CELL_PX, CELL_PX);
        }

        public static TreeAtlas Build()
        {
            var c = new GreyCanvas(Size);
            (int, int) At(int cell) => ((cell % CELLS_X) * CELL_PX, cell / CELLS_X * CELL_PX);
            var spruce = new Spray { Droop = 0.22, Twigs = 9, TwigAngle = 0.95, TwigLen = 1, TwigDroop = 0.35, NeedleLen = 13, NeedleW = 2.2, Density = 0.2, Spread = 0.85, Outline = u => 0.35 + 0.6 * Math.Sin(Math.PI * Math.Min(1, u * 0.9 + 0.08)), Lo = 150, Hi = 250, Stem = 95 };
            var fir = new Spray { Droop = 0.04, Twigs = 10, TwigAngle = 1.15, TwigLen = 1, TwigDroop = -0.05, NeedleLen = 11, NeedleW = 2.4, Density = 0.22, Spread = 1.05, Outline = u => 0.45 + 0.45 * Math.Min(1, u * 2.5) * (1 - 0.35 * u), Lo = 140, Hi = 235, Stem = 100 };
            var douglas = new Spray { Droop = -0.05, Twigs = 8, TwigAngle = 0.85, TwigLen = 1.05, TwigDroop = 0.25, NeedleLen = 14, NeedleW = 2.3, Density = 0.2, Spread = 0.95, Outline = u => 0.4 + 0.6 * Math.Sin(Math.PI * Math.Min(1, u * 0.85 + 0.1)), Lo = 150, Hi = 245, Stem = 100 };
            var lodge = new Spray { Droop = -0.1, Twigs = 4, TwigAngle = 0.7, TwigLen = 1, TwigDroop = -0.25, NeedleLen = 30, NeedleW = 2.2, Density = 0.32, Spread = 0.55, Outline = u => 0.3 + 0.6 * u, Lo = 160, Hi = 250, Stem = 100, Tuft = 0.45 };
            var limber = new Spray { Droop = -0.15, Twigs = 7, TwigAngle = 0.8, TwigLen = 1, TwigDroop = -0.35, NeedleLen = 24, NeedleW = 2.2, Density = 0.45, Spread = 0.7, Outline = u => 0.35 + 0.6 * Math.Sin(Math.PI * Math.Min(1, u * 0.8 + 0.2)), Lo = 150, Hi = 245, Stem = 105, Tuft = 0.5 };
            void Sp(int cell, Spray st, int seed) { var (x, y) = At(cell); DrawSpray(c, x, y, st, seed); }
            Sp(0, spruce, 11);
            Sp(1, spruce.With(s => { s.Droop = 0.32; s.Twigs = 8; }), 12);
            Sp(2, fir, 21);
            Sp(3, fir.With(s => { s.Twigs = 9; s.Droop = 0; s.TwigDroop = -0.15; }), 22);
            Sp(4, douglas, 31);
            Sp(5, douglas.With(s => { s.TwigDroop = 0.4; s.Droop = 0.05; }), 32);
            Sp(6, lodge, 41);
            Sp(7, limber, 51);
            { var (x, y) = At(8); DrawTwigs(c, x, y, 61, 5, 0.42, 190, 3.2); }
            { var (x, y) = At(9); DrawTwigs(c, x, y, 62, 5, 0.55, 190, 2.8); }
            { var (x, y) = At(10); DrawTwigs(c, x, y, 71, 2, 0.6, 200, 5); }
            { var (x, y) = At(11); DrawDense(c, x, y, 81); }
            var kinds = new[] { "scaly", "aspen", "smooth", "plates", "furrows", "smooth", "grain", "scaly" };
            for (int i = 0; i < 8; i++) DrawBark(c, i, kinds[i], 91 + i);
            return Finish(c.Read());
        }

        /// <summary>flip to v up, fill the transparent texels with their cell's mean, measure the means, build the mips</summary>
        static TreeAtlas Finish(byte[] img)
        {
            const int A = Size;
            var bas = new byte[A * A * 4];
            for (int y = 0; y < A; y++) Buffer.BlockCopy(img, (A - 1 - y) * A * 4, bas, y * A * 4, A * 4);
            double MeanOf(int x0, int yTop, int w, int h, bool fill)
            {
                double sum = 0, sumLin = 0; int n = 0;
                for (int y = yTop; y < yTop + h; y++)
                {
                    int row = (A - 1 - y) * A;
                    for (int x = x0; x < x0 + w; x++) { int o = (row + x) * 4; if (bas[o + 3] >= 128) { sum += bas[o]; sumLin += SrgbToLin(bas[o]); n++; } }
                }
                double g = n > 0 ? Math.Floor(sum / n + 0.5) : 128;
                if (fill)
                    for (int y = yTop; y < yTop + h; y++)
                    {
                        int row = (A - 1 - y) * A;
                        for (int x = x0; x < x0 + w; x++)
                        {
                            int o = (row + x) * 4;
                            if (bas[o + 3] < 128)
                            {
                                double a = bas[o + 3] / 255.0;
                                byte v = (byte)Math.Floor(bas[o] * a + g * (1 - a) + 0.5);
                                bas[o] = bas[o + 1] = bas[o + 2] = v;
                            }
                        }
                    }
                return n > 0 ? sumLin / n : 0.5;
            }
            var atlas = new TreeAtlas();
            var regions = new List<(int x, int y, int w, int h)>(Regions());
            atlas.CellMean = regions.ConvertAll(q => MeanOf(q.x, q.y, q.w, q.h, true)).ToArray();
            atlas.BarkMean = new double[8];
            for (int i = 0; i < 8; i++) atlas.BarkMean[i] = MeanOf(i * BARK_W, 3 * CELL_PX, BARK_W, BARK_H, false);

            var target = regions.ConvertAll(q =>
            {
                int n = 0;
                for (int yy = q.y; yy < q.y + q.h; yy++) { int row = (A - 1 - yy) * A; for (int xx = q.x; xx < q.x + q.w; xx++) if (bas[(row + xx) * 4 + 3] >= 128) n++; }
                return (double)n / (q.w * q.h);
            });
            atlas.Mips.Add(bas);
            byte[] prev = bas;
            int size = A;
            var hist = new uint[256];
            while (size > 1)
            {
                int ns = size >> 1, rowS = size * 4;
                var o = new byte[ns * ns * 4];
                for (int y = 0; y < ns; y++)
                {
                    int i0 = y * 2 * rowS, q = y * ns * 4;
                    for (int x = 0; x < ns; x++, i0 += 8, q += 4)
                    {
                        int i1 = i0 + rowS;
                        for (int ch = 0; ch < 4; ch++) o[q + ch] = (byte)((prev[i0 + ch] + prev[i0 + 4 + ch] + prev[i1 + ch] + prev[i1 + 4 + ch] + 2) >> 2);
                    }
                }
                int k = A / ns;
                for (int ri = 0; ri < regions.Count; ri++)
                {
                    var (x, yTop, w, h) = regions[ri];
                    int cw = w / k, chh = h / k;
                    if (cw < 4) continue;
                    int x0 = x / k, y0 = (A - yTop - h) / k;
                    Array.Clear(hist, 0, 256);
                    for (int yy = y0; yy < y0 + chh; yy++) for (int xx = x0; xx < x0 + cw; xx++) hist[o[(yy * ns + xx) * 4 + 3]]++;
                    double want = target[ri] * cw * chh, acc = 0;
                    int cut = 255;
                    for (int v = 255; v > 0; v--) { acc += hist[v]; if (acc >= want) { cut = v; break; } }
                    double scale = 128.0 / Math.Max(1, cut);
                    for (int yy = y0; yy < y0 + chh; yy++) for (int xx = x0; xx < x0 + cw; xx++) { int p = (yy * ns + xx) * 4 + 3; o[p] = (byte)Math.Min(255, o[p] * scale); }
                }
                atlas.Mips.Add(o);
                prev = o; size = ns;
            }
            return atlas;
        }
    }
}
