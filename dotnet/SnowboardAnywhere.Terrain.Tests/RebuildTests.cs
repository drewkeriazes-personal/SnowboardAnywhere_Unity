using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;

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

        /// <summary>
        /// the ground drawn under the rider while its chunk is built again is the ground still on screen: the worker's new
        /// heights show only once they are uploaded
        /// </summary>
        [Test]
        public void TheDrawnGroundHoldsUntilARebuildIsUploaded()
        {
            var host = new TestHost();
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, log);
            try
            {
                t.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
                const double x = 298, y = 0; // on the Fall Line's moguls: the pack's start has none
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                var at = Enumerable.Range(0, 41 * 41).Select(i => (x: x + i % 41 * 4 - 80, y: y + i / 41 * 4 - 80)).ToList();
                List<double> Drawn() => at.Select(p => t.SurfaceHeight(p.x, p.y)).ToList();
                for (int again = 0; again < 2; again++)
                {
                    var before = Drawn();
                    t.SetMoguls(again == 0 ? 0.2 : 1, TerrainMoguls.SeasonCreep(2, 2026));
                    var t0 = DateTime.UtcNow;
                    for (double z = t.Tiles.GroundNow(x, y) + 1.7; !t.Busy; t.Tick(x, y, z))
                        Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 60, "the season builds");
                    t.Finish();
                    CollectionAssert.AreEqual(before, Drawn(), "built, not uploaded");
                    Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                    CollectionAssert.AreNotEqual(before, Drawn(), "uploaded");
                }
            }
            finally { t.Close(); }
            Assert.IsEmpty(host.Failures);
        }

        /// <summary>
        /// A rebuild that throws (a corrupt height tile: one sample where the set wants a tile) drops the chunk, and once
        /// it is no longer wanted it is released like any other. The good tiles go back before the failures upload, since
        /// the stitch reads heights on the main thread.
        /// </summary>
        [Test]
        public void AFailedRebuildIsReleasedOnceUnused()
        {
            var host = new TestHost();
            var log = new ConcurrentQueue<string>();
            var t = Terrains.Open(Terrains.PackDir("synth"), host, log);
            try
            {
                t.SetMoguls(1, TerrainMoguls.SeasonCreep(2, 2026));
                double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY, z = t.Tiles.GroundNow(x, y) + 1.7;
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                var bumps = t.Shown.Where(c => c.Res <= Sim.DemGround.MOGUL_MAX_RES).ToList();
                Assert.IsNotEmpty(bumps, "bump chunks drawn");

                var corrupt = new List<(HeightSet set, int tx, int ty)>();
                foreach (var s in t.Pack.Sets)
                    for (int ty = 0; ty < s.Meta.TilesY; ty++)
                        for (int tx = 0; tx < s.Meta.TilesX; tx++)
                            if (s.IsLoaded(tx, ty)) { corrupt.Add((s, tx, ty)); s.SetTile(tx, ty, new float[1]); }
                t.SetMoguls(0.5, TerrainMoguls.SeasonCreep(2, 2026));
                t.Tick(x, y, z); // starts the rebuild batch
                t.Finish();
                foreach (var (s, tx, ty) in corrupt) s.LoadTile(tx, ty);
                Assert.IsNotEmpty(host.Failures, "the rebuilds threw");
                t.Tick(x, y, z); // uploads the failures

                var failed = bumps.Where(c => !c.IsBuilt).ToList();
                Assert.IsNotEmpty(failed, "failed rebuilds are no longer built");
                double far = z + 50 * Terrains.RootSize(t.Pack); // only the root level is wanted up here
                for (int i = 0; i < 700; i++) { t.Tick(x, y, far); t.Finish(); } // past the quadtree's EvictFrames (600)
                foreach (var c in failed) Assert.IsTrue(host.Released.Contains(c), $"released: chunk {c.Level}/{c.X}/{c.Y}");
            }
            finally { t.Close(); }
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
