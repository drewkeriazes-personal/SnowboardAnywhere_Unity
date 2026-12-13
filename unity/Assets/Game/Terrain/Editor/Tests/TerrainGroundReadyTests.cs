using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>
    /// BUG-088 (TS Terrain.groundReady): the ground over a rect is real once every chunk the terrain wants there is built;
    /// before the first frame nothing is, and a rect outside every chunk holds nothing back (vail; skipped without the pack).
    /// </summary>
    public sealed class TerrainGroundReadyTests
    {
        TerrainLod terrain;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            terrain = new GameObject("terrain test").AddComponent<TerrainLod>();
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            terrain.Init();
        }

        [TearDown]
        public void Close() { if (terrain != null) Object.DestroyImmediate(terrain.gameObject); }

        [Test]
        public void TheGroundIsRealOnceTheChunksUnderItAreBuilt()
        {
            double x = -722.64, y = 510.17; // the vail start (pack meta.start)
            bool Here() => terrain.GroundReady(x - 50, y - 50, x + 50, y + 50);
            Assert.IsFalse(Here(), "before the first frame");
            var focus = WorldFrame.ToUnity(x, y, terrain.Tiles.GroundNow(x, y) + 1.7);
            terrain.Tick(focus);
            Assert.IsFalse(Here(), "the first frame: nothing built yet");
            Assert.IsTrue(terrain.GroundReady(1e7, 1e7, 1e7 + 100, 1e7 + 100), "no chunk is wanted far outside the pack");
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);
            Assert.IsTrue(Here(), "every wanted chunk round the start is built");
            Assert.IsTrue(terrain.GroundReady(x - 5000, y - 5000, x + 5000, y + 5000), "and so is the view round it");
        }
    }
}
