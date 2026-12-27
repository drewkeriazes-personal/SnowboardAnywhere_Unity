using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The card atlas's detail map, made from <see cref="TreeAtlas"/>'s level 0 in the Editor's kit bake: one RGBA image of
    /// the atlas's size, linear, row 0 at the bottom. R and G are the tangent normal's x (along u) and y (along v) as
    /// 128 + 127 n, read from the grey as a height; B is how much sunlight the texel lets through: needles are thin, more
    /// so where few others surround them, the needle mass is thicker, and stems, bare twigs and bark let none through.
    /// A is 255 here; the bake lays <see cref="SnowCatch"/> into it. Transparent texels carry the
    /// flat normal and their cell's mean translucency, so the mips do not fringe.
    /// </summary>
    public static class CardMaps
    {
        /// <summary>the normal's tilt per unit of grey slope (0..1 a texel, the Sobel kernel's weight 4 taken out)</summary>
        const double Relief = 2.5;
        /// <summary>the cells of needle sprays; the twig cells (8 to 10) are bare wood and 11 is the dense foliage mass</summary>
        public const int NeedleCells = 8;
        const int DenseCell = 11;
        /// <summary>the dense cell is one opaque mass: it lets this much through</summary>
        const double DenseThrough = 0.2;
        /// <summary>sRGB grey below which a spray texel is a stem (the stems are drawn at 95 to 115, the needles from 140)</summary>
        const double StemGrey = 115, NeedleGrey = 145;
        /// <summary>the half-width of the square a needle's surround is counted in (texels)</summary>
        const int Surround = 2;

        /// <summary>level 0 of the detail map for the atlas's level 0 (<see cref="TreeAtlas.Mips"/>[0])</summary>
        public static byte[] Build(byte[] atlas)
        {
            int A = TreeAtlas.Size;
            if (atlas.Length != A * A * 4) throw new ArgumentException($"the atlas is {atlas.Length} bytes, not {A} x {A} RGBA");
            var o = new byte[atlas.Length];
            foreach (var r in TreeAtlas.Layout())
            {
                bool bark = r.Bark, needles = !bark && r.Cell < NeedleCells, dense = r.Cell == DenseCell;
                double sum = 0; int n = 0;
                var through = new double[r.W * r.H];
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        int i = Index(r, x, y);
                        if (atlas[i + 3] < 128) { through[y * r.W + x] = -1; continue; }
                        double t = bark ? 0 : dense ? DenseThrough : needles ? Needle(atlas, r, x, y) : 0;
                        through[y * r.W + x] = t; sum += t; n++;
                    }
                double fill = n > 0 ? sum / n : 0;
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        int i = Index(r, x, y);
                        double t = through[y * r.W + x];
                        if (t < 0) { o[i] = o[i + 1] = 128; o[i + 2] = Byte(fill); o[i + 3] = 255; continue; }
                        // Sobel on the grey, the bark swatches wrapping as they do round the trunk, a cell clamped at its edge
                        // (green: the one channel a hued bark swatch leaves as painted)
                        double G(int dx, int dy) => atlas[Index(r, Wrap(x + dx, r.W, bark), Wrap(y + dy, r.H, bark)) + 1] / 255.0;
                        double gx = (G(1, -1) + 2 * G(1, 0) + G(1, 1) - G(-1, -1) - 2 * G(-1, 0) - G(-1, 1)) / 4;
                        double gy = (G(-1, 1) + 2 * G(0, 1) + G(1, 1) - G(-1, -1) - 2 * G(0, -1) - G(1, -1)) / 4;
                        double nx = -gx * Relief, ny = -gy * Relief, l = Math.Sqrt(nx * nx + ny * ny + 1);
                        o[i] = Signed(nx / l); o[i + 1] = Signed(ny / l); o[i + 2] = Byte(t); o[i + 3] = 255;
                    }
            }
            return o;
        }

        /// <summary>the mean translucency (0..1) over the needle cards' opaque texels: what the LODs drawn without the map use</summary>
        public static double MeanThrough(byte[] atlas, byte[] detail)
        {
            double sum = 0; int n = 0;
            foreach (var r in TreeAtlas.Layout())
            {
                if (r.Bark || r.Cell >= NeedleCells) continue;
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        int i = Index(r, x, y);
                        if (atlas[i + 3] >= 128) { sum += detail[i + 2] / 255.0; n++; }
                    }
            }
            return n > 0 ? sum / n : 0;
        }

        /// <summary>the mip chain from level 0, each a 2 x 2 box average rounded as <see cref="TreeAtlas"/>'s own</summary>
        public static List<byte[]> Mips(byte[] level0)
        {
            var mips = new List<byte[]> { level0 };
            int size = TreeAtlas.Size;
            byte[] prev = level0;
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
                        for (int ch = 0; ch < 4; ch++)
                            o[q + ch] = (byte)((prev[i0 + ch] + prev[i0 + 4 + ch] + prev[i1 + ch] + prev[i1 + 4 + ch] + 2) >> 2);
                    }
                }
                mips.Add(o);
                prev = o; size = ns;
            }
            return mips;
        }

        /// <summary>a needle texel's translucency: thin needles let most through, the mass and the stems under it less</summary>
        static double Needle(byte[] atlas, TreeAtlas.Region r, int x, int y)
        {
            int opaque = 0, all = 0;
            for (int dy = -Surround; dy <= Surround; dy++)
                for (int dx = -Surround; dx <= Surround; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= r.W || yy >= r.H) continue;
                    all++;
                    if (atlas[Index(r, xx, yy) + 3] >= 128) opaque++;
                }
            double crowd = (double)opaque / all, grey = atlas[Index(r, x, y)];
            double needle = Math.Max(0, Math.Min(1, (grey - StemGrey) / (NeedleGrey - StemGrey)));
            return needle * Math.Min(1, 1.2 - 0.6 * crowd);
        }

        static int Wrap(int v, int n, bool wrap) => wrap ? ((v % n) + n) % n : Math.Max(0, Math.Min(n - 1, v));

        /// <summary>the byte offset of region texel (x, y), y up from the region's bottom row</summary>
        static int Index(TreeAtlas.Region r, int x, int y) => ((r.Y0 + y) * TreeAtlas.Size + r.X0 + x) * 4;

        /// <summary>-1..1 as 1..255 with 0 at 128 exactly, so a flat texel is flat (the shader reads (b - 128) / 127)</summary>
        static byte Signed(double v) => (byte)(128 + Math.Round(127 * Math.Max(-1, Math.Min(1, v)), MidpointRounding.AwayFromZero));

        static byte Byte(double v) => (byte)Math.Max(0, Math.Min(255, Math.Floor(v * 255 + 0.5)));
    }
}
