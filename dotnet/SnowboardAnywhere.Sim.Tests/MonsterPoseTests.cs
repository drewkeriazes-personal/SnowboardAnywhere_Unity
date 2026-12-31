using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>What a monster is drawn from between two of its steps, and a slow one's heading at the step's length.</summary>
    public class MonsterPoseTests
    {
        static readonly FnGround Snow = new FnGround((x, y) => 0, (x, y, o) => { o[0] = 0; o[1] = 0; o[2] = 1; });
        Outrun _sim;
        Rider _rider;

        [SetUp]
        public void Chase()
        {
            _sim = new Outrun(Snow, BoundaryCheckTests.resort(), "test", new YetiEggCheckTests.NoLifts(), null) { seed = 3 };
            _rider = new Rider(Snow, null);
            _sim.startChase(new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless }, _rider, 45);
        }

        MonsterState M => _sim.monsters[0];
        void Step() => _sim.update(Tuning.Step, _rider, null);

        [Test]
        public void DrawnBetweenItsLastTwoSteps()
        {
            var at = M.poseAt(0.3);
            Assert.That((at.x, at.y, at.z), Is.EqualTo((M.x, M.y, M.z)), "just woken: nowhere to come from");
            for (int i = 0; i < 240; i++) Step();
            double x = M.x, y = M.y;
            Step();
            Assert.That(Geom2D.Length(M.x - x, M.y - y), Is.GreaterThan(0.01), "it runs");
            at = M.poseAt(0.5);
            Assert.That(at.x, Is.EqualTo((x + M.x) / 2).Within(1e-9));
            Assert.That(at.y, Is.EqualTo((y + M.y) / 2).Within(1e-9));
            at = M.poseAt(1);
            Assert.That((at.x, at.y, at.heading, at.phase), Is.EqualTo((M.x, M.y, M.heading, M.phase)), "the sim's own, to the bit");
        }

        [Test]
        public void TheGaitOnlyRunsForward()
        {
            double was;
            int steps = 0;
            do { was = M.phase; Step(); } while (M.phase >= was && steps++ < 2000);
            Assert.That(M.phase, Is.LessThan(was), "a stride ended");
            double drawn = M.poseAt(0.5).phase;
            Assert.That(drawn > was || drawn < M.phase, $"between {was} and {M.phase}, through the stride's end: {drawn}");
        }

        [Test]
        public void TheHeadingTurnsTheShortWayAndDoesNotSpinThroughAJump()
        {
            Step();
            M.heading = Math.PI - 0.1;
            _sim.phase = OutrunPhase.caught; // its steps now only keep the pose
            Step();
            M.heading = -Math.PI + 0.1;
            Assert.That(Math.Cos(M.poseAt(0.5).heading), Is.EqualTo(-1).Within(1e-9), "through south, not round by north");
            M.heading = 0;
            Assert.That(M.poseAt(0.5).heading, Is.Zero, "a jump is not blended");
        }

        [Test]
        public void CaughtItIsDrawnStandingStill()
        {
            for (int i = 0; i < 240; i++) Step();
            _sim.phase = OutrunPhase.caught;
            Step();
            var at = M.poseAt(0.5);
            Assert.That((at.x, at.y, at.z), Is.EqualTo((M.x, M.y, M.z)));
        }

        /// <summary>5 m/s along its trail is under 0.05 m a step, TS's per-frame limit for turning</summary>
        [Test]
        public void ASlowMonsterFacesWhereItRuns()
        {
            _rider.Y = 200; // out of its sight: it keeps to the trail
            M.speed = 5;
            M.heading = 2;
            double x = M.x, y = M.y;
            Step();
            Assert.That(M.mode, Is.EqualTo(MonsterMode.trail));
            Assert.That(Geom2D.Length(M.x - x, M.y - y), Is.LessThan(0.05).And.GreaterThan(3 * Tuning.Step), "a slow step");
            Assert.That(M.heading, Is.EqualTo(Math.Atan2(M.x - x, M.y - y)).Within(1e-9));
        }
    }
}
