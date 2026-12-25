using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Roads;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>a bridge as drawn is the deck the rider rides and the railings that stop them</summary>
    public sealed class BridgeKitTests
    {
        static readonly Deck[] Decks =
        {
            new Deck { ax = 10, ay = -20, az = 50, bx = 34, by = 12, bz = 54, hw = 5 },
            new Deck { ax = 10, ay = -20, az = 50, bx = 10, by = -17, bz = 50, hw = 3 },
            new Deck { ax = 0, ay = 0, az = 50, bx = -60, by = 1, bz = 44, hw = 2 },
        };

        static Surface Made(BuiltMesh m, int i) => (Surface)((int)Math.Round(m.Col[i].a * 255) / 2);

        [Test]
        public void TheDeckIsTheOneRiddenAndNothingPassesTheRailings([Values] bool road)
        {
            foreach (var d in Decks)
            {
                var m = new BuiltMesh();
                BridgeKit.Add(m, d, road);
                BuiltTests.Sound(m, $"a {d.bx - d.ax} by {d.by - d.ay} bridge");
                double dx = d.bx - d.ax, dy = d.by - d.ay, dz = d.bz - d.az, plan = Math.Sqrt(dx * dx + dy * dy);
                double length = Math.Sqrt(plan * plan + dz * dz);
                double snow = double.MinValue, high = double.MinValue, wide = 0, far = 0;
                for (int i = 0; i < m.Pos.Count; i++)
                {
                    double x = m.Pos[i].X - d.ax, y = m.Pos[i].Z - d.ay, z = m.Pos[i].Y - d.az;
                    double plumb = (x * dx + y * dy) / plan, along = (plumb * plan + z * dz) / length;
                    double over = (z * plan - plumb * dz) / length;
                    if (Made(m, i) == Surface.Snow) snow = Math.Max(snow, over);
                    high = Math.Max(high, over);
                    wide = Math.Max(wide, Math.Abs(x * dy - y * dx) / plan);
                    far = Math.Max(far, Math.Abs(along - length / 2));
                }
                Assert.That(snow, Is.EqualTo(0).Within(1e-3), "the snow on the deck is where the board is");
                Assert.That(high, Is.EqualTo(BridgeKit.RailHigh + 0.06).Within(1e-3), "the top rail");
                Assert.That(wide, Is.EqualTo(d.hw).Within(1e-3));
                Assert.That(far, Is.EqualTo(length / 2 + 2).Within(1e-3), "how far it bites into the banks");
            }
        }

        [Test]
        public void ARoadsBridgeIsConcreteAndARunsIsTimber([Values] bool road)
        {
            var m = new BuiltMesh();
            BridgeKit.Add(m, Decks[0], road);
            var made = Enumerable.Range(0, m.Pos.Count).Select(i => Made(m, i)).Distinct().ToList();
            Assert.That(made, Does.Contain(Surface.Timber).And.Contain(Surface.Snow));
            Assert.That(made.Contains(Surface.Concrete), Is.EqualTo(road));
        }

        [Test]
        public void ABridgeOfNoLengthDrawsNothing()
        {
            var m = new BuiltMesh();
            Assert.That(BridgeKit.Add(m, new Deck { ax = 5, ay = 5, az = 1, bx = 5, by = 5, bz = 1, hw = 3 }, true), Is.False);
            Assert.That(m.Pos, Is.Empty);
        }
    }
}
