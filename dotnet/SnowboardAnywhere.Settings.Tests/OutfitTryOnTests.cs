using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The outfit tiles, and one tried on: whatever is not worn for good comes off without a trace.</summary>
    public class OutfitTryOnTests
    {
        static readonly Row Preset = SettingsRows.ById(SettingsRows.Outfit);

        static Game.UI.Settings S() => Game.UI.Settings.Defaults();
        static void Put(Game.UI.Settings s, string piece, object v) => SettingsRows.ById("outfit." + piece).set(s, v);
        static OutfitTile Tile(Game.UI.Settings s, string name) => OutfitTryOn.Tiles(s).Single(t => t.Name == name);

        /// <summary>an outfit of the player's own, a beanie and a lens with it, kept and picked</summary>
        static string Kept(Game.UI.Settings s)
        {
            Put(s, "jacket", "#0f766e");
            Put(s, "head", "beanie");
            s["goggleLens"] = "blue";
            return OwnOutfits.Keep(s).Name;
        }

        [Test]
        public void TriedAndPutBackLeavesNothingBehind()
        {
            var s = S();
            string own = Kept(s);
            Preset.set(s, "Forest"); // no outfit of the player's own picked
            string before = s.json;
            var on = new OutfitTryOn(s);
            Assert.That(on.PutBack(), Is.False, "nothing tried yet");
            on.Try("Neon 90s");
            Assert.That((s.obj("outfit")["jacket"], s.str("goggleLens")), Is.EqualTo(((object)"#d6ff00", "yellow")));
            on.Try(SettingsRows.OwnValue(own));
            Assert.That((s.obj("outfit")["head"], s.str("goggleLens"), OwnOutfits.Picked(s).Name), Is.EqualTo(((object)"beanie", "blue", own)));
            Assert.That(on.Trying, Is.True);
            Assert.That(on.PutBack(), Is.True);
            Assert.That(s.json, Is.EqualTo(before), "the first one, to the letter");
            Assert.That(on.Trying, Is.False);

            OwnOutfits.Wear(s, own);
            Put(s, "pants", "#ffffff");
            before = s.json;
            on.Try("Forest");
            on.PutBack();
            Assert.That(s.json, Is.EqualTo(before), "and one of your own, changed since, is still the picked one");
        }

        [Test]
        public void WornForGoodStays()
        {
            var s = S();
            var on = new OutfitTryOn(s);
            on.Try("Forest");
            on.Try("Neon 90s");
            on.Wear("Neon 90s");
            Assert.That(on.PutBack(), Is.False);
            Assert.That((Preset.get(s), s.str("goggleLens")), Is.EqualTo(((object)"Neon 90s", "yellow")));
            on.Try("Forest");
            on.PutBack();
            Assert.That(Preset.get(s), Is.EqualTo("Neon 90s"), "the one worn is what comes back");
        }

        [Test]
        public void TheOneWornIsLeftAsItIs()
        {
            var s = S();
            Preset.set(s, "Forest");
            s["goggleLens"] = "clear";
            var on = new OutfitTryOn(s);
            on.Try("Forest");
            Assert.That((on.Trying, s.str("goggleLens")), Is.EqualTo((false, "clear")), "a lens picked by hand stays");
            on.Try("Neon 90s");
            on.Try("Forest");
            Assert.That((on.Trying, s.str("goggleLens")), Is.EqualTo((false, "clear")), "and on the way back to it");
        }

        [Test]
        public void EveryOutfitIsATileOnce()
        {
            var s = S();
            string own = Kept(s);
            var presets = Game.UI.Settings.OUTFIT_PRESETS.Keys;
            Assert.That(OutfitTryOn.Tiles(s).Select(t => t.Name), Is.EqualTo(presets.Append(own)));
            Assert.That(OutfitTryOn.Tiles(s).Where(t => t.Worn).Select(t => t.Name), Is.EqualTo(new[] { own }));
            Put(s, "jacket", "#123456");
            var tiles = OutfitTryOn.Tiles(s);
            Assert.That(tiles.Select(t => t.Name), Is.EqualTo(presets.Append(own)), "no tile for Custom");
            Assert.That(tiles.Where(t => t.Worn), Is.Empty);
            Assert.That(tiles.Where(t => t.Changed).Select(t => t.Name), Is.EqualTo(new[] { own }));
        }

        [Test]
        public void ATileHasTheColoursHeWouldHaveOn()
        {
            var s = S();
            string own = Kept(s);
            string before = s.json;
            var forest = Tile(s, "Forest");
            Assert.That((forest.Jacket, forest.Pants, forest.Helmet, forest.Gloves, forest.Board, forest.Goggles),
                Is.EqualTo(("#2f6b3a", "#3b2f2f", "#20382a", "#3b2f2f", "#8b5a2b", "#27b46a")));
            Assert.That(Tile(s, own).Goggles, Is.EqualTo("#2f7bff"));
            Assert.That(s.json, Is.EqualTo(before), "drawing them changes nothing");

            Put(s, "onePiece", true);
            Assert.That(Tile(s, "Forest").Pants, Is.EqualTo("#2f6b3a"), "a one-piece he keeps on");
            Assert.That(Tile(s, own).Pants, Is.EqualTo("#b8a27a"), "one that came without");
            s["goggleLens"] = "auto";
            OwnOutfits.Update(s, own);
            Assert.That(Tile(s, own).Goggles, Is.Null, "Auto has no colour of its own");
        }
    }
}
