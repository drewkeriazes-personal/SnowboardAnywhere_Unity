using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The main menu's title facts and resort card line, against the strings TS ui/MainMenu.ts builds.</summary>
    public sealed class MenuInfoTests
    {
        static readonly PackMeta Vail = new PackMeta { Slug = "vail", Name = "Vail", StartLabel = "Starts at Riva Ridge" };

        static AttractShot Shot(double? elev = 3500, string where = "at the top") =>
            new AttractShot { place = "Back Bowls", region = "Colorado", elev = elev, elevWhere = where };

        static ResortNumbers Numbers(int runs = 195, int lifts = 31, double? top = 3527, double? vertical = 1000) =>
            new ResortNumbers { runs = runs, lifts = lifts, top = top, vertical = vertical };

        static MenuInfo For(ResortNumbers n, AttractShot shot = null, PackMeta meta = null, bool metric = false) =>
            MenuInfo.For(meta ?? Vail, n, shot ?? Shot(), 3, metric);

        [Test]
        public void FactsInTsOrder() =>
            Assert.AreEqual("Elev. 11,483 ft at the top · 195 runs · 31 lifts · 3,281 ft vertical", For(Numbers()).facts);

        [Test]
        public void MetaInTsOrder() =>
            Assert.AreEqual("top 11,572 ft · 3,281 ft vertical · 195 runs · 31 lifts", For(Numbers()).resortMeta);

        [Test]
        public void FactsWithoutTheElevation() =>
            Assert.AreEqual("195 runs · 31 lifts · 3,281 ft vertical", For(Numbers(), Shot(elev: null)).facts);

        [Test]
        public void ZeroCountsAreLeftOut()
        {
            var info = For(Numbers(runs: 0, lifts: 0));
            Assert.AreEqual("Elev. 11,483 ft at the top · 3,281 ft vertical", info.facts);
            Assert.AreEqual("top 11,572 ft · 3,281 ft vertical", info.resortMeta);
        }

        [Test]
        public void NoLiftHeightsLeavesOutTopAndVertical()
        {
            var info = For(Numbers(runs: 0, lifts: 0, top: null, vertical: null), Shot(elev: null));
            Assert.AreEqual(("", ""), (info.facts, info.resortMeta));
        }

        /// <summary>TS tests `n.top ?` and `n.vertical ?`: zero is falsy, so a flat lift line shows no "0 ft vertical"</summary>
        [Test]
        public void ZeroVerticalAndTopAreLeftOut()
        {
            var info = For(Numbers(top: 0, vertical: 0));
            Assert.AreEqual("Elev. 11,483 ft at the top · 195 runs · 31 lifts", info.facts);
            Assert.AreEqual("195 runs · 31 lifts", info.resortMeta);
        }

        [Test]
        public void NameFallsBackToTheSlug()
        {
            Assert.AreEqual("Vail", For(Numbers()).resortName);
            Assert.AreEqual("vail", For(Numbers(), meta: new PackMeta { Slug = "vail" }).resortName);
        }

        [Test]
        public void MetricWhenSettingsSayMetric()
        {
            var info = For(Numbers(), metric: true);
            Assert.AreEqual("Elev. 3500 m at the top · 195 runs · 31 lifts · 1000 m vertical", info.facts);
            Assert.AreEqual("top 3527 m · 1000 m vertical · 195 runs · 31 lifts", info.resortMeta);
        }

        [Test]
        public void PassesThePlaceRegionStartAndBuilt()
        {
            var info = For(Numbers());
            Assert.AreEqual(("Back Bowls", "Colorado", "Starts at Riva Ridge", 3, false),
                (info.place, info.region, info.start, info.built, info.preview));
        }

        [Test]
        public void TheCardLineStartsWithTheVersion()
        {
            Assert.AreEqual("v19 (latest) · top 3527 m", MenuInfo.CardLine("v19 (latest)", "top 3527 m"));
            Assert.AreEqual("top 3527 m", MenuInfo.CardLine("", "top 3527 m"), "no version to show");
            Assert.AreEqual("v5", MenuInfo.CardLine("v5", ""), "a pack with no numbers (synth)");
        }

        [Test]
        public void TheStartLineIsTsStartLabel()
        {
            var bigSky = new PackMeta { StartLabel = "Starts at the top of Powder Seeker 6", StartRun = "Morningstar" };
            Assert.AreEqual("Starts at the top of Powder Seeker 6", MenuInfo.StartLine(bigSky), "the label first");
            Assert.AreEqual("Starts on Morningstar", MenuInfo.StartLine(new PackMeta { StartRun = "Morningstar" }), "else the run");
            Assert.AreEqual("Starts at the resort start", MenuInfo.StartLine(new PackMeta()), "else the resort start (synth)");
        }
    }
}
