using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the brake and carve numbers SnowTools prints at each still (TS brakeshot.mjs, carveshot.mjs)</summary>
    public sealed class RiderReadoutTests
    {
        static Rider Moving(double vx, double vy, double boardYawDeg)
        {
            var r = new Rider(new PlaneGround(15), null);
            r.Reset(0, 0, 0);
            r.Vx = vx; r.Vy = vy; r.Speed = Math.Sqrt(vx * vx + vy * vy);
            r.BoardYaw = boardYawDeg * Math.PI / 180;
            return r;
        }

        [Test]
        public void TheBoardSwungAcrossTheTravel()
        {
            Assert.That(RiderReadout.BoardOffTravel(Moving(0, 8, 90)), Is.EqualTo(90).Within(1e-9), "across a run north");
            Assert.That(RiderReadout.BoardOffTravel(Moving(0, -8, -170)), Is.EqualTo(10).Within(1e-9), "wrapped, not -350");
        }

        [Test]
        public void BarelyMovingHasNoAngleOffTheTravel()
        {
            Assert.That(RiderReadout.BoardOffTravel(Moving(0, 0.4, 90)), Is.Null);
            Assert.That(RiderReadout.Line(Moving(0, 0.4, 90)), Does.Contain("board off travel none deg"));
        }

        [Test]
        public void TheEdgeShareStopsAtFull()
        {
            var r = Moving(0, 10, 0);
            r.Edge = -27.5 * Math.PI / 180;
            Assert.That(RiderReadout.EdgeShare(r), Is.EqualTo(0.5).Within(1e-12), "heelside counts the same");
            r.Edge = 70 * Math.PI / 180;
            Assert.That(RiderReadout.EdgeShare(r), Is.EqualTo(1));
        }

        [Test]
        public void StraightRunningReadsTheLongestRadius()
        {
            var r = Moving(0, 10, 0);
            Assert.That(r.TurnRadius, Is.EqualTo(double.PositiveInfinity), "a reset rider is not turning");
            Assert.That(RiderReadout.Radius(r), Is.EqualTo(999));
            Assert.That(RiderReadout.Line(r), Does.Contain("radius 999.0 m"));
        }
    }
}
