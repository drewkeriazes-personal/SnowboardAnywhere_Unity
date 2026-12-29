using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>Workers read heights and masks while the main thread puts tiles in and drops them.</summary>
    public sealed class TileRaceTests
    {
        const int Tiles = 8, N = 4, Readers = 3, Sets = 1500;
        /// <summary>the tile that is in before the reads start and stays</summary>
        const int Kept = 9;

        static GridMeta Meta() => new GridMeta
            { Res = 1, TileSize = N, TilesX = Tiles, TilesY = Tiles, MaxX = Tiles * N, MaxY = Tiles * N };

        static (double x, double y) Middle(int tile) => ((tile % Tiles + 0.5) * N, (tile / Tiles + 0.5) * N);

        /// <summary>
        /// new sets one after another, each filled, emptied but for the kept tile and filled again by this thread while the
        /// others read every tile. <paramref name="read"/> gives a tile's value, or null for no data
        /// </summary>
        static void Race<T>(Func<T> make, Action<T, int, bool> put, Func<T, int, double?> read, Func<int, double> value, bool keep)
        {
            var wrong = new List<string>();
            for (int round = 0; round < Sets && wrong.Count == 0; round++)
            {
                var set = make();
                if (keep) put(set, Kept, true);
                bool done = false;
                using var start = new Barrier(Readers + 1);
                var readers = Enumerable.Range(0, Readers).Select(_ => Task.Factory.StartNew(() =>
                {
                    start.SignalAndWait();
                    string bad = null;
                    while (!Volatile.Read(ref done) && bad == null)
                        for (int i = 0; i < Tiles * Tiles; i++)
                        {
                            double? v;
                            try { v = read(set, i); }
                            catch (Exception e) { bad = $"tile {i}: {e.GetType().Name}"; break; }
                            if (v == null ? keep && i == Kept : v != value(i)) bad = $"tile {i} read {v?.ToString() ?? "no data"}";
                        }
                    if (bad != null) lock (wrong) wrong.Add($"set {round}, {bad}");
                }, TaskCreationOptions.LongRunning)).ToArray();
                start.SignalAndWait();
                foreach (bool on in new[] { true, false, true })
                    for (int i = 0; i < Tiles * Tiles; i++)
                        if (!keep || i != Kept) put(set, i, on);
                Volatile.Write(ref done, true);
                Task.WaitAll(readers);
            }
            CollectionAssert.IsEmpty(wrong);
        }

        [Test]
        public void HeightsReadRightWhileTilesComeAndGo([Values] bool keep) => Race(
            () => new HeightSet("", Meta()),
            (s, i, on) => s.SetTile(i % Tiles, i / Tiles, on ? Enumerable.Repeat(i + 1f, N * N).ToArray() : null),
            (s, i) => { var (x, y) = Middle(i); double h = s.Sample(x, y); return double.IsNaN(h) ? (double?)null : h; },
            i => i + 1, keep);

        [Test]
        public void MasksReadRightWhileTilesComeAndGo([Values] bool keep) => Race(
            () => new MaskSet("", Meta(), true),
            (s, i, on) => s.SetTile(i % Tiles, i / Tiles, on ? Enumerable.Repeat((byte)(i + 1), N * N).ToArray() : null),
            (s, i) => { var (x, y) = Middle(i); double v = s.Sample(x, y, new double[4])[0]; return v == 0 ? (double?)null : v; },
            i => (i + 1) / 255.0, keep);

        [Test]
        public void ReadsOutsideTheGridHaveNoData()
        {
            var h = new HeightSet("", Meta());
            var m = new MaskSet("", Meta(), true);
            for (int i = 0; i < Tiles * Tiles; i++)
            {
                h.SetTile(i % Tiles, i / Tiles, new float[N * N]);
                m.SetTile(i % Tiles, i / Tiles, Enumerable.Repeat((byte)255, N * N).ToArray());
            }
            const double mid = Tiles * N / 2.0, past = Tiles * N + 1.5;
            foreach (var (x, y) in new[] { (-1.5, mid), (past, mid), (mid, -1.5), (mid, past) })
            {
                Assert.That(h.SampleNearest(x, y), Is.NaN, $"nearest at {x}, {y}");
                Assert.That(h.Sample(x, y), Is.NaN, $"bilinear at {x}, {y}");
                Assert.IsFalse(m.Has(x, y), $"mask at {x}, {y}");
                Assert.That(m.Sample(x, y, new double[4])[0], Is.Zero, $"mask at {x}, {y}");
            }
        }

        [Test]
        public void ATileOutsideTheGridIsRefused()
        {
            var h = new HeightSet("", Meta());
            Assert.Throws<ArgumentOutOfRangeException>(() => h.SetTile(Tiles, 0, new float[N * N]));
            Assert.Throws<ArgumentOutOfRangeException>(() => h.SetTile(0, -1, new float[N * N]));
        }

        [Test]
        public void AReplacedTileCountsOnce()
        {
            var h = new HeightSet("", Meta());
            h.SetTile(1, 1, new float[N * N]);
            h.SetTile(1, 1, Enumerable.Repeat(5f, N * N).ToArray());
            Assert.That(h.LoadedCount, Is.EqualTo(1));
            Assert.That(h.SampleNearest(1.5 * N, 1.5 * N), Is.EqualTo(5));
            h.SetTile(1, 1, null);
            h.SetTile(1, 1, null);
            Assert.That(h.LoadedCount, Is.Zero);
        }

        [Test]
        public void TilesSetAsideAreOutAndComeBackWithoutTheirFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-aside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var meta = new GridMeta { Res = 1, TileSize = 2, TilesX = 2, TilesY = 1, MaxX = 4, MaxY = 2 };
            try
            {
                string file = Path.Combine(dir, "0_0.png");
                File.WriteAllBytes(file, TestPng.Make(2, 2, 0, 1, Enumerable.Repeat((byte)128, 4).ToArray(), new[] { 0, 0 }));
                var h = new HeightSet(dir, meta);
                var m = new MaskSet(dir, meta, true);
                Assert.That(h.LoadTile(0, 0) && m.LoadTile(0, 0));
                double height = h.SampleNearest(1, 1), mask = m.Sample(1, 1, new double[4])[0];
                h.SetTilesAside(); m.SetTilesAside();
                Assert.That((h.LoadedCount, h.SampleNearest(1, 1), m.Has(1, 1)), Is.EqualTo((0, double.NaN, false)));
                h.SetTilesAside(); m.SetTilesAside(); // with nothing in: what is aside stays
                File.Delete(file);
                Assert.That(h.LoadTile(0, 0) && m.LoadTile(0, 0));
                Assert.That((h.SampleNearest(1, 1), m.Sample(1, 1, new double[4])[0]), Is.EqualTo((height, mask)));
                Assert.That(h.LoadTile(1, 0) || m.LoadTile(1, 0) || h.LoadTile(2, 0) || m.LoadTile(2, 0), Is.False,
                    "no file, or off the grid");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
