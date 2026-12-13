using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>The restart hold against TS states/RidingState.ts: 0.6 s held fires once, the ring's fill, a let go and a reset.</summary>
    public class RestartHoldTests
    {
        const double Dt = 1 / 60.0;

        static int Frames(RestartHold h, int n, bool down)
        {
            int fired = 0;
            for (int i = 0; i < n; i++) if (h.Tick(Dt, down)) fired++;
            return fired;
        }

        [Test]
        public void ATapDoesNothingAndAHoldFiresOnce()
        {
            var h = new RestartHold();
            Assert.AreEqual(0, Frames(h, 20, true), "a third of a second");
            Assert.AreEqual(0, Frames(h, 1, false));
            Assert.AreEqual(0, Frames(h, 35, true), "a fresh hold, 0.58 s");
            Assert.AreEqual(1, Frames(h, 2, true), "0.6 s");
            Assert.AreEqual(0, Frames(h, 120, true), "held on: once per hold");
            Assert.AreEqual(0, Frames(h, 1, false));
            Assert.AreEqual(1, Frames(h, 37, true), "let go and held again");
        }

        [Test]
        public void TheRingShowsAfterAMomentAndHidesOnceFired()
        {
            var h = new RestartHold();
            Assert.IsNull(h.Fill);
            h.Tick(0.05, true);
            Assert.IsNull(h.Fill, "not for the first 0.05 s");
            h.Tick(0.25, true);
            Assert.AreEqual(0.5, h.Fill.Value, 1e-9, "half way at 0.3 s");
            h.Tick(0, true);
            Assert.AreEqual(0.5, h.Fill.Value, 1e-9, "dt 0 adds nothing");
            Assert.IsTrue(h.Tick(0.3, true));
            Assert.IsNull(h.Fill, "hidden once fired");
        }

        [Test]
        public void AResetStartsTheHoldAgain()
        {
            var h = new RestartHold();
            Assert.AreEqual(0, Frames(h, 30, true));
            h.Reset();
            Assert.IsNull(h.Fill);
            Assert.AreEqual(0, Frames(h, 30, true), "0.5 s after the reset, not 1 s in all");
        }
    }
}
