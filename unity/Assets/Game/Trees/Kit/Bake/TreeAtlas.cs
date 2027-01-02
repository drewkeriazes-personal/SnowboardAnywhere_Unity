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
        internal const int BarkW = BARK_W, BarkH = BARK_H;

        /// <summary>the mip chain, level 0 first: RGBA bytes, row 0 at the bottom (v = 0), sRGB</summary>
        public readonly List<byte[]> Mips = new List<byte[]>();
        /// <summary>the mean linear value of each branch cell's opaque texels (12) and of each bark swatch (8)</summary>
        public double[] CellMean, BarkMean;
        /// <summary>the stem and the twigs drawn in each needle cell (0 to 7), which snow lies along (<see cref="SnowCatch"/>)</summary>
        public List<SnowStem>[] Stems;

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
            // the cell is opaque to its edges: unclipped, its strokes would show at the foot of the cell above
            c.Clip(ox, oy, CELL_PX, CELL_PX);
            c.Rect(ox, oy, CELL_PX, CELL_PX, 150);
            for (int i = 0; i < 1400; i++)
            {
                double x = ox + r() * CELL_PX, y = oy + r() * CELL_PX, a = Math.PI * (0.25 + 0.5 * r()) * (r() < 0.5 ? 1 : -1) + Math.PI / 2, l = 4 + 6 * r();
                s.Line(x, y, x + Math.Cos(a) * l, y + Math.Sin(a) * l, 110 + 120 * r(), 1.6);
            }
            s.Flush(c);
            c.Unclip();
        }

        static void DrawBark(GreyCanvas c, int i, string kind, int seed)
        {
            var r = TreeSpecies.Rng(seed);
            int ox = i * BARK_W, oy = 3 * CELL_PX;
            const int W = BARK_W, H = BARK_H;
            c.Clip(ox, oy, W, H);
            double bas = kind == "aspen" ? 225 : kind == "grain" ? 185 : 150;
            c.Rect(ox, oy, W, H, bas);
            void Wrap(Action<double, double> f) { foreach (int dx in new[] { -W, 0, W }) foreach (int dy in new[] { -H, 0, H }) f(dx, dy); }
            void Blob(double x, double y, double rx, double ry, double g) =>
                Wrap((dx, dy) => c.Ellipse(ox + x + dx, oy + y + dy, rx, ry, Math.Floor(g + 0.5)));
            var s = new Strokes();
            void Line(double x0, double y0, double x1, double y1, double g, double w) => Wrap((dx, dy) => s.Line(ox + x0 + dx, oy + y0 + dy, ox + x1 + dx, oy + y1 + dy, g, w));
            if (kind == "scaly")
            {
                const int n = 420; const double sz = 5;
                for (int k = 0; k < n; k++) { double x = r() * W, y = r() * H, rx = sz * (0.6 + 0.8 * r()), ry = sz * (0.4 + 0.5 * r()); Blob(x, y, rx, ry, bas - 50 + 90 * r()); }
                for (int k = 0; k < n / 2; k++) { double x = r() * W, y = r() * H; double ex = x + (r() - 0.5) * 8, ey = y + 3 + 6 * r(); Line(x, y, ex, ey, 60 + 30 * r(), 1.2); }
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

        internal static byte LinToSrgb(double c)
        {
            c = Math.Max(0, Math.Min(1, c));
            return (byte)Math.Floor((c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055) * 255 + 0.5);
        }

        internal static double SrgbToLin(int v)
        {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static IEnumerable<(int x, int y, int w, int h)> Regions()
        {
            for (int c = 0; c < 12; c++) yield return ((c % CELLS_X) * CELL_PX, c / CELLS_X * CELL_PX, CELL_PX, CELL_PX);
        }

        public static TreeAtlas Build()
        {
            var c = new GreyCanvas(Size);
            (int, int) At(int cell) => ((cell % CELLS_X) * CELL_PX, cell / CELLS_X * CELL_PX);
            var stems = new List<SnowStem>[CardMaps.NeedleCells];
            void Shoots(int cell, ShootPaint p, int seed) { var (x, y) = At(cell); stems[cell] = p.Draw(c, x, y, seed); }
            Shoots(TreeSpecies.SpruceA, ShootPaint.Spruce(0.22, 10), 11);
            Shoots(TreeSpecies.SpruceB, ShootPaint.Spruce(0.32, 9), 12);
            Shoots(TreeSpecies.FirA, ShootPaint.Fir(0.04, 7), 21);
            Shoots(TreeSpecies.FirB, ShootPaint.Fir(0.16, 6), 22);
            Shoots(TreeSpecies.DouglasA, ShootPaint.Douglas(-0.05, 0.3), 31);
            Shoots(TreeSpecies.DouglasB, ShootPaint.Douglas(0.12, 0.5), 32);
            Shoots(TreeSpecies.LodgepoleCell, ShootPaint.Lodgepole(), 41);
            Shoots(TreeSpecies.LimberCell, ShootPaint.Limber(), 51);
            { var (x, y) = At(8); DrawTwigs(c, x, y, 61, 5, 0.42, 190, 3.2); }
            { var (x, y) = At(9); DrawTwigs(c, x, y, 62, 5, 0.55, 190, 2.8); }
            { var (x, y) = At(10); DrawTwigs(c, x, y, 71, 2, 0.6, 200, 5); }
            { var (x, y) = At(11); DrawDense(c, x, y, 81); }
            var painted = new Dictionary<int, BarkPaint>
            {
                [0] = BarkPaint.Spruce(), [2] = BarkPaint.Fir(), [3] = BarkPaint.Lodgepole(),
                [4] = BarkPaint.Douglas(), [5] = BarkPaint.Limber(),
            };
            var kinds = new[] { null, "aspen", null, null, null, null, "grain", "scaly" };
            for (int i = 0; i < 8; i++)
                if (painted.TryGetValue(i, out var paint)) paint.Draw(c, i * BARK_W, 3 * CELL_PX, 91 + i);
                else DrawBark(c, i, kinds[i], 91 + i);
            var atlas = Finish(c.Read(), painted);
            atlas.Stems = stems;
            return atlas;
        }

        /// <summary>flip to v up, fill the transparent texels with their cell's mean, measure the means, build the mips</summary>
        static TreeAtlas Finish(byte[] img, Dictionary<int, BarkPaint> barks)
        {
            const int A = Size;
            var bas = new byte[A * A * 4];
            for (int y = 0; y < A; y++) Buffer.BlockCopy(img, (A - 1 - y) * A * 4, bas, y * A * 4, A * 4);
            foreach (var b in barks) b.Value.Colour(bas, b.Key * BARK_W);
            double MeanOf(int x0, int yTop, int w, int h, bool fill)
            {
                double sum = 0, sumLin = 0; int n = 0;
                for (int y = yTop; y < yTop + h; y++)
                {
                    int row = (A - 1 - y) * A;
                    for (int x = x0; x < x0 + w; x++) 
                    {
                        int o = (row + x) * 4;
                        if (bas[o + 3] >= 128) { sum += bas[o + 1]; sumLin += SrgbToLin(bas[o + 1]); n++; }
                    }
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

            // the cells as level-0 rects, row 0 at the bottom; the cards cut at 0.5, and a cell under 4 px keeps its box
            var cells = regions.ConvertAll(q => new TexelRect(q.x, A - q.y - q.h, q.w, q.h));
            atlas.Mips.AddRange(CoverageMips.Build(bas, A, A, cells, 128, 4, fill: FarFill));
            return atlas;
        }

        /// <summary>
        /// How much more of a spire's spray is solid at a mip: a real crown has far more twigs behind the front ones than the
        /// kit has cards, so from afar no sky or snow shows through it. Full size to a 64 px cell is as painted.
        /// </summary>
        public static double FarFill(int level, int cell) =>
            cell > TreeSpecies.DouglasB ? 1 : level switch { 0 or 1 or 2 => 1, 3 => 1.15, 4 => 1.3, _ => 1.45 };
    }
}
