using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// Which chunks the quadtree draws (TS Terrain.update): always a cut of the tree, down to the finest spacing the pack
    /// allows near the focus, coarser from high up, with built stand-ins while the focus moves; unused chunks are released.
    /// On synth (packs/synth; ignored without it).
    /// </summary>
    public sealed class ChunkChoiceTests
    {
        TestHost host;
        ConcurrentQueue<string> log;
        TerrainQuadtree tree;
        PackReader pack;

        [SetUp]
        public void Open()
        {
            host = new TestHost();
            log = new ConcurrentQueue<string>();
            tree = Terrains.Open(Terrains.PackDir("synth"), host, log);
            pack = tree.Pack;
        }

        [TearDown]
        public void Close()
        {
            tree?.Close();
            Assert.IsEmpty(host.Failures, "no build threw");
            Assert.IsEmpty(log, "no tile failed");
        }

        /// <summary>the shown chunks are disjoint squares and, with <paramref name="whole"/>, cover the root</summary>
        void AssertCut(bool whole)
        {
            var keys = new HashSet<(int, int, int)>(tree.Shown.Select(c => (c.Level, c.X, c.Y)));
            Assert.AreEqual(tree.Shown.Count, keys.Count, "each chunk drawn once");
            foreach (var c in tree.Shown)
                for (int l = c.Level - 1, x = c.X >> 1, y = c.Y >> 1; l >= 0; l--, x >>= 1, y >>= 1)
                    Assert.IsFalse(keys.Contains((l, x, y)), $"chunk {c.Level}/{c.X}/{c.Y} drawn with its ancestor at level {l}");
            CollectionAssert.AreEquivalent(tree.Shown, host.On, "the host draws exactly the cut");
            if (!whole) return;
            double root = Terrains.RootSize(pack), area = tree.Shown.Sum(c => c.Size * c.Size);
            Assert.AreEqual(root * root, area, root * root * 1e-12, "the drawn squares cover the root");
        }

        /// <summary>
        /// TS finestChunkRes: 1 m in the fine set (its middle), half the mid set's spacing outside it (synth's start, 276 m
        /// south of the fine set)
        /// </summary>
        [Test]
        public void ShownIsACutDownToTheFinestSpacing()
        {
            double sx = pack.Meta.StartX, sy = pack.Meta.StartY;
            Assert.IsFalse(pack.Fine.Contains(sx, sy), "synth's start is outside the fine set");
            Assert.IsTrue(pack.Mid.Contains(sx, sy), "and inside the mid set");
            Terrains.Settle(tree, sx, sy, 1.7);
            AssertCut(true);
            Assert.AreEqual(pack.Mid.Meta.Res / 2, Terrains.ShownAt(tree, sx, sy).Res, "half the mid set's spacing at the start");

            var fm = pack.Fine.Meta;
            double x = (fm.MinX + fm.MaxX) / 2, y = (fm.MinY + fm.MaxY) / 2;
            Terrains.Settle(tree, x, y, 1.7);
            AssertCut(true);
            Assert.AreEqual(0, tree.Unbuilt, "every wanted chunk is built");
            Assert.IsTrue(tree.Shown.All(c => c.IsBuilt), "only built chunks are drawn");
            var under = Terrains.ShownAt(tree, x, y);
            Assert.AreEqual(fm.Res, under.Res, "the fine set's spacing in the fine set");
            int nearLevel = tree.MaxLevelShown;

            Terrains.Settle(tree, x, y, 3000); // above the pack's z range (2,300 to 3,700 m): Select measures height only outside it
            AssertCut(true);
            Assert.Greater(Terrains.ShownAt(tree, x, y).Res, under.Res, "3 km up, the chunk under the focus is coarser");
            Assert.Less(tree.MaxLevelShown, nearLevel);
        }

        /// <summary>
        /// Past the distance rule (2.6 sides) a far chunk splits once more, down to 32 m, exactly where its flat cells miss the
        /// pack's heights by over 3 mm per metre away: synth's far mountains do in places, its plains do not
        /// </summary>
        [Test]
        public void FarGroundTooRoughForItsChunkSplitsOnceMore()
        {
            const double Near = 2.6, PerM = 3.6e-3, Finest = 32;
            double x = pack.Meta.StartX, y = pack.Meta.StartY;
            Terrains.Settle(tree, x, y, 1.7);
            AssertCut(true);
            double z = tree.Tiles.GroundNow(x, y) + 1.7, zMid = (pack.Meta.ZMin + pack.Meta.ZMax) / 2;
            double dz = Math.Max(0, Math.Abs(z - zMid) - (pack.Meta.ZMax - pack.Meta.ZMin) / 2);
            double Away(double minX, double minY, double size)
            {
                double dx = Math.Max(Math.Max(minX - x, 0), x - (minX + size));
                double dy = Math.Max(Math.Max(minY - y, 0), y - (minY + size));
                return Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            double rootX = tree.Shown.Min(c => c.MinX), rootY = tree.Shown.Min(c => c.MinY);
            int finer = 0, kept = 0;
            foreach (var c in tree.Shown.Where(c => c.Res >= Finest))
            {
                double own = Away(c.MinX, c.MinY, c.Size);
                if (c.Res > Finest && own < 2 * Near * c.Size)
                {
                    Assert.LessOrEqual(Missed(c.MinX, c.MinY, c.Res), PerM * own * 1.001,
                        $"{c.Res} m chunk {own:F0} m away follows its ground");
                    kept++;
                }
                if (c.Level == 0) continue;
                double size = 2 * c.Size, px = rootX + (c.X >> 1) * size, py = rootY + (c.Y >> 1) * size, away = Away(px, py, size);
                if (away < Near * size) continue; // the distance rule split it
                Assert.LessOrEqual(away, 2 * Near * size, "one level past the distance rule at most");
                Assert.Greater(Missed(px, py, 2 * c.Res), PerM * away * 0.999, $"the {2 * c.Res} m chunk {away:F0} m away was too rough");
                finer++;
            }
            Assert.Greater(finer, 0, "synth's far mountains need it");
            Assert.Greater(kept, 0, "and its gentle ground does not");
        }

        /// <summary>how far (m) the pack's heights are from the middles of a square's flat cells, at worst</summary>
        double Missed(double minX, double minY, double res)
        {
            var sets = ChunkMesh.SetsFor(pack, res);
            double At(double i, double j) => ChunkMesh.Height(sets, pack.Meta.ZMin, minX + i * res, minY + j * res);
            double worst = 0;
            for (int j = 0; j < ChunkMesh.N; j++)
                for (int i = 0; i < ChunkMesh.N; i++)
                    worst = Math.Max(worst, Math.Abs(At(i + 0.5, j + 0.5) - (At(i, j) + At(i + 1, j + 1)) / 2));
            return worst;
        }

        /// <summary>
        /// While the focus comes down, built parents stand in for their unbuilt children; while it jumps across the far set,
        /// built descendants stand in for the new coarse chunks over the old focus, even where the levels between them were
        /// never chunks. Every frame covers the root once.
        /// </summary>
        [Test]
        public void StandInsNeverOverlapWhileTheFocusMoves()
        {
            double x = pack.Meta.StartX, y = pack.Meta.StartY;
            // down from 3 km: a drawn parent stands in while only some of its new children are built (a few per batch)
            Terrains.Settle(tree, x, y, 3000);
            tree.MaxBuilds = 4;
            Terrains.Settle(tree, x, y, 1.7, eachTick: () => AssertCut(true));
            tree.MaxBuilds = int.MaxValue;
            var far = pack.Far ?? pack.Mid ?? pack.Fine;
            double tx = (far.Meta.MinX + far.Meta.MaxX) / 2 + (far.Meta.MaxX - far.Meta.MinX) / 4, ty = (far.Meta.MinY + far.Meta.MaxY) / 2;
            Assert.Greater(Math.Abs(tx - x) + Math.Abs(ty - y), 500, "a jump well past the start's fine chunks");
            int frames = 0;
            Terrains.Settle(tree, tx, ty, 1.7, eachTick: () => { AssertCut(true); frames++; });
            Assert.Greater(frames, 1, "the new chunks took frames to build, drawn over by stand-ins meanwhile");
        }

        [Test]
        public void EvictReleasesChunksUnusedFor600Frames()
        {
            double x = pack.Meta.StartX, y = pack.Meta.StartY;
            Terrains.Settle(tree, x, y, 1.7);
            var near = tree.Shown.Where(c => c.Res <= 2).ToList();
            Assert.IsNotEmpty(near);
            Terrains.Settle(tree, x, y, 3000); // high up: the fine chunks are no longer wanted
            Assert.IsFalse(near.Any(tree.Shown.Contains), "the fine chunks are not drawn from up there");
            double z = tree.Tiles.GroundNow(x, y) + 3000;
            for (int i = 0; i < 630; i++) tree.Tick(x, y, z);
            Assert.IsTrue(near.All(host.Released.Contains), "the fine chunks unused for 600 frames are released");
            Assert.IsFalse(tree.Shown.Any(host.Released.Contains), "never a drawn one");

            // back down over squares whose fine chunks were released: built stand-ins still cover every frame
            Terrains.Settle(tree, x, y, 1.7, eachTick: () => AssertCut(true));
        }

        [Test]
        public void FinishLeavesNothingInFlight()
        {
            double x = pack.Meta.StartX, y = pack.Meta.StartY, z = tree.Tiles.GroundNow(x, y) + 1.7;
            tree.MaxUploads = 1;
            var t0 = DateTime.UtcNow;
            while (!tree.Busy)
            {
                tree.Tick(x, y, z);
                System.Threading.Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 60, "a batch starts");
            }
            tree.Finish();
            tree.Tick(x, y, z); // takes the finished batch; at most one upload this frame
            Assert.AreEqual(1, tree.UploadsLastFrame, "the finished batch waits to upload, one a frame");
            Terrains.Settle(tree, x, y, 1.7, finishEachTick: true);
            Assert.IsFalse(tree.Busy);
            Assert.IsTrue(tree.Shown.All(c => host.Uploads.ContainsKey(c)), "every drawn chunk was uploaded");
        }
    }
}
