using System;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// The snow's surface contrast in a frame, as TS tools/lenscheck.mjs measures it: over the slope below the horizon (the
    /// band 10 to 90 % across and 60 to 95 % down), every second pixel's log luminance less a box blur 13 samples across
    /// (the shading of the snow's bumps and dips), its spread over the snow (linear luminance at least 0.12, so not trees,
    /// signs or rocks). A lens that brings out the snow's shape in flat light raises it.
    /// </summary>
    public static class LensContrast
    {
        /// <summary>the blur's half width in samples (TS R = 6, about 25 px across at 2 px a sample)</summary>
        const int R = 6;
        /// <summary>linear luminance under which a sample is not snow</summary>
        const double SnowFloor = 0.12;

        /// <summary>the spread of the high-passed log luminance over the snow, and the band's mean linear luminance</summary>
        public readonly struct Result
        {
            public readonly double Contrast, Mean;
            public Result(double contrast, double mean) { Contrast = contrast; Mean = mean; }
        }

        /// <summary>
        /// The contrast of an 8-bit sRGB frame <paramref name="w"/> by <paramref name="h"/>, <paramref name="channels"/> bytes a
        /// pixel (red, green, blue first). <paramref name="bottomUp"/>: the first row is the bottom one (Unity's ReadPixels).
        /// A band with no snow, or too narrow for the blur, has contrast 0.
        /// </summary>
        public static Result Measure(byte[] pixels, int w, int h, int channels, bool bottomUp)
        {
            if (pixels == null) throw new ArgumentNullException(nameof(pixels));
            if (pixels.Length < w * h * channels) throw new ArgumentException($"{pixels.Length} bytes for {w}x{h}x{channels}");
            // JS Math.round: halves up
            int x0 = (int)Math.Floor(w * 0.1 + 0.5), x1 = (int)Math.Floor(w * 0.9 + 0.5);
            int y0 = (int)Math.Floor(h * 0.6 + 0.5), y1 = (int)Math.Floor(h * 0.95 + 0.5);
            int gw = (x1 - x0) / 2, gh = (y1 - y0) / 2;
            if (gw <= 0 || gh <= 0) return new Result(0, 0);
            var lum = new double[gw * gh];
            var lg = new double[gw * gh];
            double mean = 0;
            for (int j = 0; j < gh; j++)
            {
                int row = y0 + j * 2;
                if (bottomUp) row = h - 1 - row;
                for (int i = 0; i < gw; i++)
                {
                    int o = (row * w + x0 + i * 2) * channels;
                    double l = 0.2126 * Linear(pixels[o]) + 0.7152 * Linear(pixels[o + 1]) + 0.0722 * Linear(pixels[o + 2]);
                    lum[j * gw + i] = l;
                    lg[j * gw + i] = Math.Log(l + 1e-3);
                    mean += l;
                }
            }
            mean /= gw * gh;
            // the integral image of the log luminance, for the box blur
            int iw = gw + 1;
            var sum = new double[iw * (gh + 1)];
            for (int j = 0; j < gh; j++)
                for (int i = 0; i < gw; i++)
                    sum[(j + 1) * iw + i + 1] = lg[j * gw + i] + sum[j * iw + i + 1] + sum[(j + 1) * iw + i] - sum[j * iw + i];
            const double box = (2 * R + 1) * (2 * R + 1);
            int n = 0;
            double s = 0, s2 = 0;
            for (int j = R; j < gh - R; j++)
                for (int i = R; i < gw - R; i++)
                {
                    if (lum[j * gw + i] < SnowFloor) continue;
                    double blur = (sum[(j + R + 1) * iw + i + R + 1] - sum[(j - R) * iw + i + R + 1] - sum[(j + R + 1) * iw + i - R]
                        + sum[(j - R) * iw + i - R]) / box;
                    double hp = lg[j * gw + i] - blur;
                    s += hp;
                    s2 += hp * hp;
                    n++;
                }
            double m = s / Math.Max(1, n);
            return new Result(Math.Sqrt(Math.Max(0, s2 / Math.Max(1, n) - m * m)), mean);
        }

        /// <summary>an 8-bit sRGB channel as linear light</summary>
        internal static double Linear(byte b)
        {
            double v = b / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
    }
}
