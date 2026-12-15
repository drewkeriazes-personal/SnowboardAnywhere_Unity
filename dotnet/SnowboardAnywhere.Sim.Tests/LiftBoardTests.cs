using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.GameplayWorld;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Boarding a lift on foot: E at the chair's load straps the rider back in (TS LiftRide.board).</summary>
    public class LiftBoardTests
    {
        [Test]
        public void OnFootTheLiftBoardsStrappedIn()
        {
            var lr = new LiftRide(ground, features().Buildings, network, blocked);
            var l = LIFTS[0];
            var r = new Rider(ground, null);
            r.Reset(l.bottom[0], l.bottom[1], 0);
            r.IsOnFoot = true;
            Assert.True(lr.update(r, 1.0 / 60, true), "E boards from on foot");
            Assert.False(r.Unstrapped, "strapped in on the chair");
        }
    }
}
