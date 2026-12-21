using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// The catch hands the eat the chase's own gentle (TS OutrunMode: `this.sim.cfg.gentle`): the setting as the chase
    /// started, so a toggle mid-chase waits for the next one.
    /// </summary>
    public class OutrunCatchTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void TheCatchTakesTheChasesGentleEvenIfTheSettingFlipsMidChase(bool gentle)
        {
            var host = new FakeHost { Gentle = gentle };
            var modes = new RideModes(host);
            modes.Pick(Mode.outrun);
            modes.Place();
            host.Gentle = !gentle; // the pause menu's row, mid-chase
            for (int i = 0; i < 2000 && host.OutrunView.Catches.Count == 0; i++) modes.Step(0.25, new Input(), false);
            Assert.That(modes.Outrun.phase, Is.EqualTo(OutrunPhase.caught), "a rider standing still is caught");
            Assert.That(host.OutrunView.Catches, Is.EqualTo(new[] { gentle }), "once, with the chase's gentle");
        }
    }
}
