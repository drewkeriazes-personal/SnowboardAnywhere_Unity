using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>Riding as one of the gear room's people: he starts in his own clothes, and the player's outfit comes back after him.</summary>
    public sealed class PeopleTests
    {
        static readonly Row Model = SettingsRows.ById("outfit.model");

        static Game.UI.Settings Again(Game.UI.Settings s)
        {
            var store = new MemorySaveStore();
            s.Save(store);
            return Game.UI.Settings.Load(store);
        }

        static Game.UI.Settings Mine()
        {
            var s = Game.UI.Settings.Defaults();
            (s.Outfit.Jacket, s.Outfit["face"], s.Outfit["boots"], s.GoggleLens) = ("#123456", "custom", "strapless", "purple");
            return s;
        }

        static string[] Colours(Outfit o) => new[] { o.Jacket, o.Pants, o.Helmet, o.Gloves };

        [Test]
        public void EachStartsInHisOwnColoursAndLens()
        {
            foreach (var p in RiderPeople.All)
            {
                var s = Mine();
                s.Outfit.Board = "#abcdef";
                s.Outfit["boardArt"] = "nightMoon";
                Model.set(s, RiderLook.Key(p.Model));
                Assert.That(SettingsRows.ValueText(Model, s, Model.get(s)), Is.EqualTo(p.Label));
                Assert.That(Colours(s.Outfit), Is.EqualTo(Colours(p.Outfit)), p.Label);
                Assert.That((s.GoggleLens, RiderLook.FromOutfit(s.Outfit).Model), Is.EqualTo((p.Lens, p.Model)));
                Assert.That((s.Outfit.Board, s.Outfit["boardArt"]), Is.EqualTo(("#abcdef", (object)"nightMoon")), "the board is yours");
                SettingsRows.ById("outfit.jacket").set(s, "#ffffff");
                Assert.That(s.Outfit.Jacket, Is.EqualTo("#ffffff"), "his colours can be changed");
                Assert.That(Colours(p.Outfit), Has.None.EqualTo("#ffffff"), "on him in the settings, not on everyone who rides as him");
            }
        }

        [TestCase("v4")]
        [TestCase("original")]
        public void YourOutfitComesBackAfterAnyNumberOfThem(string body)
        {
            var s = Mine();
            foreach (var p in RiderPeople.All)
            {
                Model.set(s, RiderLook.Key(p.Model));
                SettingsRows.ById("outfit.jacket").set(s, "#ffffff");
                s = Again(s);
            }
            Model.set(s, body);
            Assert.That((s.Outfit.Jacket, s.Outfit["face"], s.Outfit["boots"], s.GoggleLens, s.Outfit["model"]),
                Is.EqualTo(("#123456", (object)"custom", (object)"strapless", "purple", (object)body)));
            Model.set(s, body == "v4" ? "original" : "v4");
            Assert.That(s.Outfit.Jacket, Is.EqualTo("#123456"), "and it comes back once");
        }

        [Test]
        public void AnOutfitOfYourOwnIsStillPickedAfterwards()
        {
            var s = Mine();
            string name = OwnOutfits.Keep(s).Name;
            Model.set(s, "friend");
            Assert.That(OwnOutfits.Picked(s), Is.Null, "his clothes are not it");
            Model.set(s, "v4");
            Assert.That(OwnOutfits.Picked(s)?.Name, Is.EqualTo(name));
        }

        [Test]
        public void TheRiderPageResetToItsDefaultsLeavesNobodyElsesClothesOn()
        {
            var e = new SettingsEditor(Mine());
            Model.set(e.Live, "local");
            e.Reset("rider");
            var d = Game.UI.Settings.Defaults();
            Assert.That(Colours(e.Live.Outfit), Is.EqualTo(Colours(d.Outfit)));
            Assert.That(Model.get(e.Live), Is.EqualTo("v4"));
            Assert.That(e.Live.GoggleLens, Is.EqualTo("purple"), "the lens worn before him: Camera's setting");
        }

        [Test]
        public void HeHasNoBalaclavaOrHatsToPick()
        {
            var was = RiderPieces.ModelVariants;
            try
            {
                RiderPieces.ModelVariants = m => (m == RiderModel.V4, true);
                var s = Mine();
                Model.set(s, "mate");
                Assert.That(SettingsRows.ById(SettingsRows.Face).off(s), Is.Not.Null);
                Assert.That(GearRows.Shown(s, "outfit.head"), Is.False, "one helmet: nothing to pick");
                Assert.That(GearRows.Shown(s, "outfit.hands"), Is.True);
                var look = RiderLook.FromOutfit(new Outfit { ["model"] = "mate", ["face"] = "rainbow" });
                Assert.That(look.Face, Is.EqualTo(FacePiece.Bare));
            }
            finally { RiderPieces.ModelVariants = was; }
        }

        [Test]
        public void TheMountainIsNotFullOfOneMan()
        {
            Assert.That(RiderPeople.All.Select(p => RiderPeople.Crowd(p.Model)), Is.All.EqualTo(RiderModel.V4));
            Assert.That(RiderPeople.Crowd(RiderModel.Original), Is.EqualTo(RiderModel.Original));
            Assert.That(RiderPeople.Of(RiderModel.V4), Is.Null);
        }
    }
}
