using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The gear room's rows: the same settings as Settings > Rider and the goggle lens, stepped on a pad.</summary>
    public class GearRowsTests
    {
        static Game.UI.Settings S() => Game.UI.Settings.Defaults();
        static readonly GearStop[] Stops = (GearStop[])Enum.GetValues(typeof(GearStop));

        static bool Step(Game.UI.Settings s, string id, int d)
        {
            if (!GearRows.TryStep(s, id, d, out var next)) return false;
            SettingsRows.ById(id).set(s, next);
            return true;
        }

        [Test]
        public void EveryOutfitSettingHasItsPlaceInTheRoom()
        {
            var here = Stops.SelectMany(GearRows.Ids).ToList();
            var outfit = SettingsRows.All.Where(r => r.id.StartsWith("outfit.") && r.id != SettingsRows.MyOutfits).Select(r => r.id);
            Assert.That(here, Is.EquivalentTo(outfit.Concat(new[] { "goggleLens", "lensStrength" })),
                "a new outfit row needs a stop here; your own outfits are among the tiles");
            Assert.That(GearRows.Opens(SettingsRows.Outfit), Is.True, "the tiles");
        }

        [Test]
        public void AColourStepsRoundThePresetsColoursEachOnce()
        {
            var s = S();
            (s.Outfit["model"], s.Outfit["face"]) = ("v4", "custom"); // so the balaclava's colour is on too
            foreach (string id in Stops.SelectMany(GearRows.Ids).Where(id => GearRows.Hex(s, id) != null))
            {
                var colours = GearRows.Colours(id);
                Assert.That(colours.Select(c => c.hex), Is.Unique, id);
                string first = GearRows.Hex(s, id);
                var seen = new List<string>();
                for (int i = 0; i < colours.Length; i++)
                {
                    Assert.That(Step(s, id, 1), Is.True);
                    seen.Add(GearRows.Hex(s, id));
                    Assert.That(GearRows.Value(s, id), Is.Not.EqualTo("Custom"), id);
                }
                Assert.That(seen, Is.EquivalentTo(colours.Select(c => c.hex)), id);
                Assert.That(GearRows.Hex(s, id), Is.EqualTo(first), $"{id}: round to where it began");
                Step(s, id, 1);
                Step(s, id, -1);
                Assert.That(GearRows.Hex(s, id), Is.EqualTo(first), $"{id}: left undoes right");
            }
        }

        [Test]
        public void AColourOfYourOwnStepsOntoTheEnds()
        {
            var s = S();
            var colours = GearRows.Colours("outfit.jacket");
            SettingsRows.ById("outfit.jacket").set(s, "#123456");
            Assert.That(GearRows.Value(s, "outfit.jacket"), Is.EqualTo("Custom"));
            Step(s, "outfit.jacket", 1);
            Assert.That(GearRows.Hex(s, "outfit.jacket"), Is.EqualTo(colours[0].hex));
            SettingsRows.ById("outfit.jacket").set(s, "#123456");
            Step(s, "outfit.jacket", -1);
            Assert.That(GearRows.Hex(s, "outfit.jacket"), Is.EqualTo(colours.Last().hex));
        }

        [Test]
        public void OnlyWhatTheBodyCanChangeIsShown()
        {
            var s = S();
            foreach (string model in new[] { "original", "v4" })
            {
                s.Outfit["model"] = model;
                foreach (var stop in Stops)
                {
                    var shown = GearRows.Ids(stop).Where(id => GearRows.Shown(s, id)).ToList();
                    Assert.That(shown, Is.Not.Empty, $"{model} {stop}: the pad's focus needs a row");
                    foreach (string id in shown.Where(id => GearRows.Off(s, id) == null))
                        Assert.That(Step(s.Copy(), id, 1) || Step(s.Copy(), id, -1), Is.True, $"{model} {id} does something");
                }
            }
        }

        [Test]
        public void TheFaceIsForTheModelledRiderAndItsColourForACustomOne()
        {
            var s = S();
            s.Outfit["model"] = "original";
            Assert.That(GearRows.Shown(s, "outfit.face"), Is.True, "shown, with the reason");
            Assert.That(GearRows.Off(s, "outfit.face"), Does.Contain("v4"));
            Assert.That(GearRows.Value(s, "outfit.face"), Is.EqualTo("Unavailable"));
            Assert.That(Step(s, "outfit.face", 1), Is.False);
            Assert.That(GearRows.Shown(s, "outfit.faceColor"), Is.False);
            s.Outfit["model"] = "v4";
            foreach (string want in new[] { "black", "rainbow", "custom" })
            {
                Assert.That(GearRows.Shown(s, "outfit.faceColor"), Is.False);
                Assert.That(Step(s, "outfit.face", 1), Is.True);
                Assert.That(s.Outfit["face"], Is.EqualTo(want));
            }
            Assert.That(GearRows.Shown(s, "outfit.faceColor"), Is.True);
            Assert.That(GearRows.Opens("outfit.faceColor"), Is.True, "the wheel");
        }

        [Test]
        public void APresetBringsItsLensAsInSettings()
        {
            var s = S();
            var lens = new HashSet<string>();
            for (int i = 0; i < Game.UI.Settings.OUTFIT_PRESETS.Count; i++)
            {
                Step(s, "outfit.preset", 1);
                string preset = GearRows.Value(s, "outfit.preset");
                Assert.That(s.str("goggleLens"), Is.EqualTo(Game.UI.Settings.OUTFIT_LENS[preset]), preset);
                lens.Add(preset);
            }
            Assert.That(lens, Has.Count.EqualTo(Game.UI.Settings.OUTFIT_PRESETS.Count), "round all of them");
        }

        [Test]
        public void LensStrengthStopsAtItsEnds()
        {
            var s = S();
            s["lensStrength"] = 1.0;
            Assert.That(Step(s, "lensStrength", 1), Is.False);
            Assert.That(Step(s, "lensStrength", -1), Is.True);
            Assert.That(s.num("lensStrength"), Is.EqualTo(0.95).Within(1e-9));
        }

        [Test]
        public void ABoardWithItsOwnColoursHidesTheBoardColourAndNothingElseChanges()
        {
            var s = S();
            var before = GearRows.Ids(GearStop.Board).Where(id => GearRows.Shown(s, id)).ToList();
            Assert.That(before, Does.Contain("outfit.board").And.Contain("outfit.boardArt").And.Contain("outfit.boots"));
            string colour = GearRows.Hex(s, "outfit.board");
            Assert.That(Step(s, "outfit.boardArt", 1), Is.True);
            Assert.That(s.Outfit["boardArt"], Is.EqualTo("mountainRepair"));
            var after = GearRows.Ids(GearStop.Board).Where(id => GearRows.Shown(s, id));
            Assert.That(before.Except(after), Is.EqualTo(new[] { "outfit.board" }));
            s["discipline"] = "ski";
            Assert.That(GearRows.Shown(s, "outfit.board"), Is.True, "skis are always in the picked colour");
            s["discipline"] = "board";
            for (int i = 0; i < 6; i++) Step(s, "outfit.boardArt", 1);
            Assert.That(s.Outfit["boardArt"], Is.EqualTo("plain"), "round to the plain one");
            Assert.That(GearRows.Hex(s, "outfit.board"), Is.EqualTo(colour), "its colour kept");
        }

        [TestCase("plain", "Plain board"), TestCase("nightMoon", "Freestyle board"), TestCase("twinSuns", "Park board"),
        TestCase("ridgeline", "All mountain freestyle board"),
            TestCase("mountainRepair", "All mountain board")]
        [TestCase("retroStripes", "Powder surfer"), TestCase("tealLeaves", "Rides as the plain board")]
        public void TheBoardPickedSaysWhatItIs(string art, string starts)
        {
            var s = S();
            s.Outfit["boardArt"] = art;
            s["jumpMode"] = "real";
            string line = SettingsRows.ById("outfit.boardArt").desc(s);
            Assert.That(line, Does.StartWith(starts).And.Not.Contain("Arcade"));
            s["jumpMode"] = "arcade";
            Assert.That(SettingsRows.ById("outfit.boardArt").desc(s).Contains("In Arcade it rides as the plain board"),
                Is.EqualTo(art != "plain" && art != "tealLeaves"));
        }

        [Test]
        public void AWordFromAnotherBuildIsShownAsWhatIsRidden()
        {
            var s = S();
            s.Outfit["boardArt"] = "surfboard";
            s.Outfit["boots"] = 3.0;
            Assert.That(GearRows.Value(s, "outfit.boardArt"), Is.EqualTo("Plain"));
            Assert.That(GearRows.Value(s, "outfit.boots"), Is.EqualTo("Lace-up"));
            Assert.That(GearRows.Shown(s, "outfit.board"), Is.True);
        }
    }
}
