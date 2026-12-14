using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The 2D map's view over a 1024 x 512 m resort (1 m a pixel) on an 800 x 600 panel.</summary>
    public sealed class ViewportTests
    {
        const float W = 800, H = 600;
        static readonly Box Bounds = new Box { MinX = 0, MinY = 0, MaxX = 1024, MaxY = 512 };

        static MapViewport Fresh()
        {
            var v = new MapViewport(MapGrid.Over(Bounds));
            v.Reset(Bounds);
            return v;
        }

        /// <summary>the screen point as the view hands it to UI Toolkit</summary>
        static (float x, float y) Screen(MapViewport v, double x, double y)
        {
            var (sx, sy) = v.ToScreen(x, y, W, H);
            return ((float)sx, (float)sy);
        }

        [Test]
        public void FitsThePanelWithAMargin()
        {
            var v = Fresh();
            Assert.AreEqual((512.0, 256.0), (v.CenterX, v.CenterY), "reset to the middle");
            var (ox, oy, s) = v.View(W, H);
            Assert.AreEqual(800f / 1024 * 0.96, s, 1e-12, "the narrow way fits, less 4%");
            Assert.AreEqual(W / 2 - 512 * s, ox, 1e-9);
            Assert.AreEqual(H / 2 - 256 * s, oy, 1e-9);
        }

        [Test]
        public void ToPackUndoesToScreen()
        {
            var v = Fresh();
            v.Zoom = 2.5; v.CenterX = 300; v.CenterY = 200;
            foreach (var (x, y) in new[] { (300.0, 200.0), (250.25, 180.5), (10.0, 500.0) })
            {
                var (sx, sy) = Screen(v, x, y);
                var p = v.ToPack(sx, sy, W, H);
                Assert.NotNull(p, $"{x}, {y}");
                Assert.AreEqual(x, p[0], 1e-3); Assert.AreEqual(y, p[1], 1e-3);
            }
        }

        [Test]
        public void ToPackOffTheImageIsNull()
        {
            var v = Fresh();
            var (ox, oy, s) = v.View(W, H);
            Assert.IsNull(v.ToPack((float)ox - 1, H / 2, W, H), "left of the image");
            Assert.IsNull(v.ToPack((float)(ox + 1024 * s), H / 2, W, H), "the right edge is off (>=)");
            Assert.IsNotNull(v.ToPack((float)(ox + 1024 * s) - 0.5f, H / 2, W, H), "just inside");
            Assert.IsNull(v.ToPack(W / 2, (float)(oy + 512 * s), W, H), "the bottom edge");
        }

        [Test]
        public void ZoomAtKeepsThePointUnderTheCursor()
        {
            var v = Fresh();
            float ax = 200, ay = 150;
            var before = v.ToPack(ax, ay, W, H);
            v.ZoomAt(ax, ay, 2, W, H);
            Assert.AreEqual(2, v.Zoom);
            var after = v.ToPack(ax, ay, W, H);
            Assert.AreEqual(before[0], after[0], 1e-9); Assert.AreEqual(before[1], after[1], 1e-9);
        }

        [Test]
        public void ZoomClampsHalfToEight()
        {
            var v = Fresh();
            v.ZoomAt(W / 2, H / 2, 100, W, H);
            Assert.AreEqual(MapViewport.MaxZoom, v.Zoom);
            v.ZoomAt(W / 2, H / 2, 1e-6, W, H);
            Assert.AreEqual(MapViewport.MinZoom, v.Zoom);
        }

        [Test]
        public void DragMovesTheMapWithThePointer()
        {
            var v = Fresh();
            double s = v.View(W, H).s;
            v.Drag(512, 256, 100, -50, W, H);
            Assert.AreEqual(512 - 100 / s, v.CenterX, 1e-9, "dragged right: the centre moves west");
            Assert.AreEqual(256 - 50 / s, v.CenterY, 1e-9, "dragged up: the centre moves south");
        }

        [Test]
        public void PadMoveKeepsTheCrosshairOnTheMap()
        {
            var v = Fresh();
            v.PadMove(1, 1, 100, W, H);
            Assert.AreEqual(1023.5, v.CenterX, 1e-9, "east as far as the last column's middle");
            Assert.AreEqual(0.5, v.CenterY, 1e-9, "stick down: south as far as the last row's middle");
            v.PadMove(-1, -1, 100, W, H);
            Assert.AreEqual((0.0, 512.0), (v.CenterX, v.CenterY), "and back to the north-west corner");
            v.Reset(Bounds);
            double s = v.View(W, H).s;
            v.PadMove(0.5f, 0, 0.1f, W, H);
            Assert.AreEqual(512 + 0.5f * (700 * 0.1f) / s, v.CenterX, 1e-9, "700 screen px a second");
        }
    }
}
