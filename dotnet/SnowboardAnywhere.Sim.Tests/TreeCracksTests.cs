using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The trunks an Outrun monster bounds past snap once each (TS Monsters.update's crack check).</summary>
    public class TreeCracksTests
    {
        static Collider Forest()
        {
            var c = new Collider();
            c.add(10, 0, 0.3, 0, 12);          // a trunk
            c.add(30, 0, 1.0, 0, 1.5, kind: 1); // a rock
            return c;
        }

        static List<MonsterState> At(double x, double speed = 8, MonsterMode mode = MonsterMode.trail, int id = 1) =>
            new List<MonsterState> { new MonsterState { id = id, x = x, y = 0, speed = speed, mode = mode } };

        [Test]
        public void ATrunkSnapsOnceIn20Seconds()
        {
            var cracks = new TreeCracks();
            var trees = Forest();
            Assert.That(cracks.Frame(At(0), 1, trees), Is.EqualTo(0), "out of reach");
            Assert.That(cracks.Frame(At(10.5), 2, trees), Is.EqualTo(1), "1.2 m of a trunk");
            Assert.That(cracks.Frame(At(10.5), 3, trees), Is.EqualTo(0), "once");
            Assert.That(cracks.Frame(At(10.5), 21.9, trees), Is.EqualTo(0), "not again within 20 s");
            Assert.That(cracks.Frame(At(10.5), 22.1, trees), Is.EqualTo(1), "again after 20 s");
            Assert.That(cracks.Frame(At(30.5), 30, trees), Is.EqualTo(0), "rocks don't snap");
        }

        [Test]
        public void SlowOnALiftOrHeldNothingSnaps()
        {
            var trees = Forest();
            Assert.That(new TreeCracks().Frame(At(10.5, speed: 3), 1, trees), Is.EqualTo(0), "3 m/s or slower");
            Assert.That(new TreeCracks().Frame(At(10.5, mode: MonsterMode.lift), 1, trees), Is.EqualTo(0), "on a lift");
            Assert.That(new TreeCracks().Frame(At(10.5, id: 4), 1, trees, posing: 4), Is.EqualTo(0), "held by the eat");
            Assert.That(new TreeCracks().Frame(At(10.5), 1, null), Is.EqualTo(0), "no trees built");
        }

        [Test]
        public void ANewRunHearsEveryTrunkAgain()
        {
            var cracks = new TreeCracks();
            var trees = Forest();
            Assert.That(cracks.Frame(At(10.5), 100, trees), Is.EqualTo(1), "late in a run");
            cracks.Clear(); // the monsters go
            Assert.That(cracks.Frame(At(10.5), 2, trees), Is.EqualTo(1), "the next run's clock starts at 0, and the trunk snaps");
        }

        [Test]
        public void SnappedTrunksAreThisFramesOnly()
        {
            var cracks = new TreeCracks();
            var trees = Forest();
            var at = At(10.5);
            at[0].z = 42;
            cracks.Frame(at, 1, trees);
            Assert.That(cracks.Snapped, Is.EqualTo(new[] { (10.0, 0.0, 42.0) }), "the trunk, with the monster's height");
            cracks.Frame(at, 2, trees);
            Assert.That(cracks.Snapped, Is.Empty, "no crack this frame: nothing left from the last");
            cracks.Frame(At(10.5), 30, null);
            Assert.That(cracks.Snapped, Is.Empty, "no trees built");
        }
    }
}
