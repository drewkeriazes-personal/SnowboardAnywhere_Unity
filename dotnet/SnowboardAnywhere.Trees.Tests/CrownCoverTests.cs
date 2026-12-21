using System;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary><see cref="CrownCover.Around"/> on a hand-made cell: what counts, the sum and the inputs it refuses</summary>
    public class CrownCoverTests
    {
        /// <summary>trees at (x, y) with these drawn crown radii</summary>
        static TreeCell Cell(params (float x, float y, float crown)[] trees)
        {
            var records = new float[trees.Length * PackReader.RecordFloats];
            var crown = new float[trees.Length];
            for (int i = 0; i < trees.Length; i++)
            {
                records[i * PackReader.RecordFloats] = trees[i].x;
                records[i * PackReader.RecordFloats + 1] = trees[i].y;
                crown[i] = trees[i].crown;
            }
            return new TreeCell { Records = records, Crown = crown };
        }

        [Test]
        public void TreesWithTheirTrunkInTheDiscCount()
        {
            // inside, on the edge (counted, as TS's <=), and just past it
            var c = Cell((0, 0, 2), (10, 0, 3), (10.01f, 0, 50));
            double want = (Math.PI * 4 + Math.PI * 9) / (Math.PI * 100);
            Assert.That(CrownCover.Around(new[] { c }, 0, 0, 10), Is.EqualTo(want).Within(1e-12));
        }

        [Test]
        public void EveryCellAddsUpAndOverlapsCountTwice()
        {
            var a = Cell((1, 1, 2));
            var b = Cell((1, 1, 2), (-1, -1, 1));
            Assert.That(CrownCover.Around(new[] { a, b }, 0, 0, 5), Is.EqualTo((4 + 4 + 1) / 25.0).Within(1e-12));
        }

        [Test]
        public void NoTreesIsNoCover() => Assert.That(CrownCover.Around(new TreeCell[0], 0, 0, 250), Is.EqualTo(0));

        [Test]
        public void ABadRadiusOrPointThrowsRatherThanReadingZero()
        {
            var cells = new[] { Cell((0, 0, 2)) };
            Assert.Throws<ArgumentOutOfRangeException>(() => CrownCover.Around(cells, 0, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => CrownCover.Around(cells, 0, 0, double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => CrownCover.Around(cells, 0, 0, double.PositiveInfinity));
            Assert.Throws<ArgumentException>(() => CrownCover.Around(cells, double.NaN, 0, 10));
            Assert.Throws<ArgumentException>(() => CrownCover.Around(cells, 0, double.NegativeInfinity, 10));
            Assert.Throws<ArgumentNullException>(() => CrownCover.Around(null, 0, 0, 10));
        }
    }
}
