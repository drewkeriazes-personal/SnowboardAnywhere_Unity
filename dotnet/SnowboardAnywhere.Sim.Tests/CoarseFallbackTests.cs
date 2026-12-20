using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Height reads that fall back past an unloaded fine tile (TS BUG-100): counted for the rider's physics step apart from
    /// every other read, so the rider warns when it rides a coarser set than 1 m.
    /// </summary>
    public class CoarseFallbackTests
    {
        const double Mid = 32, Floor = 2000;
        string dir;

        [SetUp]
        public void WritePack()
        {
            // a 64 m square: a 1 m set of 4 x 4 tiles over 4, 16 and 64 m sets of one tile; only the first two get data, flat at
            // 2100 m
            dir = Path.Combine(Path.GetTempPath(), "sba-coarse-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "meta.json"), "{\"version\": 13, \"formatVersion\": 1, \"build\": \"test\", " +
                "\"zRange\": [2000, 2200], \"terrain\": {" +
                "\"fine\": {\"res\": 1, \"tileSize\": 16, \"minX\": 0, \"minY\": 0, \"maxX\": 64, \"maxY\": 64, \"tilesX\": 4, \"tilesY\": 4}, " +
                "\"coarse\": {\"res\": 4, \"tileSize\": 16, \"minX\": 0, \"minY\": 0, \"maxX\": 64, \"maxY\": 64, \"tilesX\": 1, \"tilesY\": 1}, " +
                "\"mid\": {\"res\": 16, \"tileSize\": 4, \"minX\": 0, \"minY\": 0, \"maxX\": 64, \"maxY\": 64, \"tilesX\": 1, \"tilesY\": 1}, " +
                "\"far\": {\"res\": 64, \"tileSize\": 1, \"minX\": 0, \"minY\": 0, \"maxX\": 64, \"maxY\": 64, \"tilesX\": 1, \"tilesY\": 1}}}");
        }

        [TearDown]
        public void DropPack() => Directory.Delete(dir, true);

        PackReader Load(bool fine, bool coarse = true)
        {
            var pack = PackReader.Load(dir);
            if (coarse) pack.Coarse.SetTile(0, 0, Flat(16));
            if (fine) for (int ty = 0; ty < 4; ty++) for (int tx = 0; tx < 4; tx++) pack.Fine.SetTile(tx, ty, Flat(16));
            return pack;
        }

        static float[] Flat(int n)
        {
            var t = new float[n * n];
            Array.Fill(t, 2100f);
            return t;
        }

        static (Rider rider, List<string> warned) Ride(PackReader pack)
        {
            var rider = new Rider(new DemGround(pack, treeLines: false), null);
            var warned = new List<string>();
            rider.Warned += warned.Add;
            rider.Reset(Mid, Mid, 0);
            var input = new Input();
            for (int i = 0; i < 30; i++) rider.Update(1 / 60.0, input);
            return (rider, warned);
        }

        [Test]
        public void RidingOverAnUnloadedFineTileCountsEveryStepAndWarns()
        {
            var pack = Load(fine: false);
            var (rider, warned) = Ride(pack);
            Assert.That(rider.Steps, Is.GreaterThan(0));
            Assert.That(rider.CoarseSteps, Is.EqualTo(rider.Steps), "every step read the 4 m set under the rider");
            Assert.That(warned, Has.Count.EqualTo(1), "the warning is throttled to one per 2 s");
            Assert.That(warned[0], Does.StartWith("physics: 1 m terrain not loaded at 32, 32"));
            Assert.That(pack.CoarseFallbacks, Is.GreaterThan(0));
            Assert.That(pack.PhysicsSampling, Is.False, "the step turns it off again");
        }

        [Test]
        public void RidingOnLoadedFineTilesCountsNothing()
        {
            var pack = Load(fine: true);
            var (rider, warned) = Ride(pack);
            Assert.That(rider.Steps, Is.GreaterThan(0));
            Assert.That(rider.CoarseSteps, Is.Zero);
            Assert.That(warned, Is.Empty);
            Assert.That((pack.CoarseFallbacks, pack.OtherFallbacks), Is.EqualTo((0, 0)));
        }

        [Test]
        public void AReadOutsideThePhysicsStepCountsAsOther()
        {
            var pack = Load(fine: false);
            Assert.That(pack.DemHeight(Mid, Mid), Is.EqualTo(2100));
            Assert.That((pack.CoarseFallbacks, pack.OtherFallbacks), Is.EqualTo((0, 1)));
        }

        [Test]
        public void AnotherThreadsReadDuringThePhysicsStepCountsAsOther()
        {
            var pack = Load(fine: false);
            pack.PhysicsSampling = true;
            Task.Run(() => pack.DemHeight(Mid, Mid)).Wait();
            Assert.That((pack.CoarseFallbacks, pack.OtherFallbacks), Is.EqualTo((0, 1)), "a chunk build on a worker is not the rider");
            pack.DemHeight(Mid, Mid);
            pack.PhysicsSampling = false;
            Assert.That((pack.CoarseFallbacks, pack.OtherFallbacks), Is.EqualTo((1, 1)), "the thread that turned it on counts as physics");
        }

        [Test]
        public void APointOutsideTheFineSetOrWithNoDataCountsNothing()
        {
            var pack = Load(fine: false);
            Assert.That(pack.DemHeight(100, 100), Is.EqualTo(Floor), "in no set: the floor of the range");
            var empty = Load(fine: false, coarse: false);
            Assert.That(empty.DemHeight(Mid, Mid), Is.EqualTo(Floor), "no set has data: the floor, no set to fall back to");
            Assert.That((pack.OtherFallbacks, empty.OtherFallbacks), Is.EqualTo((0, 0)));
        }

        [Test]
        public void TheChunkPathsLastResortCountsNothing()
        {
            var pack = Load(fine: false);
            // a 128 m chunk passes the 1 and 4 m sets as too fine and finds the 16 and 64 m ones empty; the last resort
            // passes the empty 1 m set to read the 4 m one, which DemHeight would count
            Assert.That(pack.TryHeight(Mid, Mid, 128, out _), Is.False);
            Assert.That(pack.Height(Mid, Mid, 128), Is.EqualTo(2100));
            Assert.That(new DemGround(pack, treeLines: false).height(Mid, Mid, 128), Is.EqualTo(2100));
            Assert.That((pack.CoarseFallbacks, pack.OtherFallbacks), Is.EqualTo((0, 0)), "TS height() never counted");
        }
    }
}
