using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Lifts.Tests
{
    /// <summary>
    /// Every lift of a pack boarded, ridden and stepped off at 60 fps on the ride's fixed clock, beside a second rider on the
    /// lift stepped once a frame (as TS steps it): the same ride but for rounding on the cable, and at most the one step the
    /// unload can come earlier within its frame. Prints the largest difference. A missing pack is skipped.
    /// </summary>
    public sealed class LiftClockTests
    {
        const double Dt = 1.0 / 60;

        [TestCase("synth")]
        [TestCase("vail")]
        public void EveryLiftRidesAsItDidOncePerFrame(string slug)
        {
            var errors = new List<string>();
            var stream = new PackStream(PackReader.Load(Repo.PackDir(slug)), e => { lock (errors) errors.Add(e); });
            var session = new RideSession(stream);
            var lifts = new LiftNetwork(stream, Repo.Contract.LiftTowers, LiftRide.BOARD_RANGE, null);
            LiftRide NewRide() =>
                new LiftRide(session.RiderGround, stream.Reader.Features.Buildings, lifts, session.Colliders.Collider.blocked);
            session.Lift = NewRide();
            var clocked = session.Rider;
            var framed = new Rider(session.RiderGround, session.Colliders.Collider);
            var framedLift = NewRide();
            var input = new Sim.Input();
            double cable = 0, off = 0;
            int ridden = 0;
            foreach (var lift in lifts.All)
            {
                double x = lift.bottom[0], y = lift.bottom[1], h = Math.Atan2(lift.top[0] - x, lift.top[1] - y);
                string name = $"{slug} {lift.feature.Name}";
                session.Place(x, y, h, false);
                framed.Reset(x, y, h);
                session.Tick(Dt, input);
                framedLift.update(framed, Dt, false);
                Assert.True(session.Lift.boardLift(clocked, lift), $"{name}: boards");
                Assert.True(framedLift.boardLift(framed, lift), $"{name}: boards, stepped by the frame");

                double Apart() => Geom2D.Length(Geom2D.Length(clocked.X - framed.X, clocked.Y - framed.Y), clocked.Z - framed.Z);
                int most = (int)(LiftLine.rideLength(lift) / (lift.speed * LiftRide.RIDE_SPEEDUP * Dt)) + 60;
                int offAt = -1, framedOffAt = -1;
                for (int frames = 0; frames < most && (offAt < 0 || framedOffAt < 0); frames++)
                {
                    session.Tick(Dt, input);
                    if (!framedLift.update(framed, Dt, false)) framed.Update(Dt, input);
                    if (!session.OnLift && offAt < 0) offAt = frames;
                    if (!framedLift.riding && framedOffAt < 0) framedOffAt = frames;
                    if (session.OnLift && framedLift.riding) cable = Math.Max(cable, Apart());
                }
                Assert.That(offAt, Is.GreaterThan(0), $"{name}: rides to the top");
                Assert.That(Math.Abs(offAt - framedOffAt), Is.LessThanOrEqualTo(1),
                    $"{name}: off on the same frame, or the next by rounding");
                if (offAt == framedOffAt) off = Math.Max(off, Apart());
                ridden++;
            }
            TestContext.WriteLine($"{slug}: {ridden} lifts; largest difference {cable:E2} m on the cable, "
                + $"{off:F4} m on the frame they step off");
            Assert.That(ridden, Is.GreaterThan(0));
            Assert.That(cable, Is.LessThan(1e-6), "on the cable: rounding only");
            Assert.That(off, Is.LessThan(0.1), "stepping off: one step of the push");
            Assert.That(errors, Is.Empty, "tiles that failed to load");
        }
    }
}
