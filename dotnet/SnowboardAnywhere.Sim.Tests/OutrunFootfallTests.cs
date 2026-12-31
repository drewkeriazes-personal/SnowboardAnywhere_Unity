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
    }
}
