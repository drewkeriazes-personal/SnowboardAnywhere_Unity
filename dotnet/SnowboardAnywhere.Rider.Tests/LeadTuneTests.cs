using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>The -lead knobs: any subset over the defaults, clamped to the TS sliders' ends; a bad knob throws.</summary>
    public sealed class LeadTuneTests
    {
        [Test]
        public void NothingIsTheDefault()
        {
            Assert.That(LeadTune.Parse(null), Is.EqualTo(LeadTune.Default));
            Assert.That(LeadTune.Parse(" "), Is.EqualTo(LeadTune.Default));
            Assert.That((LeadTune.Default.Upper, LeadTune.Default.Hips, LeadTune.Default.Lag), Is.EqualTo((0.2f, 0.12f, 0.08f)));
        }

        [Test]
        public void AKnobOverTheDefaults()
        {
            var t = LeadTune.Parse("hips=0.25");
            Assert.That((t.Upper, t.Hips, t.Lag), Is.EqualTo((0.2f, 0.25f, 0.08f)));
            t = LeadTune.Parse("UPPER = 0.1 , lag=0");
            Assert.That((t.Upper, t.Hips, t.Lag), Is.EqualTo((0.1f, 0.12f, 0f)));
        }

        [Test]
        public void EachKnobClampsToItsSlider()
        {
            var t = LeadTune.Parse("upper=1,hips=1,lag=1");
            Assert.That((t.Upper, t.Hips, t.Lag), Is.EqualTo((0.4f, 0.3f, 0.3f)));
            t = LeadTune.Parse("upper=-1,hips=-1,lag=-1");
            Assert.That((t.Upper, t.Hips, t.Lag), Is.EqualTo((0f, 0f, 0f)));
        }

        [TestCase(null, 1f)]
        [TestCase("balance=0.5", 0.5f)]
        [TestCase("balance=9", 2f)]
        [TestCase("balance=-1", 0f)]
        public void HowMuchHisBalancingShows(string text, float share)
        {
            Assert.That(LeadTune.Parse(text).Balance, Is.EqualTo(share));
        }

        [TestCase("arms=0.2")]
        [TestCase("upper=fast")]
        [TestCase("upper")]
        [TestCase("upper=NaN")]
        [TestCase("lag=Infinity")]
        public void ABadKnobThrows(string text) => Assert.Throws<FormatException>(() => LeadTune.Parse(text));
    }
}
