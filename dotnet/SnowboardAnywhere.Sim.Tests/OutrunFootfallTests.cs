using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A monster's footfall flag and its event last until the frame has drawn and heard them, over any number of steps.</summary>
    public class OutrunFootfallTests
    {
        [Test]
        public void AFootfallLastsUntilTheFrameHasReadItEvenAfterTheCatch()
        {
            var ground = new FnGround((x, y) => 0, (x, y, o) => { o[0] = 0; o[1] = 0; o[2] = 1; });
            var sim = new Outrun(ground, BoundaryCheckTests.resort(), "test", new YetiEggCheckTests.NoLifts(), null);
            var rider = new Rider(ground, null);
            sim.startChase(new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless }, rider, 45);
            void Step() { sim.step(rider); sim.update(Tuning.Step, rider, null); }
            int steps = 0;
            while (!sim.monsters[0].footfall && steps++ < 1200) Step();
            Assert.True(sim.monsters[0].footfall, "a foot came down while it ran at the rider");
            Step();
            Assert.True(sim.monsters[0].footfall, "a second step in the same frame does not wipe it");
            Assert.That(sim.events, Has.Exactly(1).Matches<OutrunEvent>(e => e.kind == OutrunEventKind.footfall), "nor its sound");
            sim.phase = OutrunPhase.caught; // the chase stops here
            sim.clearNews();
            Assert.False(sim.monsters[0].footfall, "the next frame it is not still coming down");
            Assert.That(sim.events, Is.Empty);
            Step();
            Assert.False(sim.monsters[0].footfall, "caught, no more feet");
        }

        /// <summary>a sixtieth of a second of its speed at any step length, as TS's one frame at 60 fps</summary>
        [Test]
        public void OutOfSightPastTheLastCrumbItStandsAFrameAheadOfIt()
        {
            var ground = new FnGround((x, y) => 0, (x, y, o) => { o[0] = 0; o[1] = 0; o[2] = 1; });
            var sim = new Outrun(ground, BoundaryCheckTests.resort(), "test", new YetiEggCheckTests.NoLifts(), null);
            var rider = new Rider(ground, null);
            sim.startChase(new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless }, rider, 45);
            var monster = sim.monsters[0];
            (double x, double y) crumb = (rider.X, rider.Y);
            // until it is there: kept waiting it loses patience and runs straight at him
            for (int i = 0; i < 2400 && monster.x >= crumb.x; i++)
            {
                rider.X = monster.x - 100; // no crumbs from there, and too far off to be seen
                sim.update(Tuning.Step, rider, null);
            }
            Assert.That(monster.mode, Is.EqualTo(MonsterMode.trail));
            Assert.That(monster.y, Is.EqualTo(crumb.y).Within(1e-9));
            Assert.That(crumb.x - monster.x, Is.EqualTo(monster.speed / 60).Within(1e-9));
        }
    }
}
