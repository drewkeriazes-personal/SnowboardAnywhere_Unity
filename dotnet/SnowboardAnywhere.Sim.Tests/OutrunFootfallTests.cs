using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A monster's footfall flag lasts the frame its foot came down, also once the chase stops stepping it.</summary>
    public class OutrunFootfallTests
    {
        [Test]
        public void AFootfallLastsOneFrameEvenAfterTheCatch()
        {
            var ground = new FnGround((x, y) => 0, (x, y, o) => { o[0] = 0; o[1] = 0; o[2] = 1; });
            var sim = new Outrun(ground, BoundaryCheckTests.resort(), "test", new YetiEggCheckTests.NoLifts(), null);
            var rider = new Rider(ground, null);
            sim.startChase(new OutrunConfig { difficulty = OutrunDifficulty.chill, escape = Escape.endless }, rider, 45);
            const double dt = 1.0 / 60;
            int frames = 0;
            while (!sim.monsters[0].footfall && frames++ < 600) { sim.step(rider); sim.update(dt, rider, null); }
            Assert.True(sim.monsters[0].footfall, "a foot came down while it ran at the rider");
            sim.phase = OutrunPhase.caught; // the steps stop here
            sim.update(dt, rider, null);
            Assert.False(sim.monsters[0].footfall, "the next frame it is not still coming down");
        }
    }
}
