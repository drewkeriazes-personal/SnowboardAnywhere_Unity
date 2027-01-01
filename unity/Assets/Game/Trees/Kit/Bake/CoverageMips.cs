using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>a rectangle of texels at level 0, row 0 at the bottom</summary>
    public struct TexelRect
    {
        public int X, Y, W, H;
        public TexelRect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
    }

    /// <summary>
    /// Mip chains for alpha-tested (or alpha to coverage) cutouts that keep their coverage: a 2 x 2 box filter thins a
    /// cutout at its cut as the mips shrink, so at every level each tile's alpha is rescaled until the share of its texels at
    /// or over the cut is level 0's again (Ben Golus, "Anti-aliased Alpha Test: The Esoteric Alpha To Coverage"). RGBA bytes,
    /// row 0 at the bottom; level n is max(1, size &gt;&gt; n) on each side, as Unity's chain.
    /// </summary>
    public static class CoverageMips
    {
        /// <summary>
        /// the whole chain from <paramref name="level0"/> (its first entry, the same array): each level a box of the one above,
        /// then each tile at least <paramref name="minTile"/> texels on a side rescaled to level 0's share at <paramref name="cut"/>.
        /// The plain rescale (the card atlas's, as TS) scales alpha so the new cut lands on the cut. With <paramref name="exact"/>,
        /// for alpha to coverage: a box of a hard cutout leaves many texels on one value, which a scale can only take or
        /// leave together, so just enough of them, spread in scan order, drop under the cut that the share lands on level
        /// 0's to half a texel; and the kept texels map to halfway from the cut to 255 and up, the rest to half the cut and
        /// down, so an opaque crown stays opaque and no texel sits near the cut, where alpha to coverage gives a share of a
        /// pixel the alpha test gave whole or not at all. <paramref name="fill"/>: how many times level 0's share a tile keeps
        /// at a level (level, tile), for a cutout that should close up far away.
        /// </summary>
        public static List<byte[]> Build(
            byte[] level0, int width, int height, IReadOnlyList<TexelRect> tiles, byte cut, int minTile, bool exact = false,
            Func<int, int, double> fill = null)
        {
            if (level0.Length != width * height * 4) throw new ArgumentException($"{width} x {height} RGBA is not {level0.Length} bytes");
            var target = new double[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                var r = tiles[t];
                int n = 0;
                for (int y = r.Y; y < r.Y + r.H; y++) for (int x = r.X; x < r.X + r.W; x++) if (level0[(y * width + x) * 4 + 3] >= cut) n++;
                target[t] = (double)n / (r.W * r.H);
            }
            var mips = new List<byte[]> { level0 };
            var hist = new uint[256];
            int w = width, h = height;
            for (int level = 1; w > 1 || h > 1; level++)
            {
                var o = Box(mips[level - 1], w, h, out w, out h);
                for (int t = 0; t < tiles.Count; t++)
                {
                    var r = tiles[t];
                    int x0 = r.X >> level, y0 = r.Y >> level, cw = r.W >> level, ch = r.H >> level;
                    if (cw < minTile || ch < minTile) continue;
                    Array.Clear(hist, 0, 256);
                    for (int y = y0; y < y0 + ch; y++) for (int x = x0; x < x0 + cw; x++) hist[o[(y * w + x) * 4 + 3]]++;
                    // the lowest alpha that still leaves the target share at or over it becomes the cut
                    double want = Math.Min(1, target[t] * (fill?.Invoke(level, t) ?? 1)) * cw * ch, acc = 0;
                    int at = 255;
                    // short of the share with every texel that shows at all, they are all kept
                    for (int v = 255; v > 0; v--)
                    {
                        if (hist[v] == 0) continue;
                        (acc, at) = (acc + hist[v], v);
                        if (acc >= want) break;
                    }
                    if (exact) Remap(o, w, x0, y0, cw, ch, at, (int)hist[at], acc - want, cut);
                    else
                    {
                        double scale = (double)cut / Math.Max(1, at); // the 1e-6 below: a texel at the new cut must not round under it
                        for (int y = y0; y < y0 + ch; y++)
                            for (int x = x0; x < x0 + cw; x++)
                            {
                                int p = (y * w + x) * 4 + 3;
                                o[p] = (byte)Math.Min(255, o[p] * scale + 1e-6);
                            }
                    }
                }
                mips.Add(o);
            }
            return mips;
        }

        /// <summary>
        /// one tile's alpha, order kept: <paramref name="at"/> and over to (cut + 255) / 2 .. 255, under it to 0 .. cut / 2,
        /// and of the <paramref name="tied"/> texels on <paramref name="at"/>, the <paramref name="excess"/> over the target
        /// share under
        /// </summary>
        static void Remap(byte[] o, int w, int x0, int y0, int cw, int ch, int at, int tied, double excess, byte cut)
        {
            int drop = Math.Max(0, Math.Min(tied, (int)Math.Round(excess)));
            int keptLo = (cut + 256) / 2, underHi = cut / 2;
            double over = (255.0 - keptLo) / Math.Max(1, 255 - at), under = (double)underHi / Math.Max(1, at - 1);
            int seen = 0;
            for (int y = y0; y < y0 + ch; y++)
                for (int x = x0; x < x0 + cw; x++)
                {
                    int p = (y * w + x) * 4 + 3, a = o[p];
                    bool kept = a > at;
                    if (a == at) { kept = (seen + 1) * drop / tied == seen * drop / tied; seen++; }
                    if (!kept) o[p] = (byte)Math.Round(Math.Min(a, at - 1) * under);
                    else o[p] = at == 255 ? (byte)255 : (byte)Math.Round(keptLo + (a - at) * over);
                }
        }

        /// <summary>a regular grid of <paramref name="tile"/> px tiles over a width x height image</summary>
        public static TexelRect[] Grid(int width, int height, int tile)
        {
            int cols = width / tile, rows = height / tile;
            var g = new TexelRect[cols * rows];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) g[r * cols + c] = new TexelRect(c * tile, r * tile, tile, tile);
            return g;
        }

        /// <summary>
        /// <paramref name="mips"/> takes the alpha of <paramref name="alpha"/>'s levels past 0 and keeps its own colour (a GPU
        /// chain averages sRGB in linear, which a byte box would not); throws when the two chains differ in shape
        /// </summary>
        public static void KeepAlpha(List<byte[]> mips, List<byte[]> alpha, string name)
        {
            if (mips.Count != alpha.Count)
                throw new InvalidOperationException($"{name}: {mips.Count} mips, the coverage chain {alpha.Count}");
            for (int m = 1; m < mips.Count; m++)
            {
                byte[] dst = mips[m], src = alpha[m];
                if (dst.Length != src.Length)
                    throw new InvalidOperationException($"{name} mip {m}: {dst.Length} bytes, the coverage chain {src.Length}");
                for (int p = 3; p < dst.Length; p += 4) dst[p] = src[p];
            }
        }

        /// <summary>the next level down: each texel the rounded mean of its 2 x 2 (an odd side drops its last row or column)</summary>
        static byte[] Box(byte[] src, int w, int h, out int nw, out int nh)
        {
            nw = Math.Max(1, w >> 1); nh = Math.Max(1, h >> 1);
            var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
            {
                int r0 = 2 * y * w, r1 = Math.Min(2 * y + 1, h - 1) * w;
                for (int x = 0; x < nw; x++)
                {
                    int c0 = 2 * x, c1 = Math.Min(2 * x + 1, w - 1), q = (y * nw + x) * 4;
                    int a = (r0 + c0) * 4, b = (r0 + c1) * 4, c = (r1 + c0) * 4, d = (r1 + c1) * 4;
                    for (int ch = 0; ch < 4; ch++) o[q + ch] = (byte)((src[a + ch] + src[b + ch] + src[c + ch] + src[d + ch] + 2) >> 2);
                }
            }
            return o;
        }
    }
}
