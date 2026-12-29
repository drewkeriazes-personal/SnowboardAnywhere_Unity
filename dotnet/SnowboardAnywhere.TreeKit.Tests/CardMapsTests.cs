using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The card atlas's detail map (CardMaps: the tangent normal from the grey, the translucency) and the baked kit's file
    /// (KitFile), both made by the Editor's kit bake.
    /// </summary>
    public class CardMapsTests
    {
        const int A = TreeAtlas.Size;

        /// <summary>an atlas of one opaque grey, with grey(cell or swatch region, x, y) where it is given</summary>
        static byte[] Atlas(Func<TreeAtlas.Region, int, int, (int grey, int alpha)> texel)
        {
            var b = new byte[A * A * 4];
            foreach (var r in TreeAtlas.Layout())
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        var (g, a) = texel(r, x, y);
                        int i = ((r.Y0 + y) * A + r.X0 + x) * 4;
                        b[i] = b[i + 1] = b[i + 2] = (byte)g; b[i + 3] = (byte)a;
                    }
            return b;
        }

        static byte[] At(byte[] img, TreeAtlas.Region r, int x, int y)
        {
            int i = ((r.Y0 + y) * A + r.X0 + x) * 4;
            return new[] { img[i], img[i + 1], img[i + 2], img[i + 3] };
        }

        static TreeAtlas.Region Cell(int c) => new List<TreeAtlas.Region>(TreeAtlas.Layout()).Find(r => !r.Bark && r.Cell == c);
        static TreeAtlas.Region Bark(int i) => new List<TreeAtlas.Region>(TreeAtlas.Layout()).Find(r => r.Bark && r.Cell == i);

        [Test]
        public void TheLayoutTilesTheWholeAtlasOnce()
        {
            var seen = new int[A * A];
            foreach (var r in TreeAtlas.Layout())
                for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++) seen[(r.Y0 + y) * A + r.X0 + x]++;
            Assert.That(seen, Is.All.EqualTo(1));
            // cell 0 is the canvas's top left, so v = 1 (the top rows)
            Assert.AreEqual(A - 256, Cell(0).Y0);
            Assert.AreEqual(0, Bark(0).Y0);
        }

        [Test]
        public void FlatGreyIsAFlatNormal()
        {
            var d = CardMaps.Build(Atlas((r, x, y) => (200, 255)));
            var t = At(d, Cell(0), 100, 100);
            Assert.AreEqual(128, t[0]); Assert.AreEqual(128, t[1]); Assert.AreEqual(255, t[3]);
        }

        [Test]
        public void TheNormalLeansAwayFromRisingGrey()
        {
            // grey rising with x (along u) in a spray cell, and with y (along v) on a bark swatch
            var d = CardMaps.Build(Atlas((r, x, y) => (r.Bark ? 30 + y % 32 * 6 : 30 + x % 32 * 6, 255)));
            var c = At(d, Cell(2), 60, 60);
            Assert.Less(c[0], 124, "x");
            Assert.AreEqual(128, c[1], 1, "y");
            var b = At(d, Bark(3), 40, 60);
            Assert.Less(b[1], 124, "bark y");
            Assert.AreEqual(128, b[0], 1, "bark x");
        }

        [Test]
        public void BarkWrapsRoundTheTrunk()
        {
            // a swatch's right column is next to its left one round the trunk: a dark right column tilts the left edge
            var d = CardMaps.Build(Atlas((r, x, y) => (r.Bark && x == r.W - 1 ? 60 : 200, 255)));
            Assert.Less(At(d, Bark(1), 0, 50)[0], 124, "bark wraps");
            Assert.AreEqual(128, At(d, Cell(1), 0, 50)[0], "a cell clamps at its edge");
        }

        [Test]
        public void NeedlesLetLightThroughAndWoodDoesNot()
        {
            // a thin needle line across each cell, stems darker, the rest transparent
            var d = CardMaps.Build(Atlas((r, x, y) => r.Bark ? (150, 255) : y == 100 ? (220, 255) : y == 140 ? (100, 255) : (180, 0)));
            Assert.Greater(At(d, Cell(0), 50, 100)[2], 200, "a lone needle lets most through");
            Assert.AreEqual(0, At(d, Cell(0), 50, 140)[2], "a stem lets none through");
            Assert.AreEqual(0, At(d, Cell(TreeSpecies.AspenA), 50, 100)[2], "bare twigs let none through");
            Assert.AreEqual(0, At(d, Bark(2), 50, 100)[2], "bark lets none through");
            var hole = At(d, Cell(0), 50, 20);
            Assert.AreEqual(128, hole[0]); Assert.AreEqual(128, hole[1]);
            Assert.AreEqual((At(d, Cell(0), 50, 100)[2] + 0) / 2.0, hole[2], 1.5, "a hole carries the cell's mean");
        }

        [Test]
        public void TheNeedleMassIsThickerThanALoneNeedle()
        {
            var d = CardMaps.Build(Atlas((r, x, y) => r.Bark ? (150, 255) : y == 100 || (y > 150 && y < 200) ? (220, 255) : (180, 0)));
            Assert.Less(At(d, Cell(1), 50, 175)[2], At(d, Cell(1), 50, 100)[2]);
        }

        [Test]
        public void TheRealAtlasMapsTheSameEveryTime()
        {
            var a = TreeAtlas.Build().Mips[0];
            var d1 = CardMaps.Build(a);
            CollectionAssert.AreEqual(d1, CardMaps.Build(a));
            double mean = CardMaps.MeanThrough(a, d1);
            Assert.That(mean, Is.InRange(0.3, 1.0));
            var mips = CardMaps.Mips(d1);
            Assert.AreEqual(11, mips.Count);
            Assert.AreEqual(4, mips[10].Length);
        }

        [Test]
        public void AWrongSizedAtlasThrows() => Assert.Throws<ArgumentException>(() => CardMaps.Build(new byte[16]));

        static KitFile Small()
        {
            KitMesh M(float k) => new KitMesh
            {
                Pos = new[] { k, 0, 0, 0, 1, 0, 0, 0, 1 }, Nor = new float[9], Uv = new float[6], Col = new float[9], Hold = new float[3],
                Core = new float[12], Root = new float[3], Idx = new[] { 0, 1, 2 }, CastCount = 3,
            };
            KitFile.Image I(bool srgb) =>
                new KitFile.Image { Width = 2, Height = 2, Srgb = srgb, Mips = { new byte[16], new byte[] { 1, 2, 3, 4 } } };
            return new KitFile
            {
                Atlas = I(true), Detail = I(false), ImpAlbedo = I(true), ImpNormal = I(false), ImpSnow = I(false),
                Lod0 = new[] { M(1) }, Lod0Mid = new[] { M(2) }, Lod1 = new[] { M(3) }, Shrubs = new[] { M(4), null },
                Close = new[] { null, M(5) },
                HalfW = new[] { 1.5 }, CrownRatio = new[] { 0.25 },
            };
        }

        [Test]
        public void TheKitFileReadsBackWhatWasWritten()
        {
            var bytes = Small().Write();
            CollectionAssert.AreEqual(bytes, Small().Write(), "the same kit writes the same bytes");
            var k = KitFile.Read(bytes);
            Assert.IsTrue(k.Atlas.Srgb); Assert.IsFalse(k.Detail.Srgb);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, k.ImpSnow.Mips[1]);
            Assert.AreEqual(3f, k.Lod1[0].Pos[0]);
            Assert.AreEqual(3, k.Lod0Mid[0].CastCount);
            Assert.IsNull(k.Shrubs[1]);
            Assert.IsNull(k.Close[0], "a species with no close tree");
            Assert.AreEqual(5f, k.Close[1].Pos[0]);
            Assert.AreEqual(1.5, k.HalfW[0]); Assert.AreEqual(0.25, k.CrownRatio[0]);
        }

        [Test]
        public void ACutOrForeignFileThrows()
        {
            var bytes = Small().Write();
            Assert.Throws<InvalidDataException>(() => KitFile.Read(bytes[..(bytes.Length / 2)]), "cut short");
            Assert.Throws<InvalidDataException>(() => KitFile.Read(new byte[] { 1, 2, 3 }), "too short for a header");
            var other = (byte[])bytes.Clone(); other[0] ^= 1;
            Assert.Throws<InvalidDataException>(() => KitFile.Read(other), "not a kit");
            var later = (byte[])bytes.Clone(); later[4] = 9;
            Assert.Throws<InvalidDataException>(() => KitFile.Read(later), "another version");
        }
    }
}
