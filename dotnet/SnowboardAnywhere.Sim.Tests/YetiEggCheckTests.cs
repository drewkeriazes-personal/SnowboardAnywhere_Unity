using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The other half of the TS out of bounds check (game/tools/boundarycheck.mjs, FEAT-305): its 11 yeti egg and Outrun
    /// spawn checks, on BoundaryCheckTests' made-up resort. With the odds at 1 a crossing wakes the yeti once, with the
    /// toast word for word, behind the rider and chasing; no second wake inside the cooldown; the egg ends cleanly (a
    /// teleport, a real Outrun start, left behind) and keeps no Outrun best; odds 0 never wakes it; and from a standstill
    /// below a crest the yeti spawns on this side of it.
    /// </summary>
    public class YetiEggCheckTests
    {
        static readonly double tan = Math.Tan(20 * Math.PI / 180);

        internal sealed class NoLifts : ILiftNetwork
        {
            public LiftLine nearestBoardable(double x, double y, double maxDist = double.PositiveInfinity) => null;
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) => new LiftLine[0];
            public double rideLength(LiftLine l) => 0;
            public Vec3 seatAt(LiftLine l, double up, Vec3 o) => o;
        }

        static void check(bool ok, string what)
        {
            TestContext.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            Assert.That(ok, what);
        }

        [Test]
        public void EggWakesChasesAndEnds()
        {
            var features = BoundaryCheckTests.resort();
            var b = Boundary.fromFeatures(features, BoundaryCheckTests.bounds);
            var ground = new FnGround((x, y) => tan * y, (x, y, o) => { double k = 1 / DetMath.hypot(tan, 1); o[0] = 0; o[1] = -tan * k; o[2] = k; });
            var store = new MemorySaveStore();
            var toasts = new List<string>();
            int puffs = 0;
            YetiEgg egg(double odds)
            {
                var e = new YetiEgg(new Outrun(ground, features, "test", new NoLifts(), store), new OutOfBounds(b, odds));
                e.onWake = toasts.Add;
                e.onEnd = (sim, gaveUp) => puffs += sim.monsters.Count;
                return e;
            }
            var rider = new Rider(ground, null) { X = 0, Y = 560, Vy = 12, Speed = 12 };
            int views(YetiEgg e) => e.on ? e.sim.monsters.Count : 0; // world.monsters draws the sim's monsters while it is out
            const double dt = 1.0 / 60;
            void ride(YetiEgg e, double secs, bool outrun = false)
            {
                for (int i = 0; i < secs * 60; i++)
                {
                    rider.Y += rider.Vy / 60; rider.Z = tan * rider.Y;
                    e.sim.step(rider); e.sim.step(rider); // the rider's two 1/120 s steps
                    e.update(rider, dt, outrun, false, false);
                    e.step(rider, dt, false);
                }
            }

            var egg1 = egg(1);
            ride(egg1, 10); // 120 m: over the rope at about y 660
            check(toasts.Count == 1 && toasts[0] == YetiEgg.OOB_TOAST && YetiEgg.OOB_TOAST == "Bad boy, that's out of bounds.", $"one toast: \"{toasts.FirstOrDefault()}\"");
            check(egg1.wakes == 1 && egg1.on && views(egg1) == 1, $"the yeti woke once and is drawn ({egg1.wakes} wakes, {views(egg1)} view)");
            var m = egg1.sim.monsters[0];
            check(egg1.sim.phase == OutrunPhase.chase && m.y < rider.Y && m.speed > 3, $"it chases from behind ({rider.Y - m.y:F0} m back at {m.speed:F1} m/s)");
            ride(egg1, 1);
            rider.Y = 600; egg1.update(rider, dt, false, false, false); egg1.moved(); ride(egg1, 6); // back in, out again inside the cooldown (a map teleport ends this yeti)
            check(toasts.Count == 1 && egg1.wakes == 1, "crossing again inside the cooldown: no second toast or yeti");
            check(!egg1.on && views(egg1) == 0 && puffs > 0, "a teleport ends the chase in a puff of snow");

            var egg2 = egg(1);
            rider.Y = 560; egg2.update(rider, dt, false, false, false);
            ride(egg2, 10);
            check(egg2.on, "a second session wakes it again");
            ride(egg2, 1, true);
            check(!egg2.on && views(egg2) == 0, "a real Outrun starting ends the egg chase");

            var egg3 = egg(1);
            rider.Y = 560; rider.Vy = 30; egg3.update(rider, dt, false, false, false);
            ride(egg3, 60);
            check(egg3.wakes == 1 && !egg3.on, "left far behind (30 m/s), it gives up");
            check(!store.items.Keys.Any(k => k.StartsWith("outrun:")), "no Outrun best score written");

            var egg4 = egg(1);
            rider.Y = 560; rider.Vy = 12; egg4.update(rider, dt, false, false, false); ride(egg4, 10);
            check(egg4.on, "out again");
            egg4.step(rider, Tuning.Step, true);
            check(!egg4.on, "carried off on a lift mid-frame, it ends on that step");

            var egg0 = egg(0);
            rider.Y = 560; rider.Vy = 12; egg0.update(rider, dt, false, false, false); ride(egg0, 10);
            check(egg0.wakes == 0 && egg0.last != Crossed.hit, "?yetiodds=0: never");
        }

        [Test]
        public void SpawnsThisSideOfACrest()
        {
            // a standstill below a crest 30 m uphill: at 45 m the yeti would be hidden behind it
            Func<double, double, double> crest = (x, y) => y < 30 ? Math.Max(0, y) * 0.5 : 15 - (y - 30);
            var ground = new FnGround(crest, (x, y, o) => { double k = 1 / DetMath.hypot(0.5, 1); o[0] = 0; o[1] = -0.5 * k; o[2] = k; });
            var sim = new Outrun(ground, BoundaryCheckTests.resort(), "test", new NoLifts(), null);
            var r = new Rider(ground, null);
            sim.startChase(new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless }, r, 45);
            var m = sim.monsters[0];
            double d = DetMath.hypot(m.x - r.X, m.y - r.Y);
            check(m.y > 0 && d >= 19 && d <= 31, $"standing below a crest, the yeti starts uphill on this side of it ({d:F0} m away, not 45)");
        }
    }
}
