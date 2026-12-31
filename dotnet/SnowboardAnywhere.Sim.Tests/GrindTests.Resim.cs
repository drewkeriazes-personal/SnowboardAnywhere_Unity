using System;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A rail ridden again from its inputs: the slide, a part that starts on the rail, and the fall.</summary>
    public partial class GrindTests
    {
        static Rider Beside(Run run)
        {
            var r = new Rider(run.Ground, null) { Jibs = run.R.Jibs };
            r.Reset(40, 0, 1);
            return r;
        }

        [Test]
        public void AFallOnARailFallsAgain()
        {
            var j = Jib(length: 10);
            j.Point(4, -0.2, out double x, out double y);
            var run = Start(j, x, y, Math.PI / 2, 0);
            run.R.Z = j.TopAt(4, out _) + 0.08; run.R.OnGround = false; run.R.Vx = 5; run.R.Vy = 1; run.R.Vz = -2;
            var ride = new TapedRide(run.R).Ride(2);
            Assert.That(ride.Falls, Does.Contain(FallReason.Rail));
            Assert.That(ride.Log.Parts.Single().Happened.Where(n => n.Fall).Select(n => n.What),
                Is.EqualTo(ride.Falls.Select(f => f.ToString())));
            var again = ride.Again(Beside(run));
            Assert.That(again.Same, again.ToString());
        }

        [Test]
        public void APartThatStartsOnTheRailIsOnThatRailAgain()
        {
            var run = Start(Jib(length: 12), 0, 8, 0, 7);
            var ride = new TapedRide(run.R);
            for (int i = 0; i < 100 && !run.R.Grinding; i++) ride.Ride(1.0 / 60);
            Assert.That(run.R.Grinding, "on the rail");
            ride.Log.Break();
            ride.Ride(3);
            Assert.That(ride.Log.Parts.Count, Is.EqualTo(2));
            var fresh = Beside(run);
            RiderState.Put(ride.Log.Parts[1].State, fresh);
            Assert.That(fresh.Grinding, "his rail, not a copy of it");
            var again = ride.Again(fresh);
            Assert.That(again.Same, again.ToString());
        }
    }
}
