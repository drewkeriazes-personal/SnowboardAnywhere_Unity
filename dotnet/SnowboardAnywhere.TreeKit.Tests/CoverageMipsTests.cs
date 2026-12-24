using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// <see cref="CoverageMips"/>: mips of a hard cutout that keep each tile's share of texels at the cut, as the impostor
    /// albedo's are built (TreeKitBake) and the card atlas's (<see cref="TreeAtlas"/>).
    /// </summary>
    public sealed class CoverageMipsTests
    {
        const int W = 128, H = 64, T = 64;
        const byte Cut = 102;

        /// <summary>two 64 px tiles of thin needles, opaque or clear as a baked impostor's are, sparse and dense</summary>
        static byte[] Needles()
        {
            var img = new byte[W * H * 4];
            var rng = new Random(7);
            for (int tile = 0; tile < 2; tile++)
                for (int s = 0; s < (tile == 0 ? 14 : 40); s++)
                {
                    double x = tile * T + 4 + rng.NextDouble() * (T - 8), y = 4 + rng.NextDouble() * (H - 8);
                    double a = rng.NextDouble() * Math.PI, len = 6 + rng.NextDouble() * 14;
                    for (double u = 0; u < len; u += 0.25)
                    {
                        int px = (int)(x + Math.Cos(a) * u), py = (int)(y + Math.Sin(a) * u);
                        if (px < tile * T || px >= (tile + 1) * T || py < 0 || py >= H) continue;
                        int o = (py * W + px) * 4;
                        img[o] = 60; img[o + 1] = 90; img[o + 2] = 50; img[o + 3] = 255;
                    }
                }
            return img;
        }

        static double Share(byte[] mip, int level, int tile)
        {
            int w = W >> level, t = T >> level, n = 0;
            for (int y = 0; y < t; y++) for (int x = tile * t; x < (tile + 1) * t; x++) if (mip[(y * w + x) * 4 + 3] >= Cut) n++;
            return (double)n / (t * t);
        }

        static List<byte[]> Chain(bool exact, int minTile = 2) =>
            CoverageMips.Build(Needles(), W, H, CoverageMips.Grid(W, H, T), Cut, minTile, exact);

        [Test]
        public void EachTileKeepsItsShareDownTheMips()
        {
            var box = Chain(false, int.MaxValue);
            var mips = Chain(true);
            for (int tile = 0; tile < 2; tile++)
            {
                double full = Share(mips[0], 0, tile);
                Assert.That(full, Is.InRange(0.02, 0.6), $"tile {tile} is part covered");
                for (int level = 1; T >> level >= 2; level++)
                {
                    int texels = (T >> level) * (T >> level);
                    double got = Share(mips[level], level, tile), boxed = Share(box[level], level, tile);
                    TestContext.WriteLine($"tile {tile} level {level}: {full:F3} at level 0, box {boxed:F3}, kept {got:F3}");
                    // within 2%, or half a texel where a tile has too few texels to hold 2%
                    Assert.AreEqual(full, got, Math.Max(0.02, 0.5 / texels), $"tile {tile} level {level}");
                }
            }
            // the box alone loses the thin needles: the reason for the rescale
            Assert.That(Share(box[4], 4, 0), Is.LessThan(Share(box[0], 0, 0) * 0.7), "a box filter thins the sparse tile");
        }

        [Test]
        public void ThePlainRescaleJumpsByAWholeValue()
        {
            // a box of an opaque-or-clear cutout has five alphas at level 1, so the rescale takes or leaves a whole group
            var mips = Chain(false);
            double worst = 0;
            for (int tile = 0; tile < 2; tile++)
                for (int level = 1; level <= 3; level++)
                    worst = Math.Max(worst, Math.Abs(Share(mips[level], level, tile) - Share(mips[0], 0, tile)));
            Assert.That(worst, Is.GreaterThan(0.02));
        }

        [Test]
        public void MipSizesHalveAsUnitysChainOnAnOddImage()
        {
            var mips = CoverageMips.Build(new byte[12 * 20 * 4], 12, 20, CoverageMips.Grid(12, 20, 4), Cut, 2);
            var sizes = new List<int>();
            foreach (var m in mips) sizes.Add(m.Length / 4);
            CollectionAssert.AreEqual(new[] { 240, 60, 15, 2, 1 }, sizes, "12 x 20, 6 x 10, 3 x 5, 1 x 2, 1 x 1");
        }

        [Test]
        public void AnEmptyTileStaysEmptyAndAFullOneFull()
        {
            var img = new byte[W * H * 4];
            for (int y = 0; y < H; y++) for (int x = T; x < W; x++) img[(y * W + x) * 4 + 3] = 255;
            var mips = CoverageMips.Build(img, W, H, CoverageMips.Grid(W, H, T), Cut, 2, true);
            for (int level = 1; level < mips.Count; level++)
                foreach (byte v in AlphaOf(mips[level], W >> level, 0, T >> level)) Assert.AreEqual(0, v, $"empty tile, level {level}");
            for (int level = 1; T >> level >= 1; level++)
                foreach (byte v in AlphaOf(mips[level], W >> level, T >> level, T >> level))
                    Assert.AreEqual(255, v, $"an opaque tile stays opaque, level {level}");
        }

        static IEnumerable<byte> AlphaOf(byte[] mip, int w, int x0, int t)
        {
            for (int y = 0; y < t; y++) for (int x = x0; x < x0 + t; x++) yield return mip[(y * w + x) * 4 + 3];
        }

        [Test]
        public void KeepAlphaTakesTheAlphaAndLeavesTheColour()
        {
            var gpu = new List<byte[]> { new byte[] { 1, 2, 3, 4 }, new byte[] { 10, 20, 30, 40, 50, 60, 70, 80 } };
            var cover = new List<byte[]> { new byte[4], new byte[] { 0, 0, 0, 9, 0, 0, 0, 99 } };
            CoverageMips.KeepAlpha(gpu, cover, "test");
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, gpu[0], "level 0 is the bake's own");
            CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 9, 50, 60, 70, 99 }, gpu[1]);
        }

        [Test]
        public void KeepAlphaThrowsOnAChainOfAnotherShape()
        {
            var two = new List<byte[]> { new byte[8], new byte[4] };
            var e = Assert.Throws<InvalidOperationException>(() => CoverageMips.KeepAlpha(two, new List<byte[]> { new byte[8] }, "imp"));
            StringAssert.Contains("imp", e.Message);
            e = Assert.Throws<InvalidOperationException>(
                () => CoverageMips.KeepAlpha(two, new List<byte[]> { new byte[8], new byte[8] }, "imp"));
            StringAssert.Contains("mip 1", e.Message);
        }

        [Test]
        public void ALevel0OfTheWrongSizeThrows() =>
            Assert.Throws<ArgumentException>(() => CoverageMips.Build(new byte[10], 2, 2, CoverageMips.Grid(2, 2, 1), Cut, 2));
    }
}
