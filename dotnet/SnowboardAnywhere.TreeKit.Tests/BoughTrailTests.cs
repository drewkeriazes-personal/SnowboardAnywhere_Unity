using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>the rider's last two seconds, for the boughs brushed to swing back from (BoughTrail; the swing: Unity TreeNudgeTests)</summary>
    public class BoughTrailTests
    {
        static BrushRider At(double x, double y = 0, double vx = 15) => new BrushRider { X = x, Y = y, Vx = vx, LastHit = "" };

        /// <summary>rides east at v m/s for t s</summary>
        static BoughTrail Ride(double t, double dt, double v = 15)
        {
            var trail = new BoughTrail();
            for (int i = 0; i <= (int)Math.Round(t / dt); i++) trail.Step(At(i * dt * v, 0, v), dt, true);
            return trail;
        }

        [TestCase(20)]
        [TestCase(60)]
        [TestCase(240)]
        public void TheTrailSpansTheSwingAtAnyFrameRate(int fps)
        {
            var trail = Ride(3, 1.0 / fps);
            Assert.That(trail.Count, Is.InRange(5, BoughTrail.Max));
            Assert.That(trail[0].Age, Is.Zero, "the body itself");
            Assert.That(trail[0].X, Is.EqualTo(45).Within(1e-9));
            Assert.That(trail[0].Z, Is.EqualTo(0.9), "the body's middle, not the board");
            Assert.That(trail[trail.Count - 1].Age, Is.InRange(1.55, BoughTrail.Settled + 1e-9), "back to where the boughs are still");
            for (int i = 0; i < trail.Count; i++)
                Assert.That(trail[i].X, Is.EqualTo(45 - 15 * trail[i].Age).Within(1e-6), $"point {i} where the rider was at its age");
        }

        [Test]
        public void AJumpStartsTheTrailOver()
        {
            var trail = Ride(2, 1 / 60.0);
            trail.Step(At(500), 1 / 60.0, true);
            Assert.That(trail.Count, Is.EqualTo(1), "a restart leaves no line of pushed boughs behind it");
            Assert.That(trail[0].X, Is.EqualTo(500));
            // a slow frame at speed is no jump
            trail.Step(At(500 + 15 * 0.4), 0.4, true);
            Assert.That(trail.Count, Is.EqualTo(2));
        }

        [Test]
        public void OffTheSnowTheBoughsSettle()
        {
            var trail = Ride(2, 1 / 60.0);
            int before = trail.Count;
            trail.Step(At(31), 1 / 60.0, false);
            Assert.That(trail.Count, Is.InRange(before - 1, before), "still swinging");
            Assert.That(trail[0].X, Is.EqualTo(30).Within(1e-9), "the lift adds nothing");
            for (int i = 0; i < 110; i++) trail.Step(At(31), 1 / 60.0, false);
            Assert.That(trail.Count, Is.Zero, "settled");
        }

        [Test]
        public void ANaNNeverReachesTheTrail()
        {
            var trail = Ride(1, 1 / 60.0);
            trail.Step(At(double.NaN), 1 / 60.0, true);
            trail.Step(At(15, 0, double.PositiveInfinity), 1 / 60.0, true);
            for (int i = 0; i < trail.Count; i++)
                Assert.That(double.IsFinite(trail[i].X + trail[i].Push + trail[i].DirX + trail[i].Age), $"point {i}");
        }

        [Test]
        public void ThePauseHoldsTheTrail()
        {
            var trail = Ride(1, 1 / 60.0);
            int count = trail.Count;
            double age = trail[count - 1].Age;
            for (int i = 0; i < 600; i++) trail.Step(At(15), 0, true);
            Assert.That((trail.Count, trail[count - 1].Age), Is.EqualTo((count, age)));
        }

        [Test]
        public void AStandingRiderStillHoldsTheBoughsAside()
        {
            var trail = new BoughTrail();
            for (int i = 0; i < 300; i++) trail.Step(At(3, 4, 0), 1 / 60.0, true);
            Assert.That(trail[0].Push, Is.EqualTo(0.35).Within(1e-9));
            Assert.That((trail[0].DirX, trail[0].DirY), Is.EqualTo((0.0, 0.0)), "aside, not along");
            Assert.That(Ride(1, 1 / 60.0)[0].Push, Is.EqualTo(1).Within(1e-9), "the full push at speed");
        }
    }
}
