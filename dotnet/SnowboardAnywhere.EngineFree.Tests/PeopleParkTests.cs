using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Nobody stands in a park, by the pack's word for one and not by its name alone. The runs are long, straight and far apart, so
    /// nobody is dropped for standing near another. The names are real ones, from the packs.
    /// </summary>
    public sealed class PeopleParkTests
    {
        const int Each = 20;

        /// <summary><see cref="Each"/> runs of a name, as only some runs get anybody</summary>
        static Features With(params (string name, string pisteType)[] runs)
        {
            var features = new Features();
            foreach (var (name, pisteType) in runs)
                for (int i = 0; i < Each; i++)
                {
                    int n = features.Runs.Count;
                    double x = 200.0 * n;
                    features.Runs.Add(new RunFeature
                    {
                        Name = name, PisteType = pisteType, OsmId = $"{n + 1}",
                        Points = new[] { new[] { x, 0.0, 300 }, new[] { x, -1000.0, 0 } },
                    });
                }
            return features;
        }

        static List<PlannedPerson> Plan(Features features) => PeoplePlan.Plan(features, "test");

        static Features List(Features features, params string[] parks)
        {
            features.Parks = new ParksBlock();
            foreach (string name in parks) features.Parks.Parks.Add(new Park { Name = name });
            return features;
        }

        [Test]
        public void NobodyStandsInAParkThePackTagsOrLists()
        {
            var runs = With(("3 Kings", null), ("Blue Grouse", "snow_park"), ("Blue Grouse", null), ("Superpipe", null));
            var features = List(runs, "3 Kings");
            var on = Plan(features).Select(p => p.run / Each).Distinct();
            Assert.That(on, Is.EqualTo(new[] { 2 }), "only on the plain Blue Grouse");
        }

        [TestCase("Jump Hill")]
        [TestCase("Buffalo Jump")]
        [TestCase("Jump Start")]
        [TestCase("Harbor's Natural Halfpipe")]
        [TestCase("Blackcomb Terrain Park Exit")]
        [TestCase(null)]
        public void APlainRunHasPeopleWhateverItsName(string name) => Assert.That(Plan(With((name, null))), Is.Not.Empty);

        /// <summary>the draws are each run's own, so what is a park moves nobody elsewhere, and Vail's people stay TS's</summary>
        [Test]
        public void AParkMovesNobodyOnAnotherRun()
        {
            static IEnumerable<(string, double, double, double)> Spots(IEnumerable<PlannedPerson> people) =>
                people.Select(p => (p.id, p.x, p.y, p.seed));
            var runs = new (string, string)[] { ("3 Kings", null), ("First Time", null) };
            var before = Plan(With(runs));
            var after = Plan(List(With(runs), "3 Kings"));
            Assert.That(before.Count(p => p.run < Each), Is.GreaterThan(0), "people were on 3 Kings");
            Assert.That(Spots(after), Is.EqualTo(Spots(before.Where(p => p.run >= Each))));
        }
    }
}
