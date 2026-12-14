using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>Which resort Start opens, the run it starts at and the command line over the settings (ResortChoice).</summary>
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

        static RunFeature Run(string name, double top, bool area = false) =>
            new RunFeature { Name = name, Area = area, Points = new[] { new[] { 0, 0, top }, new[] { 10, 0, top - 50 } } };

        [Test]
        public void TopRunIsTheHighestNamedRun()
        {
            var f = new Features();
            Assert.IsNull(ResortChoice.TopRun(f));
            f.Runs.Add(Run("Low", 2500));
            f.Runs.Add(Run("Bowl", 3500, area: true));
            f.Runs.Add(Run("", 3400));
            f.Runs.Add(new RunFeature { Name = "Stub", Points = new[] { new[] { 0.0, 0, 3300 } } });
            f.Runs.Add(Run("High", 3000));
            Assert.AreEqual("High", ResortChoice.TopRun(f), "areas, unnamed runs and one-point runs never start a ride");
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
