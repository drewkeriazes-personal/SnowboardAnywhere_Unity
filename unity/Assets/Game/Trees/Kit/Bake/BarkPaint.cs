using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The flaky bark swatches painted from photos: small loose scales in upright rows over dark gaps, each a little darker
    /// under its curled lower edge. They wrap round and up the trunk. A swatch covers a grown trunk
    /// about twice as tall as it is wide, so the scales are painted squat. It is grey, tinted by the species' bark
    /// (Species.Bark); <see cref="Colour"/> then gives the spots where a scale has come off their own hue.
    /// </summary>
    sealed class BarkPaint
    {
        const int W = TreeAtlas.BarkW, H = TreeAtlas.BarkH;

        /// <summary>a spot of fresh or lichened bark: its middle and half-axes (px), and red and blue over green (linear)</summary>
        struct Spot { public double X, Y, Rx, Ry, Red, Blue; }

        /// <summary>a scale's half-width and half-height (px), and the rows of them round the trunk</summary>
        public double ScaleW, ScaleH;
        public int Rows;
        /// <summary>the greys of the gaps and of the scales</summary>
        public double Gap, Lo, Hi;
        /// <summary>spots where a scale came off, and spots of lichen</summary>
        public int Fresh, Lichen;
        /// <summary>smooth bark's short raised marks across the trunk, and its rough knots</summary>
        public int Marks, Knots;

        /// <summary>Engelmann spruce: small rough scales</summary>
        public static BarkPaint Spruce() => new BarkPaint { ScaleW = 5.5, ScaleH = 4, Rows = 20, Gap = 78, Lo = 128, Hi = 182, Fresh = 25 };

        /// <summary>lodgepole pine: thin curled flakes a few cm long, orange where one came off, a little lichen</summary>
        public static BarkPaint Lodgepole() =>
            new BarkPaint { ScaleW = 4, ScaleH = 3.8, Rows = 27, Gap = 88, Lo = 142, Hi = 198, Fresh = 150, Lichen = 50 };

        /// <summary>subalpine fir: smooth pale grey, resin blisters in short marks across it, a few rough knots</summary>
        public static BarkPaint Fir() =>
            new BarkPaint { ScaleW = 13, ScaleH = 9, Rows = 9, Gap = 158, Lo = 164, Hi = 186, Marks = 170, Knots = 6, Lichen = 60 };

        /// <summary>Douglas-fir: long corky ridges over deep furrows</summary>
        public static BarkPaint Douglas() =>
            new BarkPaint { ScaleW = 5.5, ScaleH = 15, Rows = 13, Gap = 62, Lo = 118, Hi = 176, Fresh = 12 };

        /// <summary>limber pine: grey plates, wider than a lodgepole's flakes</summary>
        public static BarkPaint Limber() =>
            new BarkPaint { ScaleW = 6.5, ScaleH = 7, Rows = 14, Gap = 96, Lo = 146, Hi = 196, Fresh = 20, Lichen = 40 };

        readonly List<Spot> spots = new List<Spot>();

        public void Draw(GreyCanvas c, int x0, int y0, int seed)
        {
            var r = TreeSpecies.Rng(seed);
            c.Clip(x0, y0, W, H);
            c.Rect(x0, y0, W, H, Gap);
            // the swatch wraps: a scale over one edge comes in at the other. Seven uneven corners, no two scales alike
            void Blob(double x, double y, double rx, double ry, double g, double[] edge)
            {
                (x, y) = (Wrap(x, W), Wrap(y, H));
                for (int dx = x < rx ? 1 : 0, sx = x > W - rx ? -1 : 0; sx <= dx; sx++)
                    for (int dy = y < ry ? 1 : 0, sy = y > H - ry ? -1 : 0; sy <= dy; sy++)
                        c.Fill(Scale(x0 + x + sx * W, y0 + y + sy * H, rx, ry, edge), Math.Floor(g + 0.5));
            }
            double[] Edge()
            {
                var e = new double[Corners];
                for (int i = 0; i < e.Length; i++) e[i] = 0.6 + 0.5 * r();
                return e;
            }
            double step = ScaleH * 1.15, rowW = (double)W / Rows;
            for (int row = 0; row < Rows; row++)
                for (double y = r() * step; y < H; y += step * (0.75 + 0.5 * r()))
                {
                    double x = (row + 0.5 + (r() - 0.5) * 1.2) * rowW, rx = ScaleW * (0.65 + 0.6 * r()), ry = ScaleH * (0.65 + 0.6 * r());
                    double g = KitParts.Lerp(Lo, Hi, r());
                    var edge = Edge();
                    // the shade under the lifted lower edge, the scale, its lit upper curl
                    Blob(x, y + ry * 0.3, rx * 1.1, ry, Gap, edge);
                    Blob(x, y, rx, ry, g, edge);
                    Blob(x, y - ry * 0.35, rx * 0.7, ry * 0.4, Math.Min(Hi + 12, g + 18), edge);
                }
            for (int i = 0; i < Marks; i++)
            {
                double x = r() * W, y = r() * H, wide = 2.5 + 3.5 * r();
                Blob(x, y + 0.8, wide, 1.3, Gap - 45, Edge());
                Blob(x, y, wide, 1, Hi + 18, Edge());
            }
            for (int i = 0; i < Knots; i++)
            {
                double x = r() * W, y = r() * H, size = 4 + 3 * r();
                Blob(x, y, size * 1.5, size, Gap - 40, Edge());
                Blob(x, y, size, size * 0.7, Gap - 85, Edge());
            }
            void Spots(int n, double rx, double ry, double red, double blue, double grey)
            {
                for (int i = 0; i < n; i++)
                {
                    var s = new Spot
                    {
                        X = r() * W, Y = r() * H, Rx = rx * (0.7 + 0.6 * r()), Ry = ry * (0.6 + 0.8 * r()), Red = red, Blue = blue,
                    };
                    spots.Add(s);
                    Blob(s.X, s.Y, s.Rx, s.Ry, grey + 20 * (r() - 0.5), Edge());
                }
            }
            Spots(Fresh, 2.2, 2.3, 1.5, 0.5, Lo);
            Spots(Lichen, 1.4, 0.9, 1.1, 0.55, Hi);
            c.Unclip();
        }

        const int Corners = 7;

        static List<double> Scale(double x, double y, double rx, double ry, double[] edge)
        {
            var p = new List<double>(Corners * 2);
            for (int i = 0; i < Corners; i++)
            {
                double a = i * Math.PI * 2 / Corners;
                p.Add(x + Math.Cos(a) * rx * edge[i]); p.Add(y + Math.Sin(a) * ry * edge[i]);
            }
            return p;
        }

        static double Wrap(double v, double n) => v - Math.Floor(v / n) * n;

        /// <summary>
        /// the hue on the finished image (RGBA, row 0 at the bottom, the swatch's bottom left at (x0, 0)): the spots their own, then
        /// red and blue scaled until each averages to green's mean, so the swatch still averages to a grey and the bark's
        /// colour stays Species.Bark's
        /// </summary>
        public void Colour(byte[] image, int x0)
        {
            if (spots.Count == 0) return;
            double[] red = new double[W * H], green = new double[W * H], blue = new double[W * H];
            double sumR = 0, sumG = 0, sumB = 0;
            for (int i = 0; i < W * H; i++)
            {
                double g = green[i] = TreeAtlas.SrgbToLin(image[At(i, x0) + 1]), kr = 1, kb = 1;
                foreach (var s in spots)
                {
                    double k = Inside(s, i % W + 0.5, H - i / W - 0.5);
                    kr += (s.Red - kr) * k; kb += (s.Blue - kb) * k;
                }
                sumG += g; sumR += red[i] = g * kr; sumB += blue[i] = g * kb;
            }
            for (int i = 0; i < W * H; i++)
            {
                image[At(i, x0)] = TreeAtlas.LinToSrgb(red[i] * sumG / sumR);
                image[At(i, x0) + 2] = TreeAtlas.LinToSrgb(blue[i] * sumG / sumB);
            }
        }

        static int At(int i, int x0) => (i / W * TreeAtlas.Size + x0 + i % W) * 4;

        /// <summary>1 inside the spot, easing to 0 at its edge, round the swatch's seams (canvas pixels, y down)</summary>
        static double Inside(in Spot s, double x, double y)
        {
            double dx = Math.Abs(x - s.X), dy = Math.Abs(y - s.Y);
            dx = Math.Min(dx, W - dx) / (s.Rx + 0.5); dy = Math.Min(dy, H - dy) / (s.Ry + 0.5);
            return KitParts.Clamp01((1 - Math.Sqrt(dx * dx + dy * dy)) * 1.6);
        }
    }
}
