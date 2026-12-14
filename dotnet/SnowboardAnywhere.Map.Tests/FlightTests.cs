using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The flight down to a drop zone: fly, wait for the ground, land behind the spot, wait again, drop.</summary>
    public sealed class FlightTests
    {
        const double Dt = 1 / 60.0;

        /// <summary>frames until the phase changes, the steps seen</summary>
        static List<FlightStep> Until(MountainOrbit o, FlightPhase phase, int max = 2000)
        {
            var steps = new List<FlightStep>();
            for (int i = 0; i < max && o.Flight.Phase != phase; i++) steps.Add(o.Fly(Dt));
            Assert.AreEqual(phase, o.Flight.Phase, $"reached {phase} in {max} frames");
            return steps;
        }

        [Test]
        public void FlyThenWaitThenLandThenWaitThenDrop()
        {
            var host = new FakeMountain();
            var zone = FakeMountain.Zone("Peak", 500, 800, 1200);
            var o = host.Orbit(zone);
            o.Pick(zone);
            var f = o.Flight;
            Assert.AreEqual((FlightPhase.Fly, zone), (f.Phase, f.Zone));
            CollectionAssert.AreEqual(new[] { 500.0, 800, 0 }, f.Spot, "the zone until the spot is found");
            Assert.That(Until(o, FlightPhase.Wait), Is.All.EqualTo(FlightStep.Moved));
            Assert.AreEqual((0.0, 0), (f.T, f.Quiet), "the wait starts afresh");
            var hover = host.Placed[host.Placed.Count - 1];
            Assert.AreEqual(f.To.X, hover.X, 1e-6, "ends hovering over the zone");
            Assert.AreEqual(f.To.Y, hover.Y, 1e-6); Assert.AreEqual(f.To.Z, hover.Z, 1e-6);

            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt));
            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt));
            Assert.AreEqual(0, host.SpotCalls, "two quiet frames are not enough");
            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt), "the third finds the spot");
            Assert.AreEqual((FlightPhase.Land, 0.0, 1.2, 1), (f.Phase, f.T, f.Duration, host.SpotCalls));
            CollectionAssert.AreEqual(host.SpotAt, f.Spot);
            double h = host.SpotAt[2];
            Assert.AreEqual(host.SpotAt[0] - Math.Sin(h) * 5.5, f.To.X, 1e-9, "5.5 m behind the spot");
            Assert.AreEqual(host.SpotAt[1] - Math.Cos(h) * 5.5, f.To.Y, 1e-9);
            Assert.AreEqual(1000 + 4.2, f.To.Z, 1e-9, "4.2 m over the snow");
            Assert.AreEqual(Math.Atan2(1.2 - 4.2, 5.5), f.To.Pitch, 1e-12, "looking at the rider");

            Assert.That(Until(o, FlightPhase.Settle), Is.All.EqualTo(FlightStep.Moved));
            Assert.AreEqual((0.0, 0), (f.T, f.Quiet), "the second wait starts afresh");
            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt));
            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt));
            Assert.AreEqual(FlightStep.Landed, o.Fly(Dt), "the third quiet frame drops the rider");
            Assert.AreSame(f, o.Flight, "the flight is left for the view to end");
            Assert.AreEqual(1, host.SpotCalls, "the spot is found once");
        }

        [Test]
        public void TheFlightArcsUpMidway()
        {
            var host = new FakeMountain();
            var zone = FakeMountain.Zone("Peak", 0, 3000, 1000);
            var o = host.Orbit(zone);
            o.Pick(zone);
            var f = o.Flight;
            double half = f.Duration / 2;
            o.Fly(half);
            var p = host.Placed[host.Placed.Count - 1];
            double ground = Math.Sqrt((f.To.X - f.From.X) * (f.To.X - f.From.X) + (f.To.Y - f.From.Y) * (f.To.Y - f.From.Y));
            Assert.AreEqual((f.From.Y + f.To.Y) / 2, p.Y, 1e-6, "halfway along");
            Assert.AreEqual((f.From.Z + f.To.Z) / 2 + 0.12 * ground, p.Z, 1e-6, "12% of the ground distance up");
        }

        [Test]
        public void FlightTimeIsClamped()
        {
            var host = new FakeMountain();
            var near = FakeMountain.Zone("Near", 0, 0);
            var o = host.Orbit(near);
            host.Camera = o.PoseAt(0, 0, 1000, 220, o.Yaw, -0.95);
            o.Pick(near);
            Assert.AreEqual(1.6, o.Flight.Duration, 1e-9, "at least 1.6 s");
            host.Camera = new CameraPose { X = 0, Y = -1e6, Z = 4000 };
            o.Pick(near);
            Assert.AreEqual(3.5, o.Flight.Duration, 1e-9, "at most 3.5 s");
        }

        [Test]
        public void FlightTurnsTheShortWay()
        {
            var host = new FakeMountain();
            var zone = FakeMountain.Zone("Z", 0, 0);
            var o = host.Orbit(zone);
            host.Camera = new CameraPose { X = 0, Y = -3000, Z = 4000, Yaw = 3.0, Pitch = -0.7 };
            o.Yaw = -3.0;
            o.Pick(zone);
            o.Fly(o.Flight.Duration / 2);
            Assert.Greater(host.Placed[host.Placed.Count - 1].Yaw, 3.0, "through pi, not back through 0");
        }

        [Test]
        public void BusyResetsTheQuietCount()
        {
            var host = new FakeMountain();
            var zone = FakeMountain.Zone("Z", 0, 0);
            var o = host.Orbit(zone);
            o.Pick(zone);
            Until(o, FlightPhase.Wait);
            o.Fly(Dt); o.Fly(Dt);
            Assert.AreEqual(2, o.Flight.Quiet);
            host.IsBusy = true;
            Assert.AreEqual(FlightStep.Waiting, o.Fly(Dt));
            Assert.AreEqual(0, o.Flight.Quiet, "streaming again: start the count over");
            host.IsBusy = false;
            o.Fly(Dt); o.Fly(Dt);
            Assert.AreEqual(FlightPhase.Wait, o.Flight.Phase);
            o.Fly(Dt);
            Assert.AreEqual(FlightPhase.Land, o.Flight.Phase);
        }

        [Test]
        public void GivesUpWaitingAfterEightSeconds()
        {
            var host = new FakeMountain { IsBusy = true };
            var zone = FakeMountain.Zone("Z", 0, 0);
            var o = host.Orbit(zone);
            o.Pick(zone);
            Until(o, FlightPhase.Wait);
            Assert.AreEqual(FlightStep.Waiting, o.Fly(7.9));
            Assert.AreEqual(FlightPhase.Wait, o.Flight.Phase, "busy for 7.9 s: still waiting");
            o.Fly(0.2);
            Assert.AreEqual(FlightPhase.Land, o.Flight.Phase, "past 8 s it lands anyway");
            Until(o, FlightPhase.Settle);
            o.Fly(7.9);
            Assert.AreEqual(FlightStep.Landed, o.Fly(0.2), "and drops anyway");
        }

        [Test]
        public void PickMidFlightStartsANewFlight()
        {
            var host = new FakeMountain();
            var a = FakeMountain.Zone("A", 0, 0); var b = FakeMountain.Zone("B", 2000, 2000);
            var o = host.Orbit(a, b);
            o.Pick(a);
            o.Fly(0.5);
            o.Pick(b);
            Assert.AreEqual((b, FlightPhase.Fly, 0.0), (o.Flight.Zone, o.Flight.Phase, o.Flight.T));
            Assert.AreEqual(host.Camera.Y, o.Flight.From.Y, "from where the camera got to");
        }

        [Test]
        public void CancelEndsTheFlight()
        {
            var host = new FakeMountain();
            var zone = FakeMountain.Zone("Z", 0, 0);
            var o = host.Orbit(zone);
            o.Pick(zone);
            o.CancelFlight();
            Assert.IsNull(o.Flight);
        }
    }
}
