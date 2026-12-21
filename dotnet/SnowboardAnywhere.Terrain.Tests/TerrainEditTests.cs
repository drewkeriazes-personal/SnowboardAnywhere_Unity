using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The park's built shapes in the terrain: SetEdits rebuilds only the chunks under them, the drawn snow and the ridden
    /// ground both rise by the edit, and taking the edits away puts the snow back. On synth (packs/synth; ignored without it).
    /// </summary>
    public sealed class TerrainEditTests
    {
        /// <summary>a flat-topped block of snow `h` m high over a box, no slope (so the drawn heights move by exactly h)</summary>
        sealed class Block : ITerrainEdit
        {
            readonly double _h;
            public Block(double x0, double y0, double x1, double y1, double h) { MinX = x0; MinY = y0; MaxX = x1; MaxY = y1; _h = h; }
            public double MinX { get; }
            public double MinY { get; }
            public double MaxX { get; }
            public double MaxY { get; }
            public double Offset(double x, double y, out double gx, out double gy) { gx = 0; gy = 0; return _h; }
        }

        [Test]
        public void EditsRebuildTheChunksUnderThemIntoTheDrawnAndRiddenSnow()
        {
            var host = new TestHost();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, new ConcurrentQueue<string>());
            try
            {
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY, away = x + 120;
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                double drawn = t.SurfaceHeight(x, y), ridden = t.Moguls.Ground.groundHeight(x, y), now = t.GroundNow(x, y);
                double other = t.SurfaceHeight(away, y);
                host.Uploads.Clear();
                var edits = new TerrainEdits();
                edits.Add(new Block(x - 20, y - 20, x + 20, y + 20, 3));
                t.SetEdits(edits);
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                Assert.IsNotEmpty(host.Uploads, "the chunks under the edit were rebuilt");
                foreach (var c in host.Uploads.Keys)
                    Assert.IsTrue(c.MinX < x + 20 && c.MinX + c.Size > x - 20 && c.MinY < y + 20 && c.MinY + c.Size > y - 20,
                        $"only chunks under the edit: {c.Level}/{c.X}/{c.Y}");
                Assert.AreEqual(drawn + 3, t.SurfaceHeight(x, y), 0.01, "the drawn snow");
                Assert.AreEqual(ridden + 3, t.Moguls.Ground.groundHeight(x, y), 1e-9, "the ridden ground");
                Assert.AreEqual(now + 3, t.GroundNow(x, y), 1e-9, "the ground a camera is placed on");
                Assert.AreEqual(other, t.SurfaceHeight(away, y), 1e-9, "the snow away from the edit");

                t.SetEdits(null);
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                Assert.AreEqual(drawn, t.SurfaceHeight(x, y), 0.01, "the snow back as it was");
                Assert.AreEqual(ridden, t.Moguls.Ground.groundHeight(x, y), 1e-9);
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
        }

        [Test]
        public void EditsCannotChangeUnderABuild()
        {
            var host = new TestHost();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, new ConcurrentQueue<string>());
            try
            {
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY;
                for (int i = 0; i < 1000 && !t.Busy; i++) t.Tick(x, y, t.Tiles.GroundNow(x, y) + 1.7);
                Assume.That(t.Busy, "a build batch started");
                Assert.Throws<System.InvalidOperationException>(() => t.SetEdits(new TerrainEdits()));
                Assert.IsNull(t.Edits, "the refused set was not taken");
            }
            finally { t.Close(); }
        }
    }
}
