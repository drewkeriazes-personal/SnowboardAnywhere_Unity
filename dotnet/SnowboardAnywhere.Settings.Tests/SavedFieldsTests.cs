using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The settings' typed fields and the ones that ride along: what a save with odd values loads as and writes back</summary>
    public sealed class SavedFieldsTests
    {
        static Game.UI.Settings FromJson(string json)
        {
            var store = new MemorySaveStore();
            store.setItem(Game.UI.Settings.KEY, json);
            return Game.UI.Settings.Load(store);
        }

        static int Times(string text, string part) => text.Split(new[] { part }, System.StringSplitOptions.None).Length - 1;

        [TestCase("null")]
        [TestCase("\"wide\"")]
        [TestCase("[68]")]
        public void AFieldOfAnotherKindLoadsAsItsDefaultAndIsSavedOnce(string bad)
        {
            var s = FromJson($"{{\"v\":1,\"fov\":{bad},\"outfit\":{bad},\"outrun\":{bad},\"keys\":{bad},\"mute\":{bad}}}");
            var d = Game.UI.Settings.TsDefaults();
            Assert.That((s.Fov, s.Muted, s.Outfit.Jacket, s.Outrun.Escape), Is.EqualTo((d.Fov, d.Muted, d.Outfit.Jacket, "base")));
            Assert.That(s.KeyMap["left"], Is.EqualTo(d.KeyMap["left"]));
            foreach (string field in new[] { "fov", "outfit", "outrun", "keys", "mute" })
                Assert.That(Times(s.json, $"\"{field}\":"), Is.EqualTo(1), field);
        }

        [TestCase("\"now\"", "now")]
        [TestCase("13", 13.0)]
        [TestCase("true", "pack")]
        [TestCase("[9]", "pack")]
        public void TheTimeOfDayIsAWordOrAnHour(string saved, object want)
        {
            var s = FromJson($"{{\"v\":1,\"timeOfDay\":{saved}}}");
            Assert.That(s["timeOfDay"], Is.EqualTo(want).And.TypeOf(want.GetType()));
            Assert.That(FromJson(s.json)["timeOfDay"], Is.EqualTo(want));
        }

        [Test]
        public void FieldsOfANewerBuildStayWhereTheyWereSaved()
        {
            var s = FromJson("{\"v\":1,\"zeta\":{\"a\":[1,2.5]},\"alpha\":7,\"outrun\":{\"gentle\":true,\"packs\":2},"
                + "\"keys\":{\"left\":[\"KeyJ\"],\"wave\":[\"KeyO\"]},\"padKeys\":{\"wave\":[3]}}");
            string json = s.json;
            Assert.That(json, Does.Contain("\"zeta\":{\"a\":[1,2.5]},\"alpha\":7"));
            Assert.That(json, Does.Contain("\"outrun\":{\"difficulty\":\"normal\",\"escape\":\"base\",\"gentle\":true,\"packs\":2}"));
            Assert.That(json, Does.Contain("\"wave\":[\"KeyO\"]").And.Contain("\"wave\":[3]"));
            Assert.That(FromJson(json).json, Is.EqualTo(json));
        }

        /// <summary>a whole number that rides along must read as a number, or each load would run the one-time moves again</summary>
        [Test]
        public void TheOneTimeMovesRunOnce()
        {
            var s = FromJson("{\"v\":1,\"padDead\":0.18,\"outfit\":{\"model\":\"original\"}}");
            Assert.That((s.PadDead, s.Outfit["model"]), Is.EqualTo((0.12, (object)"v4")));
            s.PadDead = 0.18;
            s.Outfit["model"] = "original";
            s = FromJson(FromJson(s.json).json);
            Assert.That((s.PadDead, s.Outfit["model"]), Is.EqualTo((0.18, (object)"original")));
        }

        [Test]
        public void ARowReachesEitherKindOfFieldByName()
        {
            var s = Game.UI.Settings.TsDefaults();
            (s["fov"], s["grindCam"], s["dayClock"], s["ghostStyle"]) = (80.0, false, 2.0, "fire");
            Assert.That((s.Fov, s["grindCam"], s["dayClock"], s.str("ghostStyle")), Is.EqualTo((80.0, (object)false, (object)2.0, "fire")));
            Assert.That((s.Has("fov"), s.Has("grindCam"), s.Has("noSuchField"), s["noSuchField"]),
                Is.EqualTo((true, true, false, (object)null)));
            s.Remove("grindCam");
            Assert.That(s.Has("grindCam"), Is.False);
            (s["fov"], s["quality"], s["outfit"]) = ("wide", 3.0, null);
            Assert.That((s.Fov, s.Quality, s.Outfit.Jacket), Is.EqualTo((0.0, (string)null, "#eef1f4")), "a typed object stays");
        }

        [Test]
        public void ACopySharesNothingAChangeCouldReach()
        {
            var s = FromJson("{\"v\":1,\"zeta\":1}");
            var copy = s.Copy();
            string before = s.json;
            Assert.That(copy.json, Is.EqualTo(before));
            copy.KeyMap["left"].Add("KeyJ");
            copy.PadMap["jump"].Clear();
            copy.Outfit["head"] = "hood";
            copy.Outfit.Jacket = "#000000";
            copy.Outrun.Gentle = true;
            copy["zeta"] = 2.0;
            copy.Fov = 90;
            Assert.That(s.json, Is.EqualTo(before));
        }

        /// <summary>an own outfit's text: name, colours, pieces, lens; the broken ones are gone once it is written</summary>
        [Test]
        public void OwnOutfitsAreWrittenAsBefore()
        {
            const string colours = "\"jacket\":\"#111111\",\"pants\":\"#222222\",\"helmet\":\"#333333\","
                + "\"board\":\"#444444\",\"gloves\":\"#555555\"";
            var s = FromJson("{\"v\":1,\"outfits\":[3,{\"name\":\"Broken\",\"jacket\":4},"
                + $"{{\"lens\":\"blue\",\"onePiece\":true,\"head\":\"hood\",\"hands\":2,\"model\":\"v4\",\"name\":\"Mine\",{colours}}}]}}");
            Assert.That(OwnOutfits.All(s).Select(o => o.Name), Is.EqualTo(new[] { "Mine" }));
            OwnOutfits.Rename(s, "Mine", "Yours");
            Assert.That(s.json, Does.Contain($"\"outfits\":[{{\"name\":\"Yours\",{colours},"
                + "\"head\":\"hood\",\"onePiece\":true,\"lens\":\"blue\"}}]"));
            Assert.That(OwnOutfits.All(FromJson(s.json)).Single().Pieces["onePiece"], Is.EqualTo(true));
        }

        [Test]
        public void AnOutfitReadsByNameAsTheRigDoes()
        {
            var look = RiderLook.FromOutfit(new Outfit { ["head"] = "beanie", ["onePiece"] = true, ["boots"] = 3.0 });
            Assert.That((look.Head, look.OnePiece, look.Boots), Is.EqualTo((HeadPiece.Beanie, true, BootPick.Standard)));
        }
    }
}
