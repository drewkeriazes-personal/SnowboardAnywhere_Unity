using System;
using System.Collections.Concurrent;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// TS Terrain.groundReady: the ground over a rect is real once every chunk the terrain wants there is built; before
    /// the first frame nothing is, and a rect outside every chunk holds nothing back. At each pack's start (packs/synth,
    /// SBA_PACKS for vail; a missing pack is ignored).
    /// </summary>
    public sealed class GroundReadyTests
    {
        [TestCase("synth")]
        [TestCase("vail")]
        public void TheGroundIsRealOnceTheChunksUnderItAreBuilt(string slug)
        {
            var host = new TestHost();
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir(slug), host, log);
            try
            {
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY;
                bool Here() => t.GroundReady(x - 50, y - 50, x + 50, y + 50);
                Assert.IsFalse(Here(), "before the first frame");
                double z = t.Tiles.GroundNow(x, y) + 1.7;
                t.Tick(x, y, z);
                Assert.IsFalse(Here(), "the first frame: nothing built yet");
                Assert.IsTrue(t.GroundReady(1e7, 1e7, 1e7 + 100, 1e7 + 100), "no chunk is wanted far outside the pack");
                var t0 = DateTime.UtcNow;
                do
                {
                    t.Tick(x, y, z);
                    if (t.Busy || t.Tiles.Pending > 0) Thread.Sleep(1);
                    Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
                } while (!t.Settled);
                Assert.IsTrue(Here(), "every wanted chunk round the start is built");
                Assert.IsTrue(t.GroundReady(x - 5000, y - 5000, x + 5000, y + 5000), "and so is the view round it");
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
            Assert.IsEmpty(log);
        }
    }
}
