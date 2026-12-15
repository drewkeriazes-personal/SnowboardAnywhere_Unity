using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Options;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>Which resort Start opens and the command line over the settings (ResortChoice).</summary>
    public class ResortChoiceTests
    {
        [Test]
        public void PickResortOrder()
        {
            var installed = new[] { "synth", "vail", "aspen" };
            Assert.AreEqual("zermatt", ResortChoice.PickResort("zermatt", "vail", "aspen", installed), "the pick, installed or not");
            Assert.AreEqual("vail", ResortChoice.PickResort(null, "vail", "aspen", installed));
            Assert.AreEqual("aspen", ResortChoice.PickResort(null, "gone", "aspen", installed), "the last ridden is not installed");
            Assert.AreEqual("aspen", ResortChoice.PickResort(null, null, "gone", installed), "ordinal order, synth last");
            Assert.AreEqual("synth", ResortChoice.PickResort(null, null, null, new[] { "synth" }));
            Assert.IsNull(ResortChoice.PickResort(null, "vail", "aspen", new string[0]));
        }

        [Test]
        public void CommandLineOverTheSavedSettings()
        {
            var args = GameOptions.Parse(new[] { "-rider", "ski", "-lens", "blue", "-stance", "goofy" });
            var s = ResortChoice.WithCommandLine(Game.UI.Settings.Defaults(), args);
            Assert.AreEqual(("ski", "blue", "goofy"), (s.str("discipline"), s.str("goggleLens"), s.str("stance")));
            Assert.AreEqual("medium", s.str("quality"));
            s = ResortChoice.WithCommandLine(Game.UI.Settings.Defaults(), GameOptions.Parse(new[] { "-lowgfx" }));
            Assert.AreEqual(("low", false, 0.3, 0.35, 1.0),
                (s.str("quality"), s.on("shadows"), s.num("treeDensity"), s.num("forestDensity"), s.num("pixelRatio")));
            Assert.AreEqual("board", s.str("discipline"), "untouched without its option");
        }
    }
}
