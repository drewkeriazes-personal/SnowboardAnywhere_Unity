using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Sprinting on foot lasts as long as the key is held (TS runs out after 4 s), and only the ground slows it: the hill,
    /// the boot sink, a scramble or a squat, each at TS's pace with stamina left.
    /// </summary>
    public class SprintTests
    {
        static readonly Input Sprint = new Input { Tuck = true, Grab = true };

        /// <summary>on foot facing up a `deg` plane</summary>
        static Rider OnFootUp(double deg, bool powder = false, JumpMode mode = JumpMode.Real)
        {
            var r = new Rider(new PlaneGround(-deg), null) { JumpMode = mode };
            r.Surface.Groomed = powder ? 0 : 1; r.Surface.Canopy = powder ? 0.6 : 0;
            r.SnowWorld.newSnow = powder ? 0.3 : 0;
            r.Reset(0, 0, 0);
            r.IsOnFoot = true;
            return r;
        }

        static void Hold(Rider r, Input input, double secs)
        {
            for (int i = 0; i < Math.Round(secs / DT); i++) r.Update(DT, input);
        }

        [TestCase(0, false, 3.6537, TestName = "The flat")]
        [TestCase(20, false, 2.5898, TestName = "A steep hill")]
        [TestCase(0, true, 1.9274, TestName = "Deep powder")]
        [TestCase(42, true, 0.6, TestName = "A scramble in powder")]
        public void ItNeverRunsOutAndOnlyTheGroundSlowsIt(double deg, bool powder, double pace)
        {
            foreach (JumpMode mode in Enum.GetValues(typeof(JumpMode)))
            {
                var r = OnFootUp(deg, powder, mode);
                Hold(r, Sprint, 3);
                double early = r.Speed;
                Hold(r, Sprint, 27);
                TestContext.WriteLine($"{mode}: {early:F4} m/s after 3 s, {r.Speed:F4} after 30 s");
                Assert.That(early, Is.EqualTo(pace).Within(5e-4), $"{mode}: the pace TS sprints at here");
                Assert.That(r.Speed, Is.EqualTo(early).Within(1e-4), $"{mode}: after 30 s");
                Assert.That(r.Sprinting, Is.True, $"{mode}: after 30 s");
            }
        }

        [Test]
        public void ASquatStillSlowsIt()
        {
            var r = OnFootUp(0);
            Hold(r, Sprint, 10);
            double upright = r.Speed;
            for (int i = 0; i < 240; i++) { r.Squat = 1; r.Update(DT, Sprint); }
            Assert.That(r.Speed, Is.EqualTo(0.4 * upright).Within(0.03 * upright));
        }

        [Test]
        public void PastTheSteepestScrambleItGetsNoGrip()
        {
            var r = OnFootUp(48);
            Hold(r, Sprint, 1);
            for (int i = 0; i < 480; i++)
            {
                r.Update(DT, Sprint);
                Assert.That((r.Sprinting, r.Crawling), Is.EqualTo((false, false)), $"step {i}");
                Assert.That(r.WalkVy, Is.LessThan(0.01), $"step {i}: no pace up the hill");
            }
            Assert.That(r.Vy, Is.LessThan(-1), "sliding back down");
        }

        [Test]
        public void ItTakesForwardAndComesBackAtOnce()
        {
            var r = OnFootUp(0);
            Hold(r, new Input { Grab = true }, 1);
            Assert.That((r.Sprinting, r.Speed), Is.EqualTo((false, 0.0)), "standing still");
            Hold(r, new Input { Brake = true, Grab = true }, 1);
            Assert.That(r.Sprinting, Is.False, "walking backward");

            Hold(r, Sprint, 20);
            double sprint = r.Speed;
            Assert.That(r.Exertion, Is.GreaterThan(0.99), "breathing hard");
            Hold(r, new Input { Tuck = true }, 1);
            Assert.That(r.Sprinting, Is.False, "let go");
            Hold(r, Sprint, 2);
            Assert.That(r.Speed, Is.EqualTo(sprint).Within(1e-3), "no wait to sprint again");
            Hold(r, new Input(), 30);
            Assert.That(r.Exertion, Is.LessThan(0.01), "the breath comes back at rest");
        }

        [Test]
        public void ItIsThereAfterStrappingOutAndAfterAReset()
        {
            var r = OnFootUp(0);
            Hold(r, Sprint, 10);
            double sprint = r.Speed;

            r.Reset(0, 0, 0);
            Assert.That((r.Sprinting, r.Exertion), Is.EqualTo((false, 0.0)), "a reset clears it");
            r.StrapState = StrapState.Off;
            Hold(r, new Input(), Tuning.UnstrapTime + 0.1);
            Assert.That(r.IsOnFoot, Is.True, "strapped out");
            Hold(r, Sprint, 10);
            Assert.That(r.Speed, Is.EqualTo(sprint).Within(1e-6));
        }
    }
}
