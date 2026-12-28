using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>RiderLook read from the outfit setting: each piece by name, and the default for anything this build has no piece for</summary>
    public sealed class RiderLookTests
    {
        static RiderLook Of(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v;
            return RiderLook.FromOutfit(d);
        }

        [Test]
        public void ReadsEachPiece()
        {
            Assert.AreEqual(new RiderLook(HeadPiece.Beanie, HandPiece.Mitts), Of(("head", "beanie"), ("hands", "mitts")));
            Assert.AreEqual(HeadPiece.Hood, Of(("head", "hood")).Head);
            Assert.AreEqual(HeadPiece.Bare, Of(("head", "bare")).Head);
            Assert.AreEqual("beanie", RiderLook.Key(HeadPiece.Beanie));
        }

        [TestCase(null, TestName = "a missing piece is the default")]
        [TestCase("crown", TestName = "an unknown piece is the default")]
        [TestCase("1", TestName = "a number string is the default, even one a member has")]
        [TestCase("7", TestName = "a number string no member has is the default")]
        public void UnknownIsDefault(string head)
        {
            var look = head == null ? Of() : Of(("head", head), ("hands", head));
            Assert.AreEqual(RiderLook.Default, look);
        }

        [Test]
        public void NullOutfitAndNonStringsAreDefault()
        {
            Assert.AreEqual(RiderLook.Default, RiderLook.FromOutfit(null));
            Assert.AreEqual(RiderLook.Default, Of(("head", 2.0), ("hands", true)));
        }

        [Test]
        public void ReadsTheFit()
        {
            var look = Of(("top", "tallTee"), ("bottom", "slim"), ("onePiece", true));
            Assert.AreEqual((TopFit.TallTee, BottomFit.Slim, true), (look.Top, look.Bottom, look.OnePiece));
            Assert.AreEqual((TopFit.Shell, BottomFit.Baggy, false), (RiderLook.Default.Top, RiderLook.Default.Bottom, RiderLook.Default.OnePiece),
                "FEAT-596: the default is a shell over baggy pants");
            var odd = Of(("top", "cape"), ("bottom", "2"), ("onePiece", "yes"));
            Assert.AreEqual(RiderLook.Default, odd, "an unknown fit or a non-bool one-piece is the default");
            Assert.AreEqual("tallTee", RiderLook.Key(TopFit.TallTee));
        }

        [Test]
        public void FitTable()
        {
            var baggy = FitShape.Of(TopFit.Shell, BottomFit.Baggy);
            var slim = FitShape.Of(TopFit.Shell, BottomFit.Slim);
            Assert.Greater(baggy.Shin, 1); Assert.Less(slim.Shin, 1);
            Assert.IsTrue(baggy.BootRing && baggy.DropCrotch);
            Assert.Less(0.092 * baggy.Thigh, 0.115, "a baggy thigh stays inside the deck clearance");
            Assert.AreEqual(0.08f, FitShape.Of(TopFit.Hoodie, BottomFit.Shell).HemDrop, 1e-6);
            Assert.AreEqual(0.25f, FitShape.Of(TopFit.TallTee, BottomFit.Shell).HemDrop, 1e-6);
            Assert.IsTrue(FitShape.Of(TopFit.Hoodie, BottomFit.Shell).Hood);
        }

        [Test]
        public void ReadsTheModel()
        {
            Assert.AreEqual(RiderModel.V4, RiderLook.Default.Model, "the latest rider");
            Assert.AreEqual(RiderModel.Original, Of(("model", "original")).Model, "the code-built one when picked");
            Assert.AreEqual(RiderModel.V4, Of(("model", "v9")).Model, "a round this build does not have is the default");
            Assert.AreEqual(RiderModel.V4, Of(("model", "0")).Model, "never by number");
            Assert.AreEqual("v4", RiderLook.Key(RiderModel.V4));
            foreach (string retired in new[] { "v1", "v2", "v3" })
                Assert.AreEqual(RiderLook.Default, Of(("model", retired)), $"a saved {retired} rides as the model there is");
        }

        [Test]
        public void ReadsTheBalaclava()
        {
            RiderLook V4(params (string k, object v)[] kv) => Of(kv).WithModel(RiderModel.V4);
            Assert.AreEqual((FacePiece.Bare, (int?)null), (V4().Face, V4().FaceTint), "none until the player picks one: his own skin");
            Assert.AreEqual(FacePiece.Bare, V4(("face", "scarf")).Face, "unknown is bare");
            Assert.AreEqual(FacePiece.Black, V4(("face", "black"), ("faceColor", "#00ff00")).Face);
            Assert.AreNotEqual(0x00ff00, V4(("face", "black"), ("faceColor", "#00ff00")).FaceTint, "only custom takes the picked colour");
            Assert.AreEqual(FacePiece.Rainbow, V4(("face", "rainbow")).Face);
            Assert.AreEqual(0x12abef, V4(("face", "custom"), ("faceColor", "#12ABef")).FaceTint);
            foreach (object bad in new object[] { null, "", "red", "#12abe", "#12abeg", "#+2abef", 5.0 })
                Assert.AreEqual(0xef4444, V4(("face", "custom"), ("faceColor", bad)).FaceTint, $"{bad ?? "null"}: the default colour");
            Assert.AreEqual(0xef4444, V4(("face", "custom")).FaceTint, "custom with no colour picked yet");
        }

        [Test]
        public void BalaclavaIsTheModelsAndItsColourNeverRebuildsTheRig()
        {
            var original = Of(("model", "original"), ("face", "custom"), ("faceColor", "#123456"));
            Assert.AreEqual((FacePiece.Bare, (int?)null), (original.Face, original.FaceTint), "Original has none");
            Assert.AreEqual(0x123456, original.WithModel(RiderModel.V4).FaceTint, "the pick is kept for the model that has it");
            RiderLook Custom(string hex) => Of(("model", "v4"), ("face", "custom"), ("faceColor", hex));
            Assert.AreEqual(Custom("#123456"), Custom("#654321"), "a turn of the wheel paints, it does not rebuild");
            Assert.AreNotEqual(Custom("#123456"), Of(("model", "v4")), "putting it on does");
            Assert.AreNotEqual(Custom("#123456"), Of(("model", "v4"), ("face", "rainbow")));
        }

        [Test]
        public void ModelHasItsOwnFit()
        {
            var slim = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, TopFit.Puffy, BottomFit.Slim, model: RiderModel.Original);
            Assert.Less(slim.Fit.Shin, 1);
            Assert.AreEqual(FitShape.Of(TopFit.Shell, BottomFit.Baggy).Shin, slim.WithModel(RiderModel.V4).Fit.Shin,
                "a model's wide pants keep the baggy deck clearance whatever the Bottom pick");
        }

        [Test]
        public void ComparesByValue()
        {
            Assert.IsTrue(new RiderLook(HeadPiece.Hood, HandPiece.Gloves).Equals(new RiderLook(HeadPiece.Hood, HandPiece.Gloves)));
            Assert.IsFalse(RiderLook.Default.Equals(new RiderLook(HeadPiece.Hood, HandPiece.Gloves)));
            Assert.IsFalse(RiderLook.Default.Equals(RiderLook.Default.WithModel(RiderModel.Original)), "a model switch rebuilds the rig");
            Assert.AreNotEqual(RiderLook.Default.GetHashCode(), RiderLook.Default.WithModel(RiderModel.Original).GetHashCode());
        }

        [Test]
        public void PlainGearUnlessPicked()
        {
            Assert.AreEqual((BoardArt.Plain, BootPick.Standard), (Of().Board, Of().Boots), "a save from before the boards");
            foreach (object bad in new object[] { null, "surfboard", "1", "mini" })
                Assert.AreEqual(BoardArt.Plain, Of(("boardArt", bad)).Board, $"{bad ?? "null"}");
            Assert.AreEqual(BootPick.Standard, Of(("boots", "clogs")).Boots);
        }

        [Test]
        public void GearIsReadKeptOverABodyAndRebuildsTheRig()
        {
            foreach (var body in new[] { "original", "v4" })
            {
                var plain = Of(("model", body));
                var moon = Of(("model", body), ("boardArt", "nightMoon"));
                var dial = Of(("model", body), ("boots", "strapless"));
                Assert.AreEqual(BoardArt.NightMoon, moon.Board);
                Assert.AreEqual(BootPick.Strapless, dial.Boots);
                Assert.AreNotEqual(plain, moon, "another board is another rig");
                Assert.AreNotEqual(plain, dial);
                Assert.AreEqual(BoardArt.NightMoon, moon.WithModel(RiderModel.V4).Board, "kept over a change of body");
                Assert.AreEqual(BootPick.Strapless, dial.WithModel(RiderModel.Original).Boots);
            }
        }

        [Test]
        public void EveryDesignHasItsLengthAndColourAndThePlainBoardNeither()
        {
            Assert.IsNull(BoardShape.Of(BoardArt.Plain), "it takes the outfit's colour");
            foreach (BoardArt art in System.Enum.GetValues(typeof(BoardArt)))
            {
                if (art == BoardArt.Plain) continue;
                var s = BoardShape.Of(art);
                Assert.IsNotNull(s, $"{art}");
                Assert.That(s.Value.Length, Is.InRange(art == BoardArt.Mini ? 0.8f : 1.4f, art == BoardArt.Mini ? 1 : 1.65f), $"{art}");
                StringAssert.IsMatch("^#[0-9a-f]{6}$", s.Value.Colour);
            }
        }
    }
}
