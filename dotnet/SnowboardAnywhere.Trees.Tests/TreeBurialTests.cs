using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>
    /// The trees stand in the settled snowpack (Sim.TreeBurial): every base sinks by the depth at it, nothing is deleted,
    /// a storm's new snow sinks nothing, and the cells, their staging and their trim follow (synth pack, its canopy grid)
    /// </summary>
    public sealed class TreeBurialTests
    {
        const int F = PackReader.RecordFloats;
        PackReader _pack;
        PackContract _contract;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);
        }

        static SnowpackState Feb(double newSnow = 0, double? depth = null) => Snowpack.snowpackState(2, SnowDay.mid, newSnow, depth);

        /// <summary>a cell with both pack trees and stems</summary>
        (int cx, int cy) CellWithStems(TreeGenerator g)
        {
            foreach (var c in g.Cells())
                if (g.Stand(c.cx, c.cy) != null && _pack.ReadRecords("trees", $"{c.cx}_{c.cy}").Length > 0) return c;
            Assert.Fail("synth has a cell with trees and a stand");
            return default;
        }

        [Test]
        public void NoBurialLeavesTheCellAsTS()
        {
            var g = new TreeGenerator(_pack, _contract, liftCut: false);
            var (cx, cy) = CellWithStems(g);
            var c = g.Build(cx, cy, 1);
            var own = _pack.ReadRecords("trees", $"{cx}_{cy}");
            Assert.IsNull(c.Burial);
            CollectionAssert.AreEqual(own, c.Records.Take(own.Length), "the pack's records, bit for bit");
        }

        [Test]
        public void BuryReturnsTheSameRecordsWithNoSnow()
        {
            var recs = _pack.ReadRecords("trees", "1_1");
            Assert.That(recs.Length, Is.GreaterThan(0));
            Assert.AreSame(recs, new TreeBurial(_pack, Snowpack.snowpackState(8, SnowDay.mid, 0)).Bury(recs, out var sinks), "August");
            Assert.IsNull(sinks);
            Assert.AreSame(recs, new TreeBurial(_pack, Feb(depth: 0)).Bury(recs), "-snowdepth 0");
        }

        [Test]
        public void EveryTreeSinksByTheDepth()
        {
            var recs = _pack.ReadRecords("trees", "1_1");
            var buried = new TreeBurial(_pack, Feb(depth: 1.5)).Bury(recs, out var sinks);
            Assert.AreEqual(recs.Length, buried.Length, "nothing is deleted");
            for (int i = 0, o = 0; o < recs.Length; i++, o += F)
            {
                Assert.AreEqual((float)(recs[o + 2] - 1.5), buried[o + 2], "the base, one depth everywhere and no drift");
                Assert.AreEqual(1.5f, sinks[i]);
                Assert.AreEqual(recs[o + 3], buried[o + 3], "the height stays from the bare ground");
                Assert.AreEqual(recs[o], buried[o]);
            }
            Assert.AreNotEqual(recs[2], buried[2], "the pack's array is left alone");
        }

        [Test]
        public void AShortTreeGoesUnderButIsNotDeleted()
        {
            var recs = new float[] { 0, 0, 3000, 1, 0.5f, 0 };
            var buried = new TreeBurial(_pack, Feb(depth: 1.5)).Bury(recs);
            Assert.AreEqual(F, buried.Length);
            Assert.Less(buried[2] + buried[3], 3000, "its top is under the snow surface");
        }

        /// <summary>the depth TreeBurial should give at (x, y, z) without the drift, read the way the shrubs read theirs</summary>
        double Undrifted(SnowpackState st, double x, double y, double z, double stand)
        {
            const double e = 4;
            double nx = -(_pack.AnyHeight(x + e, y) - _pack.AnyHeight(x - e, y)) / (2 * e);
            double ny = -(_pack.AnyHeight(x, y + e) - _pack.AnyHeight(x, y - e)) / (2 * e);
            double l = Geom2D.Length(nx, ny, 1);
            var a = Snowpack.aspectOf(nx / l, ny / l);
            return Snowpack.snowpackDepth(st, z, a[0], a[1], stand);
        }

        [Test]
        public void DriftKeepsTheSinkWithinTenPercentAndAClosedStandSinksLess()
        {
            if (!_pack.Canopy.Loaded) _pack.Canopy.Load();
            var st = Feb();
            var b = new TreeBurial(_pack, st);
            var recs = _pack.ReadRecords("trees", "1_1");
            double lo = double.MaxValue, hi = 0;
            int closed = 0;
            for (int o = 0; o < recs.Length; o += F)
            {
                double x = recs[o], y = recs[o + 1], z = recs[o + 2], stand = _pack.CanopyAt(x, y);
                double k = b.SinkAt(x, y, z) / Undrifted(st, x, y, z, stand);
                lo = Math.Min(lo, k); hi = Math.Max(hi, k);
                if (stand < 0.8) continue;
                closed++;
                Assert.Less(b.SinkAt(x, y, z), 1.1 * Undrifted(st, x, y, z, 0) * (1 - 0.3 * 0.8) + 1e-9,
                    "under closed canopy, less than in the open");
            }
            Assert.That(lo, Is.GreaterThanOrEqualTo(0.9 - 1e-9));
            Assert.That(hi, Is.LessThanOrEqualTo(1.1 + 1e-9));
            Assert.That(hi - lo, Is.GreaterThan(0.1), "the drift varies from tree to tree");
            Assert.That(closed, Is.GreaterThan(0), "synth has trees under closed canopy");
        }

        [Test]
        public void ANaNDepthNeitherSinksNorDrops()
        {
            var b = new TreeBurial(_pack, Feb());
            Assert.AreEqual(0, b.SinkAt(0, 0, double.NaN));
            var recs = new float[] { 0, 0, float.NaN, 10, 1, 0 };
            Assert.AreSame(recs, b.Bury(recs));
        }

        [Test]
        public void AStormDoesNotRebury()
        {
            var b = TreeBurial.For(_pack, null, Feb());
            Assert.AreSame(b, TreeBurial.For(_pack, b, Feb(newSnow: 1)), "new snow: the same burial");
            Assert.AreSame(b, TreeBurial.For(_pack, b, Snowpack.snowpackState(2, SnowDay.fresh, 0.5)), "a powder day's fresh snow too");
            Assert.AreNotSame(b, TreeBurial.For(_pack, b, Snowpack.snowpackState(3, SnowDay.mid, 0)), "another month");
            Assert.AreNotSame(b, TreeBurial.For(_pack, b, Snowpack.snowpackState(2, SnowDay.spring, 0)), "a spring day's sun");
            Assert.AreNotSame(b, TreeBurial.For(_pack, b, Feb(depth: 1)), "-snowdepth");
        }

        [Test]
        public void TheGeneratorLoadsTheCanopyGridAndSinksEveryTree()
        {
            var g = new TreeGenerator(_pack, _contract);
            var (cx, cy) = CellWithStems(g);
            Assert.False(_pack.Canopy.Loaded);
            g.Burial = new TreeBurial(_pack, Feb());
            var bare = new TreeGenerator(_pack, _contract).Build(cx, cy, 1);
            var c = g.Build(cx, cy, 1);
            Assert.True(_pack.Canopy.Loaded, "the stand is read from the first cell on");
            Assert.AreSame(g.Burial, c.Burial);
            Assert.AreEqual(bare.Count, c.Count, "nothing deleted");
            Assert.AreEqual(bare.CrownCount, c.CrownCount);
            Assert.That(c.StemCount, Is.GreaterThan(0));
            for (int i = 0; i < c.Count; i++)
            {
                int o = i * F;
                Assert.Less(c.Records[o + 2], bare.Records[o + 2], $"tree {i} (pack and stems) sinks");
                Assert.AreEqual(bare.Records[o + 3], c.Records[o + 3]);
            }
            Assert.Less(c.ZMin, bare.ZMin);
        }

        [Test]
        public void TheStagedBaseIsTheSunkBase()
        {
            var g = new TreeGenerator(_pack, _contract) { Burial = new TreeBurial(_pack, Feb(depth: 1.5)) };
            var (cx, cy) = CellWithStems(g);
            var c = g.Build(cx, cy, 1);
            var staged = TreeGpu.Stage(c); // every LOD draws from this, the impostors too
            var bare = TreeGpu.Stage(new TreeGenerator(_pack, _contract).Build(cx, cy, 1));
            for (int i = 0; i < staged.Length; i++) Assert.AreEqual(bare[i].Pos.Y - 1.5, staged[i].Pos.Y, 1e-3, $"tree {i}");
        }

        [Test]
        public void TheTrimStaysWhereItWasAboveTheSnow()
        {
            const double sink = 1.6 * 1.1; // the deepest Vail pack with its drift
            var bare = new float[3];
            var sunk = new float[3];
            for (int k = 0; k < 200; k++)
            {
                double x = 13.7 * k, y = -7.3 * k, h = 20;
                TrimLean.TreeTrim(1, 1, x, y, bare, 0);
                TrimLean.TreeTrim(1, 1, x, y, sunk, 0, sink);
                if (bare[0] <= 0) continue;
                // above the snow, the sunk tree's trim is the bare tree's, its fully trimmed band ending at most a third of the
                // sink lower (hs scales both ends of the fade, so one can't move by exactly the sink with the other)
                for (double up = 0; up <= 8; up += 0.25)
                {
                    var a = TrimLean.TrimAt(bare[0], (int)bare[1], bare[2], h, up + sink / 3);
                    var b = TrimLean.TrimAt(sunk[0], (int)sunk[1], sunk[2], h, sink + up);
                    Assert.That(b.low, Is.GreaterThanOrEqualTo(a.low - 1e-9), $"tree {k} at {up} m over the snow: trimmed as before");
                }
                // the trim's top, where the boughs come back, is exactly as high over the snow
                Assert.AreEqual(4.2 * bare[2], 4.2 * sunk[2] - sink, 1e-5, $"tree {k}");
            }
        }
    
        /// <summary>
        /// The wells read the sunk base's z, which only moves the snowpack's elevation term (1.18 per km): at the deepest
        /// Vail sink a well's depth moves under half of one of its 1/255 steps
        /// </summary>
        [Test]
        public void TheWellsBarelyMoveWithTheSink()
        {
            var st = Snowpack.snowpackState(3, SnowDay.mid, 0);
            foreach (double z in new[] { 2500.0, 3000, 3500 })
            {
                double a = 0.5 * Snowpack.snowpackDepth(st, z, 0, 1), b = 0.5 * Snowpack.snowpackDepth(st, z - 1.76, 0, 1);
                Assert.Less(Math.Abs(a - b), 0.5 / 255, $"z {z}");
            }
        }

        /// <summary>
        /// The card's Done when on real data (Vail, so tools/office/check.mjs and not CI): round Steep and Deep, the trees
        /// within 3 m of a baked tree line's rim stand in about a metre and a half more snow in March than on November's
        /// thin early-season base, and none of them is deleted
        /// </summary>
        [Test]
        public void VailSteepAndDeepSinksDeeperByMarch()
        {
            string dir = System.IO.Path.Combine(Repo.Packs, "vail");
            if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir} (set SBA_PACKS)");
            var pack = PackReader.Load(dir);
            var gen = new TreeGenerator(pack, Repo.Contract);
            Assert.That(gen.Lines, Is.Not.Null, "Vail has baked tree lines");
            const double X = 1851, Y = -3548.1; // a full-strength line beside Steep and Deep (SnowCheckTests' line14)
            var inst = pack.Meta.Instances;
            int cx = (int)Math.Floor((X - inst.MinX) / inst.CellSize), cy = (int)Math.Floor((Y - inst.MinY) / inst.CellSize);
            (double mean, int n, int all) Near(int month)
            {
                gen.Burial = new TreeBurial(pack, Snowpack.snowpackState(month, SnowDay.mid, 0));
                var bareGen = new TreeGenerator(pack, Repo.Contract);
                bareGen.Build(cx, cy, 1); // warm both, then time the cell's build (the cost a cell's sink adds on the pool)
                gen.Build(cx, cy, 1);
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                var bare = bareGen.Build(cx, cy, 1);
                double bareMs = t0.Elapsed.TotalMilliseconds;
                t0.Restart();
                var c = gen.Build(cx, cy, 1);
                TestContext.WriteLine($"month {month}: {c.Count} trees, build {bareMs:F0} ms bare, "
                    + $"{t0.Elapsed.TotalMilliseconds:F0} ms sunk");
                var hit = new double[5];
                double sum = 0;
                int k = 0;
                for (int i = 0; i < c.Count; i++)
                {
                    int o = i * F;
                    double x = c.Records[o], y = c.Records[o + 1];
                    if (Math.Abs(x - X) > 400 || Math.Abs(y - Y) > 400) continue;
                    if (!gen.Lines.NearestLine(x, y, hit) || hit[0] - hit[1] > 3) continue;
                    sum += bare.Records[o + 2] - c.Records[o + 2];
                    k++;
                }
                return (k > 0 ? sum / k : 0, k, c.Count);
            }
            var nov = Near(11);
            var mar = Near(3);
            TestContext.WriteLine($"Steep and Deep, {mar.n} trees within 3 m of a line: sunk {nov.mean:F2} m in November, "
                + $"{mar.mean:F2} m in March");
            Assert.That(mar.n, Is.GreaterThan(20), "trees along the lines");
            Assert.AreEqual(nov.all, mar.all, "no tree deleted");
            Assert.That(nov.mean, Is.LessThan(0.6), "November's thin base");
            Assert.That(mar.mean, Is.GreaterThan(1.0), "March's deep pack");
        }
    }
}
