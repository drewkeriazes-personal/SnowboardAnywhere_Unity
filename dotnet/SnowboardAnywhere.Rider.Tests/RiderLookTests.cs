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
        public void ComparesByValue()
        {
            Assert.IsTrue(new RiderLook(HeadPiece.Hood, HandPiece.Gloves).Equals(new RiderLook(HeadPiece.Hood, HandPiece.Gloves)));
            Assert.IsFalse(RiderLook.Default.Equals(new RiderLook(HeadPiece.Hood, HandPiece.Gloves)));
        }
    }
}
