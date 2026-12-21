using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The pack's trunks sink into the snowpack as the drawn trees do, and a new snowpack reads them in again (synth)</summary>
    public sealed class TreeCollidersBurialTests
    {
        PackReader _pack;
        ColliderFeed _feed;
        TreeColliders _trees;
        float[] _recs;
        double _x, _y;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _feed = new ColliderFeed();
            _trees = new TreeColliders(_pack, _feed);
            var inst = _pack.Meta.Instances;
            _recs = _pack.ReadRecords("trees", "1_1");
            Assert.That(_recs.Length, Is.GreaterThan(0));
            (_x, _y) = (inst.MinX + 1.5 * inst.CellSize, inst.MinY + 1.5 * inst.CellSize);
        }

        /// <summary>the first trunk of cell 1_1 as the collider holds it: radius, bottom, top</summary>
        float[] FirstTrunk()
        {
            var hit = _feed.Collider.near(_recs[0], _recs[1], 0.05);
            Assert.That(hit.Count, Is.GreaterThanOrEqualTo(1));
            return hit[0];
        }

        [Test]
        public void TrunksSinkByTheSnowpackAndANewOneReadsThemAgain()
        {
            _trees.Stream(_x, _y);
            int count = _feed.Collider.cylinderCount;
            Assert.AreEqual(_recs[2] - 1, FirstTrunk()[3], 1e-3, "no burial: from z - 1, as TS");
            _trees.Burial = new TreeBurial(_pack, Snowpack.snowpackState(2, SnowDay.mid, 0, 1.5));
            Assert.AreEqual(0, _feed.Collider.cylinderCount, "the old trunks are out");
            _trees.Stream(_x, _y);
            Assert.AreEqual(count, _feed.Collider.cylinderCount, "every trunk back, none deleted");
            var t = FirstTrunk();
            Assert.AreEqual(_recs[2] - 2.5, t[3], 1e-3, "sunk 1.5 m");
            Assert.AreEqual(_recs[2] - 1.5 + _recs[3], t[4], 1e-3, "its top as drawn");
            var same = _trees.Burial;
            _trees.Burial = same;
            Assert.AreEqual(count, _feed.Collider.cylinderCount, "the same burial keeps them");
        }
    }
}
