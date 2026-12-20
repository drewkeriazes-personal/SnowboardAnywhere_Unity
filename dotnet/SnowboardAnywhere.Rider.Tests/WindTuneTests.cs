using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>The clothes' flutter knobs: the speed ramp, the loose fits' multiplier and the -wind option</summary>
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
            Assert.AreEqual("amp=0.03,rate=1,from=2,full=20,baggy=1", WindTune.Parse("amp=0.03,rate=1,full=20,baggy=1").ToString());
        }

        [TestCase("speed=3", TestName = "an unknown knob throws")]
        [TestCase("amp=big", TestName = "a bad number throws")]
        [TestCase("amp", TestName = "a bare name throws")]
        [TestCase("amp=NaN", TestName = "NaN throws")]
        [TestCase("rate=Infinity", TestName = "Infinity throws")]
        [TestCase("baggy=-1", TestName = "a negative value throws")]
        [TestCase("from=12", TestName = "from past full throws")]
        [TestCase("full=2", TestName = "full at from throws")]
        public void RefusesBadKnobs(string text) => Assert.Throws<FormatException>(() => WindTune.Parse(text));
    }
}
