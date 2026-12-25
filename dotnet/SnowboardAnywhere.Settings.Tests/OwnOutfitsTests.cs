using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The player's own outfits: kept, worn, changed, renamed and deleted, through a save, and past a broken one.</summary>
    public class OwnOutfitsTests
    {
        static readonly Row Preset = SettingsRows.ById("outfit.preset");

        static Game.UI.Settings Saved(Game.UI.Settings s)
        {
            var store = new MemorySaveStore();
            s.Save(store);
            return Game.UI.Settings.Load(store);
        }

        static Game.UI.Settings With(string outfits) => Game.UI.Settings.Load(new MemorySaveStore
        {
            items = { ["settings"] = $"{{\"v\":1,\"outfits\":{outfits}}}" },
        });

        static void Put(Game.UI.Settings s, string piece, object v) => SettingsRows.ById("outfit." + piece).set(s, v);
        static string Colours(string name) => $"{{\"name\":{name},\"jacket\":\"#112233\",\"pants\":\"#445566\",\"helmet\":\"#778899\","
            + "\"board\":\"#aabbcc\",\"gloves\":\"#ddeeff\"}";

        [Test]
        public void KeptWornAndStillThereAfterARestart()
        {
            var s = Game.UI.Settings.Defaults();
            Put(s, "jacket", "#0f766e");
            Put(s, "pants", "#111111");
            Put(s, "head", "beanie");
            Put(s, "model", "v4");
            s["goggleLens"] = "blue";
            var o = OwnOutfits.Keep(s);
            Assert.That(o.Name, Is.EqualTo("Teal and black"));
            Assert.That(SettingsRows.ValueText(Preset, s, Preset.get(s)), Is.EqualTo("Teal and black"));

            Preset.set(s, "Neon 90s");
            Put(s, "head", "hood");
            Put(s, "hands", "mitts");
            Put(s, "model", "original");
            s = Saved(s);
            Assert.That(Preset.get(s), Is.EqualTo("Neon 90s"));
            Assert.That(OwnOutfits.Wear(s, "Teal and black"), Is.True);
            Assert.That((s.obj("outfit")["jacket"], s.obj("outfit")["head"], s.str("goggleLens")),
                Is.EqualTo(("#0f766e", "beanie", "blue")));
            Assert.That(SettingsRows.ById("outfit.hands").get(s), Is.EqualTo("gloves"), "a piece it never picked is the default");
            Assert.That(s.obj("outfit")["model"], Is.EqualTo("original"), "the body is not part of an outfit");
            Assert.That(SettingsRows.ValueText(Preset, s, Preset.get(s)), Is.EqualTo("Teal and black"));
        }

        [Test]
        public void ABalaclavaIsAPieceLikeTheOthers()
        {
            var face = SettingsRows.ById("outfit.face");
            var colour = SettingsRows.ById("outfit.faceColor");
            var s = Game.UI.Settings.Defaults();
            Assert.That((face.get(s), s.obj("outfit").ContainsKey("face")), Is.EqualTo(((object)"bare", false)), "an old save");
            Put(s, "face", "custom");
            Put(s, "faceColor", "#123456");
            Assert.That(Preset.get(s), Is.EqualTo("Snow day"), "a preset keeps its name, as with a beanie");
            string name = OwnOutfits.Keep(s).Name;
            Preset.set(s, "Forest");
            Assert.That(face.get(s), Is.EqualTo("custom"), "and keeps what is on the face");
            Put(s, "face", "bare");
            s = Saved(s);
            Assert.That(OwnOutfits.Wear(s, name), Is.True);
            Assert.That((face.get(s), colour.get(s)), Is.EqualTo(((object)"custom", (object)"#123456")));
            Put(s, "faceColor", "#ff0000");
            Assert.That(OwnOutfits.IsWorn(s, OwnOutfits.Picked(s)), Is.False, "another colour of it");
            Put(s, "face", "black");
            OwnOutfits.Update(s, name);
            Put(s, "faceColor", "#00ff00");
            Assert.That(OwnOutfits.IsWorn(s, OwnOutfits.Picked(s)), Is.True, "a colour nobody sees changes nothing");
            foreach (object bad in new object[] { "ski mask", 3.0, null })
            {
                (s.obj("outfit")["face"], s.obj("outfit")["faceColor"]) = (bad, bad);
                Assert.That((face.get(s), colour.get(s)), Is.EqualTo(((object)"bare", (object)"#ef4444")));
            }
        }

        [Test]
        public void ThePresetRowReachesEachOnceBothWays()
        {
            var s = Game.UI.Settings.Defaults();
            Put(s, "head", "beanie");
            OwnOutfits.Keep(s); // Snow day's colours: it must not hide Snow day
            Put(s, "jacket", "#123456");
            OwnOutfits.Keep(s);
            int n = Game.UI.Settings.OUTFIT_PRESETS.Count + 2;
            foreach (int d in new[] { 1, -1 })
            {
                object first = Preset.get(s);
                var seen = new HashSet<object>();
                for (int i = 0; i < n; i++)
                {
                    Assert.That(GearRows.TryStep(s, "outfit.preset", d, out var next), Is.True);
                    Preset.set(s, next);
                    Assert.That(Preset.get(s), Is.EqualTo(next), "it reads as what was picked");
                    seen.Add(next);
                }
                Assert.That(seen, Has.Count.EqualTo(n), $"step {d}");
                Assert.That(Preset.get(s), Is.EqualTo(first), "back where it began");
            }
        }

        [Test]
        public void ChangedThenUpdatedRenamedAndDeleted()
        {
            var s = Game.UI.Settings.Defaults();
            string name = OwnOutfits.Keep(s).Name;
            Put(s, "jacket", "#ff0000");
            Assert.That(Preset.get(s), Is.EqualTo(""), "changed: Custom");
            Assert.That(OwnOutfits.Picked(s).Name, Is.EqualTo(name), "and the sheet still knows which one it was");
            Assert.That(OwnOutfits.Update(s, name), Is.True);
            Assert.That(OwnOutfits.Worn(s).Colours["jacket"], Is.EqualTo("#ff0000"));

            Assert.That(OwnOutfits.Rename(s, name, "  <b>Pow\n day</b> kit that is far too long "), Is.EqualTo("bPow day/b kit that is f"));
            Assert.That(OwnOutfits.Rename(s, "bPow day/b kit that is f", "forest"), Is.EqualTo("forest 2"), "Forest is a preset");
            Assert.That(OwnOutfits.Rename(s, "forest 2", " <> "), Is.Null, "nothing left of it");
            Assert.That(OwnOutfits.Rename(s, "forest 2", "forest 2"), Is.EqualTo("forest 2"), "its own name is free to it");
            Assert.That(OwnOutfits.Worn(s).Name, Is.EqualTo("forest 2"));

            Assert.That(OwnOutfits.Delete(s, "forest 2"), Is.True);
            Assert.That(OwnOutfits.All(s), Is.Empty);
            Assert.That(s.obj("outfit")["jacket"], Is.EqualTo("#ff0000"), "you keep wearing it");
            Assert.That((Preset.get(s), OwnOutfits.Picked(s)), Is.EqualTo(((object)"", (OwnOutfit)null)));
            Assert.That(OwnOutfits.Wear(s, "forest 2") || OwnOutfits.Update(s, "forest 2") || OwnOutfits.Delete(s, "forest 2"), Is.False);
        }

        [Test]
        public void TheListIsCapped()
        {
            var s = Game.UI.Settings.Defaults();
            for (int i = 0; i < OwnOutfits.Max; i++) Assert.That(OwnOutfits.Keep(s), Is.Not.Null);
            Assert.That(OwnOutfits.Keep(s), Is.Null);
            Assert.That(OwnOutfits.All(Saved(s)).Select(o => o.Name).ToList(), Is.Unique.And.Count.EqualTo(OwnOutfits.Max));
            string forty = string.Join(",", Enumerable.Repeat(Colours("\"Mine\""), 40));
            Assert.That(OwnOutfits.All(With($"[{forty}]")), Has.Count.EqualTo(OwnOutfits.Max));
        }

        [TestCase("7")]
        [TestCase("\"x\"")]
        [TestCase("null")]
        [TestCase("{\"name\":\"x\"}")]
        [TestCase("[]")]
        public void AListThatIsNoListIsEmpty(string json)
        {
            var s = With(json);
            Assert.That(OwnOutfits.All(s), Is.Empty);
            Assert.That(OwnOutfits.Keep(s), Is.Not.Null, "and takes a new one");
            Assert.That(OwnOutfits.All(Saved(s)), Has.Count.EqualTo(1));
        }

        [Test]
        public void ABrokenEntryIsSkippedAndTheRestLoad()
        {
            string good = Colours("\"Good\"");
            var s = With("[" + string.Join(",", "3", "null", "[]", "{}", Colours("5"), Colours("\" \""),
                Colours("\"a\"").Replace("#112233", "red"), Colours("\"b\"").Replace("\"#445566\"", "7"),
                Colours("\"c\"").Replace("\"gloves\"", "\"socks\""), good, good,
                good.Replace("\"Good\"", "\"Odd\",\"head\":\"antlers\",\"onePiece\":\"yes\",\"lens\":\"mud\",\"new\":1")) + "]");
            Assert.That(OwnOutfits.All(s).Select(o => o.Name), Is.EqualTo(new[] { "Good", "Good 2", "Odd" }));
            s["goggleLens"] = "blue";
            Assert.That(OwnOutfits.Wear(s, "Odd"), Is.True);
            Assert.That(s.str("goggleLens"), Is.EqualTo("blue"), "no such lens: yours stays");
            Assert.That(SettingsRows.ById("outfit.head").get(s), Is.EqualTo("helmet"), "no such piece: the default is worn");
            Assert.That(SettingsRows.ById("outfit.onePiece").get(s), Is.EqualTo(false));
            s["outfitPick"] = 4.0;
            Assert.That(OwnOutfits.Picked(s), Is.Null);
            Assert.That(OwnOutfits.Worn(s).Name, Is.EqualTo("Odd"));
        }

        [Test]
        public void AResetLeavesWhatYouMade()
        {
            foreach (string what in new[] { "all", "rider" })
            {
                var s = Game.UI.Settings.Defaults();
                Put(s, "jacket", "#0f766e");
                OwnOutfits.Keep(s);
                OwnOutfits.AddRecent(s, "#0f766e");
                new SettingsEditor(s).Reset(what);
                Assert.That(Preset.get(s), Is.EqualTo("Snow day"), what);
                Assert.That(OwnOutfits.All(s), Has.Count.EqualTo(1), what);
                Assert.That(OwnOutfits.Recent(s), Is.EqualTo(new[] { "#0f766e" }), what);
            }
        }

        [Test]
        public void RecentColoursAreTheLastEightEachOnce()
        {
            var s = Game.UI.Settings.Defaults();
            Assert.That(OwnOutfits.Recent(s), Is.Empty);
            for (int i = 0; i < 12; i++) OwnOutfits.AddRecent(s, $"#0000{i:x2}");
            OwnOutfits.AddRecent(s, "#000008");
            Assert.That(OwnOutfits.Recent(Saved(s)), Is.EqualTo(new[] { 8, 11, 10, 9, 7, 6, 5, 4 }.Select(i => $"#0000{i:x2}")));
            s["recentColours"] = new List<object> { 3.0, "red", "#ABCDEF", null };
            Assert.That(OwnOutfits.Recent(s), Is.EqualTo(new[] { "#abcdef" }));
        }

        [Test]
        public void ATakeNeverCarriesAnOwnName()
        {
            var s = Game.UI.Settings.Defaults();
            Put(s, "jacket", "#0f766e");
            OwnOutfits.Keep(s);
            Assert.That(Game.UI.Settings.OUTFIT_PRESETS.Keys, Does.Contain(Game.UI.Settings.PresetName(s.obj("outfit"))));
        }

        [TestCase("#ef4444", "#1f2937", "Red and navy")]
        [TestCase("#15171c", "#0f1114", "All black")]
        [TestCase("#d6ff00", "#ff2d95", "Lime and pink")]
        [TestCase("#2f6b3a", "#3b2f2f", "Green and brown")]
        [TestCase("#ff7a00", "#111827", "Orange and navy")]
        [TestCase("#eef1f4", "#b8a27a", "White and tan")]
        public void ANameSaysTheColours(string jacket, string pants, string want) =>
            Assert.That(ColourNames.Outfit(jacket, pants), Is.EqualTo(want));

        [Test]
        public void TheBoardAndBootsStayThroughAPresetAndComeBackWithAnOutfit()
        {
            var s = Game.UI.Settings.Defaults();
            Put(s, "boardArt", "nightMoon");
            Put(s, "boots", "strapless");
            Put(s, "jacket", "#0f766e");
            var kept = OwnOutfits.Keep(s);
            Preset.set(s, Game.UI.Settings.OUTFIT_PRESETS.Keys.First());
            Assert.That(s.obj("outfit")["boardArt"], Is.EqualTo("nightMoon"), "a preset is clothes");
            Put(s, "boardArt", "plain");
            Put(s, "boots", "standard");
            s = Saved(s);
            OwnOutfits.Wear(s, kept.Name);
            Assert.That((s.obj("outfit")["boardArt"], s.obj("outfit")["boots"]), Is.EqualTo(("nightMoon", "strapless")));
        }
    }
}
