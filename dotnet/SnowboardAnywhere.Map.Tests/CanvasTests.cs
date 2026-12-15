using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The base image's grid and rasteriser on 8 x 8 buffers: pack metres equal pixels, y flipped (row 0 north).</summary>
    public sealed class CanvasTests
    {
        static readonly Rgba White = new Rgba(255, 255, 255, 255), Black = new Rgba(0, 0, 0, 255);

        static MapCanvas Blank()
        {
            var c = new MapCanvas(new MapGrid(8, 8, 1, 0, 8));
            c.Clear(White);
            return c;
        }

        /// <summary>pack points from pixel points</summary>
        static double[][] Px(params (double x, double y)[] p) => p.Select(q => new[] { q.x, 8 - q.y, 0 }).ToArray();

        static bool Untouched(MapCanvas c) => c.Pixels.All(b => b == 255);

        [Test]
        public void GridIsLongSide1024NorthUp()
        {
            var g = MapGrid.Over(new Box { MinX = -500, MinY = 0, MaxX = 1500, MaxY = 1000 });
            Assert.AreEqual((1024, 512), (g.Width, g.Height));
            Assert.AreEqual(2000.0 / 1024, g.Scale);
            Assert.AreEqual((0.0, 0.0), g.ToPixel(-500, 1000), "the north-west corner is pixel 0, 0");
            Assert.AreEqual((1024.0, 512.0), g.ToPixel(1500, 0));
        }

        [Test]
        public void TooFewPointsDrawNothing()
        {
            var c = Blank();
            c.Stroke(Px((1, 1)), 2, Black);
            c.Stroke(null, 2, Black);
            c.Fill(Px((1, 1), (6, 1)), Black);
            c.Fill(null, Black);
            Assert.True(Untouched(c), "a stroke needs two points and a fill three");
        }

        [Test]
        public void AStrokeCoversItsWidthAndNoMore()
        {
            var c = Blank();
            c.Stroke(Px((0, 4), (8, 4)), 2, Black);
            for (int x = 0; x < 8; x++)
            {
                Assert.AreEqual(White, c[x, 2], $"row 2 at {x}: 1.5 px from the line");
                Assert.AreEqual(Black, c[x, 3], $"row 3 at {x}: 0.5 px, fully covered");
                Assert.AreEqual(Black, c[x, 4], $"row 4 at {x}");
                Assert.AreEqual(White, c[x, 5], $"row 5 at {x}");
            }
        }

        [Test]
        public void AZeroLengthSegmentDrawsARoundCap()
        {
            var c = Blank();
            c.Stroke(Px((4, 4), (4, 4)), 2, Black);
            Assert.AreNotEqual(White, c[4, 4], "the cap round the point");
            Assert.AreNotEqual(White, c[3, 3]);
            Assert.AreEqual(White, c[0, 0]);
            Assert.AreEqual(White, c[7, 7]);
        }

        [Test]
        public void APathBlendsOnceWhereItsSegmentsOverlap()
        {
            var half = Rgba.Hex(0x000000, 0.5f);
            var once = Blank(); once.Stroke(Px((0, 4), (8, 4)), 2, half);
            var back = Blank(); back.Stroke(Px((0, 4), (8, 4), (0, 4)), 2, half);
            var twice = Blank(); twice.Stroke(Px((0, 4), (8, 4)), 2, half); twice.Stroke(Px((8, 4), (0, 4)), 2, half);
            CollectionAssert.AreEqual(once.Pixels, back.Pixels, "there and back again in one path: one coat");
            Assert.Less(twice[4, 3].R, once[4, 3].R, "two paths: two coats");
        }

        [Test]
        public void AlphaBlendsAndTruncates()
        {
            var c = new MapCanvas(new MapGrid(2, 2, 1, 0, 2));
            c.Clear(new Rgba(0, 0, 0, 255));
            var all = new[] { new[] { -1.0, -1, 0 }, new[] { 3.0, -1, 0 }, new[] { 3.0, 3, 0 }, new[] { -1.0, 3, 0 } };
            c.Fill(all, new Rgba(3, 3, 3, 128));
            // 3 * 128 / 255 = 1.506: truncated to 1, where rounding would give 2
            Assert.AreEqual(new Rgba(1, 1, 1, 255), c[0, 0]);
        }

        [Test]
        public void AFillSamplesPixelCentres()
        {
            var c = Blank();
            c.Fill(Px((1, 1), (7, 1), (7, 7), (1, 7)), Black);
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    bool inside = x >= 1 && x <= 6 && y >= 1 && y <= 6;
                    Assert.AreEqual(inside ? Black : White, c[x, y], $"pixel {x}, {y}");
                }
        }

        [Test]
        public void ShapesPastTheEdgeClip()
        {
            var c = Blank();
            c.Disc(0, 0, 3, Black);
            c.Stroke(Px((-20, -20), (-10, -10)), 2, Black);
            c.Fill(Px((-5, 2), (20, 2), (20, 3), (-5, 3)), Black);
            Assert.AreEqual(Black, c[0, 0], "the disc's quarter on the canvas");
            Assert.AreEqual(Black, c[7, 2], "the fill runs to the right edge");
            Assert.AreEqual(White, c[7, 7]);
        }
    }
}
