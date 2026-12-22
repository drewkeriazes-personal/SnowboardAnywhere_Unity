using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>Going to a park: the view's frame and deep zoom, and the keys that ask for it, on an 800 x 600 panel.</summary>
    public sealed class ParkFrameTests
    {
        const float W = 800, H = 600;
        /// <summary>a Vail-sized resort, 11.6 km across</summary>
        static readonly Box Big = new Box { MinX = -5800, MinY = -5850, MaxX = 5800, MaxY = 5850 };
        static readonly Box Small = new Box { MinX = 0, MinY = 0, MaxX = 1024, MaxY = 512 };

        static MapViewport Fresh(Box b)
        {
            var v = new MapViewport(MapGrid.Over(b));
            v.Reset(b);
            return v;
        }

        [Test]
        public void MaxZoomReachesTwoPixelsAMetre()
        {
            var big = Fresh(Big);
            Assert.Greater(big.MaxZoomFor(W, H), MapViewport.MaxZoom);
            big.ZoomAt(W / 2, H / 2, 1000, W, H);
            Assert.AreEqual(MapViewport.DeepPxPerMetre, big.PxPerMetre(W, H), 1e-9, "the wheel stops at 2 px a metre");
            var small = Fresh(Small);
            Assert.AreEqual(MapViewport.MaxZoom, small.MaxZoomFor(W, H), "a small resort keeps 8x");
        }

        [Test]
        public void FrameFitsTheBoxAndClamps()
        {
            var v = Fresh(Big);
            v.Frame(new Box { MinX = 80, MinY = -40, MaxX = 120, MaxY = 1460 }, W, H);
            Assert.AreEqual((100.0, 710.0), (v.CenterX, v.CenterY));
            Assert.AreEqual(H * 0.9 / 1500, v.PxPerMetre(W, H), 1e-9, "1500 m tall fills 90% of 600 px");
            v.Frame(new Box { MinX = 5, MinY = 5, MaxX = 5, MaxY = 5 }, W, H);
            Assert.AreEqual(v.MaxZoomFor(W, H), v.Zoom, "a point frames at the deepest zoom");
            v.Frame(new Box { MinX = -40000, MinY = -40000, MaxX = 40000, MaxY = 40000 }, W, H);
            Assert.AreEqual(MapViewport.MinZoom, v.Zoom);
        }

        [Test]
        public void FrameNearTheEdgeStaysPut()
        {
            var v = Fresh(Small);
            v.Frame(new Box { MinX = 1100, MinY = 400, MaxX = 1200, MaxY = 600 }, W, H);
            Assert.LessOrEqual(v.CenterX, 1024, "kept on the image");
            Assert.LessOrEqual(v.CenterY, 512);
            double cx = v.CenterX, cy = v.CenterY;
            v.PadMove(0, 0, 0.1f, W, H);
            Assert.AreEqual((cx, cy), (v.CenterX, v.CenterY), "the next pad frame does not move it");
        }

        [Test]
        public void PAndR1StepParks()
        {
            var c = new FlatMapControls(Fresh(Small), Small);
            Assert.AreEqual(1, c.Frame(Inputs.Keys(DeviceKey.P), 0.1f, W, H).ParkStep);
            var back = Inputs.Keys(DeviceKey.P);
            back.Devices.SetKey(DeviceKey.Shift, true, false);
            Assert.AreEqual(-1, c.Frame(back, 0.1f, W, H).ParkStep, "Shift P goes back");
            Assert.AreEqual(1, c.Frame(Inputs.Pad(PAD.RB), 0.1f, W, H).ParkStep);
            Assert.AreEqual(-1, c.Frame(Inputs.Pad(PAD.LB), 0.1f, W, H).ParkStep);
            Assert.AreEqual(0, c.Frame(Inputs.Held(DeviceKey.P), 0.1f, W, H).ParkStep, "held, not pressed");
            Assert.AreEqual(0, c.Frame(Inputs.Keys(DeviceKey.Equals), 0.1f, W, H).ParkStep);
        }
    }
}
