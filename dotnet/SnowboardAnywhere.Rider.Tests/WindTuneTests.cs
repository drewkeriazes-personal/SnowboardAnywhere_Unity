using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>
    /// The clothes' flutter knobs: the speed ramp, the loose fits' multiplier, the whole top's share, each part's reach and
    /// the -wind option
    /// </summary>
    public sealed class WindTuneTests
    {
        static readonly FitShape Tight = FitShape.Of(TopFit.Shell, BottomFit.Shell);
        static readonly WindTune D = WindTune.Default;

        [Test]
        public void RampsFromStartToFull()
        {
            Assert.AreEqual(0, D.Flap(0, Tight));
            Assert.AreEqual(0, D.Flap(D.From, Tight), "nothing at a walk");
            Assert.AreEqual(D.Amp, D.Flap(D.Full, Tight), 1e-12, "all of it at cruising");
            Assert.AreEqual(D.Amp, D.Flap(30, Tight), 1e-12, "and no more when faster");
            double last = 0;
            for (double v = D.From + 0.5; v < D.Full; v += 0.5)
            {
                double f = D.Flap(v, Tight);
                Assert.Greater(f, last, $"{v} m/s");
                last = f;
            }
        }

        [Test]
        public void NaNIsCalm() => Assert.AreEqual(0, D.Flap(double.NaN, Tight));

        [TestCase(TopFit.Shell, BottomFit.Shell, false)]
        [TestCase(TopFit.Shell, BottomFit.Slim, false)]
        [TestCase(TopFit.Shell, BottomFit.Baggy, true)]
        [TestCase(TopFit.Puffy, BottomFit.Slim, true)]
        [TestCase(TopFit.Hoodie, BottomFit.Shell, true)]
        [TestCase(TopFit.TallTee, BottomFit.Shell, true)]
        public void LooseFitsBillow(TopFit top, BottomFit bottom, bool loose)
        {
            var fit = FitShape.Of(top, bottom);
            Assert.AreEqual(loose ? D.Amp * D.Baggy : D.Amp, D.Flap(D.Full, fit), 1e-12, $"{top} over {bottom}");
        }

        [Test]
        public void ModelledBodiesBillow()
        {
            var slim = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, TopFit.Shell, BottomFit.Slim);
            Assert.IsFalse(WindTune.Loose(slim.Fit), "the original body takes the pieces' fit");
            foreach (var model in new[] { RiderModel.V1, RiderModel.V2, RiderModel.V3 })
                Assert.IsTrue(WindTune.Loose(slim.WithModel(model).Fit), $"{model} reads as shell over baggy");
            Assert.IsTrue(WindTune.Loose(RiderLook.Default.Fit), "the default rider is baggy");
        }

        [Test]
        public void ParsesAnySubset()
        {
            Assert.AreSame(D, WindTune.Parse(null));
            Assert.AreSame(D, WindTune.Parse(" "));
            var t = WindTune.Parse("amp=0.08, baggy=2");
            Assert.AreEqual(0.08, t.Amp);
            Assert.AreEqual(2, t.Baggy);
            Assert.AreEqual(D.Rate, t.Rate);
            Assert.AreEqual(D.From, t.From);
            Assert.AreEqual(D.Full, t.Full);
            Assert.AreEqual(D.Top, t.Top);
            Assert.AreEqual(0.5, WindTune.Parse("top=0.5").Top);
            var reach = WindTune.Parse("sleeve=0.01,torso=0.02,legs=0");
            Assert.AreEqual((0.01, 0.02, 0.0), (reach.Sleeve, reach.Torso, reach.Legs));
            Assert.AreEqual((D.Sleeve, D.Torso, D.Legs), (t.Sleeve, t.Torso, t.Legs));
            Assert.AreEqual("amp=0.03,rate=1,from=2,full=20,baggy=1,top=0.3,sleeve=0.03,torso=0.04,legs=0.04",
                WindTune.Parse("amp=0.03,rate=1,full=20,baggy=1").ToString());
        }

        [Test]
        public void EveryPartBillowsLessThanASleeveIsWide()
        {
            // the reach is how far cloth stands off what it covers: a few cm, under a sleeve's 7 cm radius on V3
            foreach (double r in new[] { D.Sleeve, D.Torso, D.Legs })
                Assert.That(r, Is.GreaterThan(0).And.LessThanOrEqualTo(0.05), "a reach between none and 5 cm");
            Assert.LessOrEqual(D.Sleeve, D.Torso, "a sleeve has less room than the jacket's body");
        }

        [Test]
        public void TheTopSwaysFromBelowTheCollar()
        {
            Assert.Greater(D.Top, 0, "the whole top moves by default");
            Assert.AreEqual(0, D.TopSway(0), "none at the neck, so the collar stays on it");
            Assert.AreEqual(0, D.TopSway(-0.1), "nor above it");
            Assert.AreEqual(0, D.TopSway(double.NaN));
            Assert.AreEqual(D.Top, D.TopSway(WindTune.CollarRamp), 1e-12, "all of it a collar's height down");
            Assert.AreEqual(D.Top, D.TopSway(0.6), 1e-12, "and the same to the hem");
            double last = 0;
            for (double b = 0.01; b < WindTune.CollarRamp; b += 0.01)
            {
                Assert.Greater(D.TopSway(b), last, $"{b} m under the neck");
                last = D.TopSway(b);
            }
            Assert.AreEqual(0, WindTune.Parse("top=0").TopSway(0.3), "top=0 keeps the jacket still");
        }

        [TestCase("speed=3", TestName = "an unknown knob throws")]
        [TestCase("amp=big", TestName = "a bad number throws")]
        [TestCase("amp", TestName = "a bare name throws")]
        [TestCase("amp=NaN", TestName = "NaN throws")]
        [TestCase("rate=Infinity", TestName = "Infinity throws")]
        [TestCase("baggy=-1", TestName = "a negative value throws")]
        [TestCase("from=12", TestName = "from past full throws")]
        [TestCase("full=2", TestName = "full at from throws")]
        [TestCase("top=1.2", TestName = "top over 1 throws")]
        [TestCase("top=-0.1", TestName = "a negative top throws")]
        [TestCase("sleeve=-0.01", TestName = "a negative reach throws")]
        public void RefusesBadKnobs(string text) => Assert.Throws<FormatException>(() => WindTune.Parse(text));
    }
}
