using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>which trees shiver from the rider, how hard and for how long (TreeShakes; how it looks: Unity TreeNudgeTests)</summary>
    public class TreeShakesTests
    {
        const double Dt = 1 / 60.0;
        const int Spruce = 0, Aspen = 1;

        static BrushRider At(double x, double v = 10, string hit = "", double hitSpeed = 0) =>
            new BrushRider { X = x, Y = 0, Vx = v, LastHit = hit, HitSpeed = hitSpeed };

        static double[] Tree(double x, double y, double species = Spruce, double h = 10, double cr = 1.6) =>
            new[] { species, x, y, 0, h, cr };

        sealed class NoPuffs : IPuffSink
        {
            public void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind) { }
            public void Commit() { }
        }

        /// <summary>a frame as TreeSnowShed runs it: the brush finds the crown, the trees shake</summary>
        sealed class Ride
        {
            public readonly TreeShakes Shakes = new TreeShakes();
            readonly FlatForest forest;
            readonly TreeBrush brush;

            public Ride(double load, params double[][] trees)
            {
                forest = new FlatForest(trees);
                brush = new TreeBrush(forest, new NoPuffs(), new TreeSnowDay { Load = load }, FlatForest.Seeded(1));
            }

            public void Step(BrushRider r, double dt = Dt, bool active = true)
            {
                brush.Update(r, dt, active);
                Shakes.Step(r, dt, active, brush.Touched, forest);
            }

            /// <summary>east from x0 at v m/s for t s; the biggest shiver seen</summary>
            public double Go(double x0, double v, double t, bool active = true)
            {
                double most = 0;
                for (int i = 0; i * Dt < t; i++)
                {
                    Step(At(x0 + v * i * Dt, v), Dt, active);
                    for (int k = 0; k < Shakes.Count; k++) most = Math.Max(most, Shakes[k].Amp);
                }
                return most;
            }
        }

        [Test]
        public void ATouchedTreeShivers()
        {
            var ride = new Ride(0.6, Tree(0, 1.2));
            Assert.That(ride.Go(-3, 12, 0.4), Is.GreaterThan(0.4), "seen while he is beside it");
            var s = ride.Shakes[0];
            Assert.That((s.X, s.Y), Is.EqualTo((0.0, 1.2)));
            Assert.That(s.At, Is.InRange(0, 2), "round where he touched it");
            Assert.That(s.DirX, Is.GreaterThan(0), "pushed the way he goes");
            Assert.That(s.DirY, Is.GreaterThan(0), "and off his side");
            Assert.That(s.All, Is.Zero, "a brush is not a blow to the trunk");
            ride.Go(5, 12, 2.5);
            Assert.That(ride.Shakes.Count, Is.Zero, "and it settles");
        }

        [Test]
        public void ABareTreeShiversToo()
        {
            Assert.That(new Ride(0, Tree(0, 1.2)).Go(-3, 12, 0.4), Is.GreaterThan(0.4), "a day with no snow on the trees");
            var ride = new Ride(0.6, Tree(0, 0.5));
            ride.Step(At(0, 6, "wall", 8)); // all its snow is down
            ride.Go(-50, 1, 4);
            Assert.That(ride.Shakes.Count, Is.Zero);
            Assert.That(ride.Go(-3, 12, 0.4), Is.GreaterThan(0.4), "one he hit before");
        }

        [Test]
        public void ATreeHePassesWithoutTouchingStandsStill() => Assert.That(new Ride(0.6, Tree(0, 3)).Go(-3, 12, 0.6), Is.Zero);

        [Test]
        public void RidingOnThroughATreeDoesNotRestartIt()
        {
            var ride = new Ride(0.6, Tree(0, 1.2));
            double time = 0, amp = 0;
            for (int i = 0; i < 40; i++)
            {
                ride.Step(At(-3 + 10 * i * Dt));
                if (ride.Shakes.Count == 0) continue;
                Assert.That(ride.Shakes.Count, Is.EqualTo(1));
                Assert.That(ride.Shakes[0].Time, Is.EqualTo(time + Dt).Within(1e-9), "the swing runs on");
                Assert.That(Math.Abs(ride.Shakes[0].Amp - amp), Is.LessThan(0.35), "with no jump in size");
                (time, amp) = (ride.Shakes[0].Time, ride.Shakes[0].Amp);
            }
            Assert.That(time, Is.GreaterThan(0.2));
        }

        [Test]
        public void CrownsThatOverlapKeepTheirOwnShivers()
        {
            var forest = new FlatForest(Tree(0, 1), Tree(1, -1));
            var shakes = new TreeShakes();
            CrownHit a = new CrownHit(), b = new CrownHit();
            a.Set(0, 1, 0, 10, 1.6, Spruce, 0.8, 1, 1.5);
            b.Set(1, -1, 0, 10, 1.6, Spruce, 0.8, 1, 1.5);
            for (int i = 0; i < 20; i++) shakes.Step(At(0.5), Dt, true, i % 2 == 0 ? a : b, forest);
            Assert.That(shakes.Count, Is.EqualTo(2));
            Assert.That(shakes[0].Time, Is.EqualTo(20 * Dt).Within(1e-9), "the deepest crown changing each frame restarts neither");
            Assert.That(shakes[1].Time, Is.EqualTo(19 * Dt).Within(1e-9));
        }

        [TestCase("wall", Spruce)]
        [TestCase("graze", Spruce)]
        [TestCase("graze", Aspen)]
        public void ATrunkHitShakesTheWholeTree(string hit, int species)
        {
            var ride = new Ride(0, Tree(0, 0.5, species));
            ride.Step(At(0, 6, hit, 6));
            for (int i = 0; i < 10; i++) ride.Step(At(0, 1));
            Assert.That(ride.Shakes.Count, Is.EqualTo(1));
            Assert.That(ride.Shakes[0].All, Is.GreaterThan(0.9), "top to bottom");
            Assert.That(ride.Shakes[0].Amp, Is.GreaterThan(0.4));
        }

        [TestCase("ramp", 6)]
        [TestCase("wall", 0.5)]
        public void OtherHitsShakeNoTree(string hit, double speed)
        {
            var ride = new Ride(0, Tree(0, 0.5, Aspen));
            ride.Step(At(0, 0.5, hit, speed));
            Assert.That(ride.Shakes.Count, Is.Zero);
        }

        [Test]
        public void AStandingRiderShakesNothing() => Assert.That(new Ride(0.6, Tree(0, 1.2)).Go(0, 0, 1), Is.Zero);

        [Test]
        public void TheWeakestMakesRoom()
        {
            var shakes = new TreeShakes();
            var forest = new FlatForest();
            var tree = new CrownHit();
            for (int i = 0; i < TreeShakes.Max; i++)
            {
                tree.Set(10 * i, 1, 0, 10, 1.6, Spruce, i == 3 ? 0 : 1, 1, 1.5);
                shakes.Step(At(10 * i, 12), 1e-4, true, tree, forest);
            }
            tree.Set(500, 1, 0, 10, 1.6, Spruce, 1, 1, 1.5);
            shakes.Step(At(500, 12), 1e-4, true, tree, forest);
            Assert.That(shakes.Count, Is.EqualTo(TreeShakes.Max));
            Assert.That(shakes[3].X, Is.EqualTo(500), "the outermost twigs' shiver went");
        }

        [Test]
        public void OffTheSnowTheTreesSettle()
        {
            var ride = new Ride(0.6, Tree(0, 1.2));
            Assert.That(ride.Go(-1, 10, 1, active: false), Is.Zero, "a lift through a crown starts nothing");
            var hit = new Ride(0.6, Tree(0, 0.5));
            hit.Step(At(0, 6, "wall", 6), active: false);
            Assert.That(hit.Shakes.Count, Is.Zero, "nor does a trunk");
            ride.Go(-3, 10, 0.4);
            double amp = ride.Shakes[0].Amp;
            ride.Go(0, 10, 0.5, active: false);
            Assert.That(ride.Shakes[0].Amp, Is.LessThan(amp));
            ride.Go(0, 10, 3, active: false);
            Assert.That(ride.Shakes.Count, Is.Zero);
        }

        [Test]
        public void AJumpStartsNoShiver()
        {
            var ride = new Ride(0.6, Tree(0, 1.2));
            ride.Step(At(-200, 15));
            ride.Step(At(200, 15));
            Assert.That(ride.Shakes.Count, Is.Zero, "the trees between are not touched");
        }

        [Test]
        public void ANaNNeverReachesTheTrees()
        {
            var shakes = new TreeShakes();
            var forest = new FlatForest(Tree(0, 1.2));
            var tree = new CrownHit();
            tree.Set(0, 1.2, 0, 10, 1.6, Spruce, 1, 1, 1.5);
            shakes.Step(At(double.NaN), Dt, true, tree, forest);
            shakes.Step(At(0, double.PositiveInfinity), Dt, true, tree, forest);
            shakes.Step(At(0, 5, "wall", double.NaN), Dt, true, null, forest);
            Assert.That(shakes.Count, Is.Zero);
        }

        [Test]
        public void ThePauseHoldsTheShiver()
        {
            var ride = new Ride(0.6, Tree(0, 1.2));
            ride.Go(-3, 10, 0.4);
            var was = ride.Shakes[0];
            for (int i = 0; i < 600; i++) ride.Step(At(1), 0);
            Assert.That((ride.Shakes[0].Time, ride.Shakes[0].Amp), Is.EqualTo((was.Time, was.Amp)));
        }
    }
}
