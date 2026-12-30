using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>which runs the trail signs call a park: the names are real ones, from the packs</summary>
    public sealed class ParkRunsTests
    {
        static bool Park(Features features, string name) => ParkRuns.Of(features).Has(new TrailPanel { Name = name });

        static Features Run(string name, string pisteType = null)
        {
            var features = new Features();
            features.Runs.Add(new RunFeature { Name = name, PisteType = pisteType });
            return features;
        }

        [TestCase("Golden Peak Terrain Park", true)]
        [TestCase("Maverick's Half Pipe", true)]
        [TestCase("Blackcomb Upper Halfpipe", true)]
        [TestCase("Superpipe", true)]
        [TestCase("Gemini Freestyle Center", true)]
        [TestCase("Blackcomb Terrain Park Exit", false)]
        [TestCase("Gemini Freestyle Center Access", false)]
        [TestCase("Harbor's Natural Halfpipe", false)]
        [TestCase("Buffalo Jump", false)]
        [TestCase("Jump Hill", false)]
        [TestCase("Gorky Park", false)]
        [TestCase("Park Lane", false)]
        [TestCase("Pipeline", false)]
        public void ANameThatSaysSoIsAPark(string name, bool park) => Assert.That(Park(Run(name), name), Is.EqualTo(park));

        [Test]
        public void ARunThePackTagsIsAParkWhateverItsName()
        {
            Assert.That(Park(Run("Cabin", "snow_park"), "Cabin"));
            Assert.That(Park(Run("Rail Trail", "nordic"), "Rail Trail"), Is.False);
            var parts = Run("Alpine");
            parts.Runs.Add(new RunFeature { Name = "Alpine", PisteType = "snow_park" });
            Assert.That(Park(parts, "Alpine"), "on one of its pieces");
        }

        [Test]
        public void ARunThePackListsAsAParkIsOne()
        {
            var features = Run("3 Kings");
            Assert.That(Park(features, "3 Kings"), Is.False, "no list");
            features.Parks = new ParksBlock();
            features.Parks.Parks.Add(new Park { Name = null });
            features.Parks.Parks.Add(new Park { Name = "3 Kings" });
            Assert.That(Park(features, "3 Kings"));
        }

        [Test]
        public void ANamelessOneOrALiftIsNone()
        {
            var features = Run(null, "snow_park");
            features.Runs.Add(new RunFeature { Name = "Groove Park", PisteType = "snow_park" });
            var parks = ParkRuns.Of(features);
            Assert.That(parks.Has(new TrailPanel()), Is.False);
            Assert.That(parks.Has(new TrailPanel { Name = "Groove Park" }));
            Assert.That(parks.Has(new TrailPanel { Name = "Groove Park", Kind = TrailPanelKind.Lift }), Is.False);
        }
    }
}
