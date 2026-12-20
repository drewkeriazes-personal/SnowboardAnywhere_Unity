using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The lift name signs' numbers (TS world/Lifts.ts updateMarkers): 0.06 m of sign per metre away between 6 and 60 m,
    /// hidden from 1500 m, a 0.6 m bob, and the boardable sign pulsing 12 % at 6 rad/s while the others hold still.
    /// </summary>
    public class LiftSignLookTests
    {
        [TestCase(20, 6, TestName = "near: the 6 m floor")]
        [TestCase(500, 30, TestName = "mid: 0.06 m a metre")]
        [TestCase(1200, 60, TestName = "far: the 60 m cap")]
        public void SizeByDistance(double d, double k) => Assert.AreEqual(k, LiftSignLook.Size(d, false, 0.3), 1e-9);

        [Test]
        public void HiddenFrom1500m()
        {
            Assert.True(LiftSignLook.Shown(1499.9));
            Assert.False(LiftSignLook.Shown(1500), "TS shows d < 1500");
        }

        [Test]
        public void TheBoardableSignPulses()
        {
            double min = double.MaxValue, max = double.MinValue;
            for (double t = 0; t < 2 * Math.PI / 6; t += 0.001)
            {
                Assert.AreEqual(30, LiftSignLook.Size(500, false, t), 1e-9, "a sign you can't board holds its size");
                double k = LiftSignLook.Size(500, true, t);
                min = Math.Min(min, k);
                max = Math.Max(max, k);
            }
            Assert.AreEqual(30 * 0.88, min, 1e-3, "the boardable one shrinks 12 %");
            Assert.AreEqual(30 * 1.12, max, 1e-3, "and grows 12 %");
            Assert.AreEqual(30 * (1 + 0.12 * Math.Sin(6 * 0.1)), LiftSignLook.Size(500, true, 0.1), 1e-9);
        }

        [Test]
        public void BoardableIsOpaque()
        {
            Assert.AreEqual(1, LiftSignLook.Opacity(true));
            Assert.AreEqual(0.85, LiftSignLook.Opacity(false));
        }

        [Test]
        public void BobsBySignAndTime()
        {
            Assert.AreEqual(0.6 * Math.Sin(2 * 1.5 + 300 * 0.01), LiftSignLook.Bob(1.5, 300), 1e-12);
            Assert.AreNotEqual(LiftSignLook.Bob(1.5, 300), LiftSignLook.Bob(1.5, 0), "neighbours along x don't bob as one");
            Assert.AreEqual(14, LiftSignLook.Height, "the sign's foot 14 m over the station");
        }
    }
}
