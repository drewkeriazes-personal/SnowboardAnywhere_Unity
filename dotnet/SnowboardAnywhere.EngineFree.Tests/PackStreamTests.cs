using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>PackStream's tile bookkeeping and packs folder, without Unity: a broken tile, a missing one, the sink.</summary>
    public sealed class PackStreamTests
    {
        string _pack;

        [TearDown]
        public void Clean()
        {
            if (_pack != null) Directory.Delete(_pack, true);
            _pack = null;
        }

        [Test]
        public void ABrokenTileIsLoggedAndNeverRetried()
        {
            _pack = Repo.TempPack();
            var reader = PackReader.Load(_pack);
            var fine = reader.Fine;
            string tile = BreakTile(fine);
            var log = new List<string>();
            var stream = new PackStream(reader, m => { lock (log) log.Add(m); });
            double x = fine.Meta.MinX + 1, y = fine.Meta.MinY + 1;

            Assert.False(stream.Request(fine, x, y, x + 1, y + 1));
            Repo.Until(() => stream.Pending == 0, () => stream.Apply(), "the broken tile");
            Assert.AreEqual((1, 0), (stream.Failed, stream.Loaded), "failed, not in");
            Assert.IsEmpty(stream.Tiles, "a broken tile has no cost to report");
            Assert.That(log, Has.Count.EqualTo(1).And.Some.StartsWith($"tile {tile}: "));

            Assert.False(stream.Request(fine, x, y, x + 1, y + 1), "still not in");
            Assert.AreEqual(0, stream.Pending, "not asked for again");
        }

        [Test]
        public void ABrokenTileFailsWhenTheLogThrows()
        {
            _pack = Repo.TempPack();
            var reader = PackReader.Load(_pack);
            var fine = reader.Fine;
            BreakTile(fine);
            var stream = new PackStream(reader, _ => throw new InvalidOperationException("log"));
            double x = fine.Meta.MinX + 1, y = fine.Meta.MinY + 1;

            Assert.False(stream.Request(fine, x, y, x + 1, y + 1));
            Repo.Until(() => stream.Pending == 0, () => stream.Apply(), "the broken tile");
            Assert.AreEqual((1, 0), (stream.Failed, stream.Loaded), "failed, not in");
        }

        static string BreakTile(HeightSet set)
        {
            string tile = set.TilePath(0, 0);
            Directory.CreateDirectory(Path.GetDirectoryName(tile));
            File.WriteAllBytes(tile, new byte[] { 1, 2, 3, 4, 5 });
            return tile;
        }

        [Test]
        public void AMissingTileCountsAsIn()
        {
            _pack = Repo.TempPack();
            var reader = PackReader.Load(_pack);
            var fine = reader.Fine;
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var stream = new PackStream(reader, log.Enqueue);
            int raised = 0;
            stream.TileLoaded += (set, tx, ty) => raised++;
            double x = fine.Meta.MinX + 1, y = fine.Meta.MinY + 1;

            Repo.Until(() => stream.Request(fine, x, y, x + 1, y + 1), () => stream.Apply(), "the missing tile");
            Assert.AreEqual((0, 1, 0), (stream.Failed, stream.Loaded, raised), "in, with nothing loaded");
            Assert.False(fine.IsLoaded(0, 0));
            Assert.IsEmpty(log, "nothing to report");
            Assert.IsEmpty(stream.Tiles, "a missing tile lands no data, so it is not in the tile log");
        }

        [Test]
        public void ALandedTileIsLoggedOnceWithItsCost()
        {
            _pack = Repo.TempPack();
            string real = Path.Combine(Repo.PackDir("synth"), "fine", "0_0.png");
            var reader = PackReader.Load(_pack);
            var fine = reader.Fine;
            Directory.CreateDirectory(Path.GetDirectoryName(fine.TilePath(0, 0)));
            File.Copy(real, fine.TilePath(0, 0));
            var stream = new PackStream(reader, m => Assert.Fail(m));
            double x = fine.Meta.MinX + 1, y = fine.Meta.MinY + 1;
            long before = System.Diagnostics.Stopwatch.GetTimestamp();

            Repo.Until(() => stream.Request(fine, x, y, x + 1, y + 1), () => stream.Apply(), "the fine tile");
            Assert.True(stream.Request(fine, x, y, x + 1, y + 1), "in: asked again, it is not read again");
            stream.Apply();

            var tile = stream.Tiles.Single();
            Assert.AreEqual(("fine", (int)new FileInfo(real).Length), (tile.Set, tile.Bytes));
            Assert.That(tile.At, Is.GreaterThan(before));
            Assert.That(new[] { tile.ReadMs, tile.DecodeMs, tile.ApplyMs }, Is.All.GreaterThanOrEqualTo(0));
            Assert.That(tile.DecodeMs, Is.GreaterThan(0), "a PNG decode takes time");
        }

        [Test]
        public void NeedsALogSink()
        {
            _pack = Repo.TempPack();
            Assert.Throws<ArgumentNullException>(() => new PackStream(PackReader.Load(_pack), null));
        }

        [Test]
        public void PacksDirIsTheOptionElseSbaPacksElseBesideTheCheckout()
        {
            string env = Environment.GetEnvironmentVariable("SBA_PACKS");
            try
            {
                Environment.SetEnvironmentVariable("SBA_PACKS", null);
                Assert.AreEqual(Path.GetFullPath(Path.Combine(Repo.Root, "..", "packs")), PackStream.DefaultPacksDir(null, Repo.Assets),
                    "packs/ beside the checkout");
                Environment.SetEnvironmentVariable("SBA_PACKS", Path.GetFullPath("from-env"));
                Assert.AreEqual(Path.GetFullPath("from-env"), PackStream.DefaultPacksDir(null, Repo.Assets), "SBA_PACKS");
                Assert.AreEqual(Path.GetFullPath("relative-packs"), PackStream.DefaultPacksDir("relative-packs", Repo.Assets),
                    "-packs, as a full path");
            }
            finally { Environment.SetEnvironmentVariable("SBA_PACKS", env); }
        }
    }
}
