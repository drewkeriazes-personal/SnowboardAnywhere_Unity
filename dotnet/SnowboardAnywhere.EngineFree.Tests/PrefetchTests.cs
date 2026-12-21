using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The look-ahead point and the tile boxes the ride streams toward (TS sim/Prefetch.ts)</summary>
    public sealed class PrefetchTests
    {
        const double Dt = 1 / 60.0;

        static Prefetch.Box Box(double minX, double minY, double maxX, double maxY) => new Prefetch.Box(minX, minY, maxX, maxY);

        static void AreClose(Prefetch.Box want, Prefetch.Box got, string what) =>
            Assert.AreEqual(new[] { want.MinX, want.MinY, want.MaxX, want.MaxY },
                new[] { got.MinX, got.MinY, got.MaxX, got.MaxY }, what);

        /// <summary>rides east at <paramref name="speed"/> m/s for <paramref name="seconds"/>, from x = 0; the last x</summary>
        static double RideEast(Prefetch p, double speed, double seconds, double x = 0)
        {
            for (int i = 0; i < (int)System.Math.Round(seconds / Dt); i++) { x += speed * Dt; p.Update(x, 0, Dt, null); }
            return x;
        }

        [Test]
        public void FirstUpdateLooksNowhereAhead()
        {
            var p = new Prefetch();
            p.Update(100, 200, Dt, null);
            Assert.AreEqual((100.0, 200.0), (p.AheadX, p.AheadY));
            AreClose(Box(-300, -200, 500, 600), p.Boxes[0], "400 m round the focus");
            AreClose(Box(-150, -50, 350, 450), p.Boxes[1], "the corridor is the focus padded 250 m");
            Assert.AreEqual(2, p.Boxes.Count, "off a lift: no third box");
        }

        [Test]
        public void SteadyTravelLeadsThreeSeconds()
        {
            var p = new Prefetch();
            p.Update(0, 0, Dt, null);
            double x = RideEast(p, 20, 5);
            Assert.AreEqual(x + 60, p.AheadX, 0.1, "20 m/s for 3 s");
            Assert.AreEqual(0, p.AheadY, 1e-9);
            AreClose(Box(x - 250, -250, p.AheadX + 250, 250), p.Boxes[1], "the corridor runs from the focus to the point");

            // travelling west the corridor's min side is the point
            var q = new Prefetch();
            q.Update(0, 0, Dt, null);
            double w = RideEast(q, -20, 5);
            AreClose(Box(q.AheadX - 250, -250, w + 250, 250), q.Boxes[1], "either way round");
        }

        [Test]
        public void TheLeadEasesInAtFourPerSecond()
        {
            var p = new Prefetch();
            p.Update(0, 0, 0.1, null);
            p.Update(2, 0, 0.1, null); // 20 m/s, k = 0.4
            Assert.AreEqual(2 + 0.4 * 20 * 3, p.AheadX, 1e-9);
            p.Update(2 + 20 * 0.3, 0, 0.3, null); // a long frame: k = 1, the lead snaps to the measured speed
            Assert.AreEqual(8 + 20 * 3, p.AheadX, 1e-9);
        }

        [Test]
        public void ATeleportZeroesTheLead()
        {
            var p = new Prefetch();
            p.Update(0, 0, Dt, null);
            double x = RideEast(p, 20, 2);
            Assume.That(p.AheadX - x, Is.GreaterThan(40));
            p.Update(x + 1000, 0, Dt, null); // a restart or a map pick
            Assert.AreEqual(x + 1000, p.AheadX, 1e-9, "no lead after a jump");
            // just over the limit is a teleport, just under is travel
            var q = new Prefetch();
            q.Update(0, 0, 1, null);
            q.Update(121, 0, 1, null);
            Assert.AreEqual(121, q.AheadX, 1e-9);
            q.Update(240, 0, 1, null);
            Assert.AreEqual(240 + 119 * 3, q.AheadX, 1e-9);
        }

        [Test]
        public void AZeroFrameKeepsTheLead()
        {
            var p = new Prefetch();
            p.Update(0, 0, Dt, null);
            double x = RideEast(p, 20, 2);
            double lead = p.AheadX - x;
            p.Update(x + 5, 0, 0, null);
            Assert.AreEqual(x + 5 + lead, p.AheadX, 1e-9, "the velocity holds over a zero-length frame");
            p.Update(x + 5 + 20 * Dt, 0, Dt, null);
            Assert.AreEqual(lead, p.AheadX - (x + 5 + 20 * Dt), 0.01, "the zero frame's position was still taken as the last");
        }

        [Test]
        public void TheLiftTopIsKeptLoadedOnALift()
        {
            var p = new Prefetch();
            p.Update(0, 0, Dt, new[] { 3000.0, 4000.0, 2500.0 });
            Assert.AreEqual(3, p.Boxes.Count);
            AreClose(Box(2600, 3600, 3400, 4400), p.Boxes[2], "400 m round the top");
            p.Update(0, 0, Dt, null);
            Assert.AreEqual(2, p.Boxes.Count, "off the lift the top box goes");
            Assert.That(p.Boxes.Select(b => b.MaxX), Has.All.LessThan(3000));
        }
    }
}
