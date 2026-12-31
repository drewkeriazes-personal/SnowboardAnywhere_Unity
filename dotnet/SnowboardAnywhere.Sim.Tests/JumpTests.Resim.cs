using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A spin off a park jump ridden again from its inputs lands the same trick.</summary>
    public partial class JumpTests
    {
        [Test]
        public void ATrickOffAJumpLandsAgain()
        {
            var j = Jump(JumpSize.Medium);
            var g = On(j);
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0 };
            r.Surface.Groomed = 1;
            r.Reset(0, -10, 0);
            r.Z = g.groundHeight(0, -10);
            r.Vy = Approach(j);
            var n = g.groundNormal(0, -10);
            r.Vz = -r.Vy * n[1] / n[2];
            var spin = LateSteer(150 * Plane.D);
            var ride = new TapedRide(r).Ride(8, (i, x) => i.Steer = spin(x, x.Y).Steer);
            Assert.That(ride.Tricks, Is.Not.Empty, "a trick to land again");
            Assert.That(ride.Log.Parts.Single().Happened.Where(e => !e.Fall).Select(e => e.What), Is.EqualTo(ride.Tricks));
            var again = ride.Again(new Rider(g, null));
            Assert.That(again.Same, again.ToString());
        }
    }
}
