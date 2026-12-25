using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The wind's mix as a pure function: the open wind gives way to the boughs as the stand closes</summary>
    public class ForestMixTests
    {
        static readonly double[] Winds = { 0, 1, 2, 3, 5, 7, 8, 12, 30 };

        [Test]
        public void NoSoughInTheOpen()
        {
            foreach (double u in Winds)
            foreach (double load in new[] { 0, 0.5, 1 })
                Assert.That(ForestMix.Of(0, u, load).SoughGain, Is.EqualTo(0), $"{u} m/s, load {load}");
        }

        [Test]
        public void TheEarWindFallsAtLeast80PercentIntoTheStand()
        {
            foreach (double u in Winds)
            {
                double open = ForestMix.Of(0, u, 0).EarGain, closed = ForestMix.Of(1, u, 0).EarGain;
                Assert.That(closed, Is.LessThanOrEqualTo(0.2 * open), $"{u} m/s");
                Assert.That(ForestMix.Of(0.5, u, 0).EarGain, Is.EqualTo(0.25 * open).Within(1e-12), "the square of the open share");
            }
            Assert.That(ForestMix.Of(0, 30, 0).EarGain, Is.EqualTo(ForestMix.EarCap), "capped");
            Assert.That(ForestMix.Of(0, 5, 0).EarGain, Is.EqualTo(0.075).Within(1e-12), "0.003 U^2");
        }

        [Test]
        public void TheSoughRisesWithTheStandAndTheWind()
        {
            Assert.That(ForestMix.Of(1, 8, 0).SoughGain, Is.EqualTo(ForestMix.SoughPeak).Within(1e-12), "full at 8 m/s, closed, bare");
            Assert.That(ForestMix.Of(1, 30, 0).SoughGain, Is.EqualTo(ForestMix.SoughPeak).Within(1e-12), "no louder past 8 m/s");
            Assert.That(ForestMix.Of(0.5, 8, 0).SoughGain, Is.EqualTo(0.5 * ForestMix.SoughPeak).Within(1e-12));
            Assert.That(ForestMix.Of(1, 4, 0).SoughGain, Is.EqualTo(ForestMix.SoughPeak * Math.Pow(0.5, 1.5)).Within(1e-12));
            Assert.That(ForestMix.Of(1, 0, 0).SoughGain, Is.EqualTo(0), "still air");
        }

        [TestCase(3, 400)] [TestCase(7, 900)]
        public void TheNeedleBandFollowsTheWind(double u, double hz)
        {
            Assert.That(ForestMix.Of(1, u, 0).SoughCentre, Is.EqualTo(hz).Within(15), "130 U: a 1.5 mm needle, Strouhal 0.2");
        }

        [Test]
        public void TheNeedleBandStaysInThePinesRange()
        {
            Assert.That(ForestMix.SoughCentre(0), Is.EqualTo(ForestMix.SoughLow));
            Assert.That(ForestMix.SoughCentre(30), Is.EqualTo(ForestMix.SoughHigh));
            Assert.That(ForestMix.Of(0, 5, 0).EarCutoff, Is.EqualTo(250), "150 + 20 U");
        }

        [Test]
        public void ALoadedForestSighsDarkerAndQuieter()
        {
            ForestLevels bare = ForestMix.Of(1, 8, 0), laden = ForestMix.Of(1, 8, 1);
            Assert.That(laden.DarkCutoff, Is.LessThan(bare.DarkCutoff));
            Assert.That((bare.DarkCutoff, laden.DarkCutoff), Is.EqualTo((4000.0, 2000.0)));
            Assert.That(laden.SoughGain, Is.EqualTo(0.6 * bare.SoughGain).Within(1e-12));
        }

        [Test]
        public void SquallsOnlyAbove5MetresASecond()
        {
            Assert.That(ForestMix.Of(0, 5, 0).Squall, Is.EqualTo(0));
            Assert.That(ForestMix.Of(0, 4, 0).Squall, Is.EqualTo(0));
            Assert.That(ForestMix.Of(0, 6.5, 0).Squall, Is.InRange(0.01, 0.99));
            Assert.That(ForestMix.Of(0, 8, 0).Squall, Is.EqualTo(1));
        }

        /// <summary>light snow falling in calm sun is hushed: at the peak of its gusts the wind is a breath, and it never squalls</summary>
        [Test]
        public void SunnySnowIsHushed()
        {
            double sunny = WindClock.BaseSpeed(Cover.SunnySnow), light = WindClock.BaseSpeed(Cover.Flurries);
            foreach (double stand in new[] { 0, 0.5, 1 })
            {
                ForestLevels s = ForestMix.Of(stand, sunny, 0.6), l = ForestMix.Of(stand, light, 0.6);
                TestContext.WriteLine($"stand {stand}: ear wind {s.EarGain:F4} (light snow {l.EarGain:F4}), "
                    + $"sough {s.SoughGain:F4} ({l.SoughGain:F4})");
                Assert.That(s.EarGain, Is.LessThanOrEqualTo(0.02));
                Assert.That(s.SoughGain, Is.LessThanOrEqualTo(0.02));
                Assert.That(s.EarGain + s.SoughGain, Is.LessThan(0.5 * (l.EarGain + l.SoughGain)), "under half of light snow's");
                Assert.That(s.Squall, Is.EqualTo(0));
            }
        }

        /// <summary>6 in of new snow at the edge of the trees (deep in them it lies soft already) takes the top off the ride, as the powder in it grows</summary>
        [Test]
        public void TheNewSnowSoftensTheRideInTheTrees()
        {
            SnowState Lying(double newSnow, SnowDay day) => SnowConditions.snowAt(new SurfaceInfo { Canopy = 0.2 },
                new[] { 0.3, 0, 0.95 }, 2900, new SnowWorld { newSnow = newSnow, day = day }, new SnowState());
            double Shelf(SnowState s) => ForestMix.ShelfDb(1, ForestMix.Soft(s), ForestMix.Hard(s));
            Assert.That(Shelf(Lying(0.6, SnowDay.fresh)), Is.LessThan(Shelf(Lying(0, SnowDay.mid))));
        }

        [TestCase(double.NaN, 8, 0)] [TestCase(1, double.NaN, 0)] [TestCase(1, 8, double.NaN)]
        [TestCase(double.PositiveInfinity, 8, 0)] [TestCase(1, double.PositiveInfinity, 0)] [TestCase(1, -5, 0)]
        [TestCase(-1, 8, 0)] [TestCase(2, 8, 0)] [TestCase(1, 8, 3)] [TestCase(1, 8, -1)]
        public void BadInputStaysFiniteAndInRange(double stand, double u, double load)
        {
            var m = ForestMix.Of(stand, u, load);
            foreach (double v in new[] { m.EarGain, m.EarCutoff, m.Squall, m.SoughGain, m.SoughCentre, m.DarkCutoff })
                Assert.That(double.IsFinite(v), Is.True);
            Assert.That(m.EarGain, Is.InRange(0, ForestMix.EarCap));
            Assert.That(m.SoughGain, Is.InRange(0, ForestMix.SoughPeak));
            Assert.That(m.DarkCutoff, Is.InRange(2000, 4000));
            if (double.IsNaN(stand)) Assert.That(m.SoughGain, Is.EqualTo(0), "a NaN stand reads as the open");
            if (!double.IsFinite(u) || u < 0) Assert.That((m.EarGain, m.SoughGain), Is.EqualTo((0.0, 0.0)), "no wind reads as still air");
        }
    }
}
