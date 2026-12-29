using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>The close trees' two draw orders (CloseOrder): the same triangles, the parts by the camera's side first</summary>
    public class CloseOrderTests
    {
        static readonly double[] Half = Enumerable.Repeat(0.5, 12).ToArray();
        static readonly KitMesh Spruce =
            TreeShapes.CloseUp(PackContract.Load(TestContext.CurrentContext.TestDirectory).Species, Half, Half)[0][0];

        static IEnumerable<(int, int, int)> Triangles(int[] idx) =>
            Enumerable.Range(0, idx.Length / 3).Select(t => (idx[t * 3], idx[t * 3 + 1], idx[t * 3 + 2]));

        [Test]
        public void EveryTriangleIsDrawnOnceTheSameWayRound()
        {
            foreach (bool front in new[] { false, true })
                Assert.That(Triangles(CloseOrder.Of(Spruce, front)).OrderBy(t => t), Is.EqualTo(Triangles(Spruce.Idx).OrderBy(t => t)));
        }

        [Test]
        public void ThePartsOnTheCamerasSideComeFirst()
        {
            double[] Means(bool front)
            {
                int[] idx = CloseOrder.Of(Spruce, front);
                return Enumerable.Range(0, 10).Select(k => idx.Skip(k * idx.Length / 10).Take(idx.Length / 10)
                    .Average(i => (double)Spruce.Pos[i * 3 + 2])).ToArray();
            }
            Assert.That(Means(true), Is.Ordered.Descending, "+z first");
            Assert.That(Means(false), Is.Ordered.Ascending, "-z first");
        }

        /// <summary>two quads side by side at one depth, their triangles built turn about, and one nearer</summary>
        [Test]
        public void APartStaysWhole()
        {
            double[] z = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1 };
            var m = new KitMesh { Pos = z.SelectMany((d, i) => new[] { i, 0f, (float)d }).ToArray(),
                Idx = new[] { 0, 1, 2, 4, 5, 6, 1, 2, 3, 5, 6, 7, 8, 9, 10 } };
            Assert.That(CloseOrder.Of(m, front: true), Is.EqualTo(new[] { 8, 9, 10, 0, 1, 2, 1, 2, 3, 4, 5, 6, 5, 6, 7 }));
        }
    }
}
