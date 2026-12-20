using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// When built chunks are built again: a new mogul season rebuilds the bump chunks once each, and the cover levels
    /// coming in rebuild the chunks without the mask that were built before them, never when the pack has no cover.
    /// On synth (packs/synth; ignored without it).
    /// </summary>
    public sealed class RebuildTests
    {
        /// <summary>
        /// A rebuild batch longer than a frame's uploads (StillCapture's second view): a chunk waiting to upload is not
        /// built again. Settle waits for each batch, so a second build always shows as a second upload.
        /// </summary>
        [Test]
        public void ANewSeasonRebuildsTheBumpChunksOnce()
        {
            var host = new TestHost();
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, log);
            try
            {
                Assert.IsTrue(t.Moguls.Any, "synth has moguls");
                t.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
                t.MaxUploads = 1;
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY;
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                host.Uploads.Clear();
                t.SetMoguls(0.5, TerrainMoguls.SeasonCreep(2, 2026));
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                Assert.Greater(host.Uploads.Count, t.MaxUploads, "a rebuild batch longer than a frame's uploads");
                foreach (var kv in host.Uploads)
                {
                    Assert.AreEqual(1, kv.Value, $"uploads of chunk {kv.Key.Level}/{kv.Key.X}/{kv.Key.Y}");
                    Assert.LessOrEqual(kv.Key.Res, Sim.DemGround.MOGUL_MAX_RES, "only the bump chunks");
                }
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
        }

        /// <summary>
        /// ChunkRebuilt names the chunks that stayed drawn through a build (what a drape follows): none on the first
        /// builds, and after a new season each rebuilt bump chunk once, on the frame it uploads
        /// </summary>
        [Test]
        public void ChunkRebuiltFiresOnlyForChunksRebuiltInPlace()
        {
            var host = new TestHost();
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, log);
            var rebuilt = new System.Collections.Generic.List<TerrainChunk>();
            t.ChunkRebuilt += c => { Assert.IsTrue(host.On.Contains(c), "a rebuilt chunk is drawn"); rebuilt.Add(c); };
            try
            {
                t.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY;
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                Assert.IsEmpty(rebuilt, "first builds are not rebuilt in place");
                var shown = t.Shown.ToHashSet();
                host.Uploads.Clear();
                t.SetMoguls(0.5, TerrainMoguls.SeasonCreep(2, 2026));
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                Assert.IsNotEmpty(rebuilt, "the season rebuilt chunks");
                CollectionAssert.AreEquivalent(host.Uploads.Keys, rebuilt, "each uploaded chunk once");
                CollectionAssert.AreEquivalent(shown, t.Shown, "the drawn cut did not change");
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
        }

        [Test]
        public void TheCoverArrivingRebuildsTheChunksWithoutTheMask()
        {
            var host = new TestHost { CoverReady = false };
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, log);
            try
            {
                Assert.IsNotNull(t.Pack.Cover, "synth has cover levels");
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY, z = t.Tiles.GroundNow(x, y) + 1.7;
                Terrains.Idle(t, x, y, z);
                Assert.IsFalse(t.Settled, "the mogul chunks without the mask wait for the cover");
                var before = host.Uploads.Keys.ToList();
                Assert.IsTrue(before.Any(c => c.Res > 8), "chunks without the mask built before the cover");
                host.CoverReady = true;
                t.CoverArrived();
                Terrains.Settle(t, x, y, 1.7);
                foreach (var c in before)
                    Assert.AreEqual(c.Res > 8 ? 2 : 1, host.Uploads[c], $"uploads of the {c.Res} m chunk {c.Level}/{c.X}/{c.Y}");
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
        }

        [Test]
        public void WithoutCoverNothingWaitsOrRebuilds()
        {
            string dir = NoCoverCopy(Terrains.PackDir("synth"));
            var host = new TestHost { CoverReady = false };
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(dir, host, log);
            try
            {
                Assert.IsNull(t.Pack.Cover);
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY, z = t.Tiles.GroundNow(x, y) + 1.7;
                Terrains.Idle(t, x, y, z); // the host's look is not ready yet (its ao still decoding)
                host.CoverReady = true;
                t.CoverArrived();
                Terrains.Settle(t, x, y, 1.7);
                Assert.IsTrue(host.Uploads.Values.All(n => n == 1), "no chunk built twice: with no cover there is nothing to wait for");
            }
            finally
            {
                t.Close();
                Directory.Delete(dir, true);
            }
            Assert.IsEmpty(host.Failures);
        }

        /// <summary>the pack copied to a temp folder without its cover levels</summary>
        static string NoCoverCopy(string src)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-nocover-" + Guid.NewGuid().ToString("N"));
            foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(src, f);
                if (rel.StartsWith("cover" + Path.DirectorySeparatorChar)) continue;
                string to = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(f, to);
            }
            string meta = Path.Combine(dir, "meta.json");
            var json = JsonNode.Parse(File.ReadAllText(meta)).AsObject();
            Assert.IsTrue(json.Remove("cover"), "meta.json names the cover levels");
            File.WriteAllText(meta, json.ToJsonString());
            return dir;
        }
    }
}
