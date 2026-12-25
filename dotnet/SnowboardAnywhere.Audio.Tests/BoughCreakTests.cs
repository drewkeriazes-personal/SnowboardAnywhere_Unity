using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The odd bough creak: how often it comes by stand and wind (10 simulated minutes at 60 frames a second on the shipped
    /// wind clock), that it lands on a rising swell, and the voice's shape, level and pan.
    /// </summary>
    public class BoughCreakTests
    {
        const double Frame = 1 / 60.0, TenMinutes = 600, Sr = 48000;

        /// <summary>creaks in 10 minutes in one stand at one wind speed (null: the cover's own wind)</summary>
        static int Count(uint seed, double stand, double? speed, Cover cover = Cover.Storm)
        {
            var creaks = new BoughCreaks(Sr, seed);
            var wind = new WindClock { ForcedSpeed = speed };
            for (double t = 0; t < TenMinutes; t += Frame)
            {
                wind.Advance(Frame);
                creaks.Update(Frame, stand, wind.Speed(cover), wind.Gust);
            }
            return creaks.Fired;
        }

        [Test]
        public void NoneInTheOpen() => Assert.That(Count(1, 0, 8), Is.EqualTo(0));

        [Test]
        public void NoneInStillAir() => Assert.That(Count(1, 1, 2.99), Is.EqualTo(0));

        /// <summary>the card's done-when: about 0.03 a second within 10 %. One 10 minute run at that rate spreads 24 %, so 100 fixed seeds</summary>
        [Test]
        public void AClosedStandAtEightMetresCreaksAboutEveryHalfMinute()
        {
            int seeds = 100;
            double total = Enumerable.Range(1, seeds).Sum(s => Count((uint)s, 1, 8));
            double rate = total / (seeds * TenMinutes);
            Assert.That(rate, Is.EqualTo(BoughCreaks.PeakRate).Within(10).Percent);
            Assert.That(Count(1, 1, 8), Is.InRange(9, 27), "one seed, within two spreads");
        }

        /// <summary>which weather creaks with no forced speed: flurries and storm; broken and overcast only at the peak of a gust</summary>
        [TestCase(Cover.Off, false)] [TestCase(Cover.Cirrus, false)] [TestCase(Cover.Few, false)] [TestCase(Cover.Scattered, false)]
        [TestCase(Cover.Broken, true)] [TestCase(Cover.Overcast, true)] [TestCase(Cover.Flurries, true)] [TestCase(Cover.Storm, true)]
        [TestCase(Cover.SunnySnow, false)]
        public void OnlyAWindyCoverCreaks(Cover cover, bool any)
        {
            double peak = BoughCreaks.Rate(1, WindClock.BaseSpeed(cover));
            Assert.That(peak > 0, Is.EqualTo(any));
            if (cover == Cover.Broken || cover == Cover.Overcast) Assert.That(peak, Is.LessThan(0.2 * BoughCreaks.PeakRate));
            if (cover == Cover.Storm) Assert.That(Count(3, 1, null, cover), Is.GreaterThan(0));
        }

        [Test]
        public void ACreakLandsOnARisingSwell()
        {
            var creaks = new BoughCreaks(Sr, 7);
            var wind = new WindClock();
            double last = double.NaN;
            int checkedCreaks = 0;
            for (double t = 0; t < TenMinutes; t += Frame)
            {
                wind.Advance(Frame);
                if (creaks.Update(Frame, 1, 8, wind.Gust))
                {
                    Assert.That(wind.Gust, Is.GreaterThan(last), $"at {t:F1} s");
                    checkedCreaks++;
                }
                last = wind.Gust;
            }
            Assert.That(checkedCreaks, Is.GreaterThan(5));
        }

        [Test]
        public void NothingOnTheFirstFrame()
        {
            var creaks = new BoughCreaks(Sr, 1);
            Assert.That(creaks.Update(1000, 1, 8, 0.5), Is.False, "owed, but no swell seen yet to rise");
            Assert.That(creaks.Update(Frame, 1, 8, 0.6), Is.True);
        }

        [Test]
        public void OwedCreaksAreDroppedOutOfTheStand()
        {
            var creaks = new BoughCreaks(Sr, 1);
            creaks.Update(Frame, 1, 8, 0.5);
            creaks.Update(1000, 1, 8, 0.4); // a long falling swell: creaks owed
            creaks.Update(Frame, 0, 8, 0.3); // out into the open
            for (int i = 0; i < 100; i++) Assert.That(creaks.Update(Frame, 0.0001, 8, 0.3 + 0.001 * i), Is.False, "none carried into the open");
        }

        [Test]
        public void StillAirDropsOwedCreaksToo()
        {
            var creaks = new BoughCreaks(Sr, 1);
            creaks.Update(Frame, 1, 8, 0.5);
            creaks.Update(1000, 1, 8, 0.4);
            creaks.Update(Frame, 1, 2, 0.3);
            Assert.That(creaks.Update(Frame, 1, 3.1, 0.31), Is.False);
        }

        [Test]
        public void AtMostThreeOwedAndNeverOverlapping()
        {
            var creaks = new BoughCreaks(Sr, 1);
            creaks.Update(Frame, 1, 8, 0);
            creaks.Update(10000, 1, 8, 0); // about 300 due
            double gust = 0, sinceLast = double.PositiveInfinity;
            int fired = 0;
            for (int i = 0; i < 60 * 30; i++)
            {
                sinceLast += Frame;
                gust += 1e-4;
                if (!creaks.Update(Frame, 1, 8, gust)) continue;
                Assert.That(sinceLast, Is.GreaterThanOrEqualTo(BoughCreaks.MinGap - 1e-9));
                Assert.That(creaks.Last.Duration, Is.LessThan(BoughCreaks.MinGap));
                sinceLast = 0;
                fired++;
            }
            Assert.That(fired, Is.InRange(BoughCreaks.MaxOwed, BoughCreaks.MaxOwed + 2), "the three held, then the odd new one");
        }

        [Test]
        public void ABadInputIsQuietAndTheNextGoodFrameWorks()
        {
            var creaks = new BoughCreaks(Sr, 1);
            creaks.Update(Frame, 1, 8, 0.5);
            Assert.DoesNotThrow(() =>
            {
                foreach (var bad in new[] { double.NaN, double.PositiveInfinity })
                {
                    Assert.That(creaks.Update(1000, bad, 8, 0.6), Is.False);
                    Assert.That(creaks.Update(1000, 1, bad, 0.7), Is.False);
                }
                Assert.That(creaks.Update(double.NaN, 1, 8, 0.8), Is.False);
                Assert.That(creaks.Update(-1, 1, 8, 0.9), Is.False);
                Assert.That(creaks.Update(1000, 1, 8, double.NaN), Is.False);
            });
            Assert.That(BoughCreaks.Rate(double.NaN, 8), Is.EqualTo(0));
            creaks.Update(1000, 1, 8, 0.1);
            Assert.That(creaks.Update(Frame, 1, 8, 0.2), Is.True);
        }

        /// <summary>render every creak started in a closed stand, one 512-sample block at a time, as the audio thread does</summary>
        static (float[] left, float[] right, BoughCreak creak) RenderOne(uint seed)
        {
            var creaks = new BoughCreaks(Sr, seed);
            creaks.Update(Frame, 1, 8, 0.1);
            creaks.Update(1000, 1, 8, 0.05);
            Assert.That(creaks.Update(Frame, 1, 8, 0.2), Is.True);
            int n = (int)(1.5 * Sr), block = 512;
            var left = new float[n]; var right = new float[n];
            var l = new float[block]; var r = new float[block];
            for (int at = 0; at < n; at += block)
            {
                Array.Clear(l, 0, block); Array.Clear(r, 0, block);
                int count = Math.Min(block, n - at);
                creaks.Render(l, r, count);
                Array.Copy(l, 0, left, at, count); Array.Copy(r, 0, right, at, count);
            }
            return (left, right, creaks.Last);
        }

        [TestCase(1u)] [TestCase(2u)] [TestCase(3u)] [TestCase(4u)] [TestCase(5u)]
        public void TheVoiceIsShapedAndPlaced(uint seed)
        {
            var (left, right, c) = RenderOne(seed);
            Assert.That(c.RateFrom, Is.InRange(25, 70)); Assert.That(c.RateTo, Is.InRange(25, 70));
            Assert.That(c.Band, Is.InRange(350, 900)); Assert.That(c.Hold, Is.InRange(0.3, 1));
            Assert.That(c.Gain, Is.InRange(0.02, 0.05)); Assert.That(c.Pan, Is.InRange(-0.8, 0.8));

            int end = (int)Math.Round(c.Duration * Sr);
            Assert.That(left.Skip(end).Concat(right.Skip(end)).All(x => x == 0), "silent once ended");
            Assert.That(left.Take(end).Any(x => x != 0), "it sounds");

            // equal power: each side's level follows the pan
            double a = (c.Pan + 1) * Math.PI / 4, ratio = Rms(right) / Rms(left);
            Assert.That(ratio, Is.EqualTo(Math.Tan(a)).Within(1e-3).Percent);

            // the level at the ear: the summed channels' peak, back through the pan, near the gain
            double peak = Enumerable.Range(0, end).Max(i => Math.Abs(left[i] * Math.Cos(a) + right[i] * Math.Sin(a)));
            Assert.That(peak / c.Gain, Is.InRange(0.8, 1.25), "the filtered peak about the gain");
        }

        [Test]
        public void TheEnvelopeRisesHoldsAndFalls()
        {
            var (_, _, c) = RenderOne(1);
            Assert.That(c.Envelope(0), Is.EqualTo(0));
            Assert.That(c.Envelope(BoughCreak.Attack / 2), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(c.Envelope(BoughCreak.Attack + c.Hold / 2), Is.EqualTo(1));
            Assert.That(c.Envelope(c.Duration - BoughCreak.Release / 2), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(c.Envelope(c.Duration + 1), Is.EqualTo(0));
        }

        /// <summary>energy in the two resonances, not spread across the band like noise: more at the body band than an octave below it</summary>
        [Test]
        public void ItRingsAtTheBoughsResonances()
        {
            var (left, right, c) = RenderOne(2);
            var mono = left.Zip(right, (l, r) => (double)(l + r)).ToArray();
            Assert.That(Goertzel(mono, c.Band, 40), Is.GreaterThan(4 * Goertzel(mono, c.Band / 2, 40)));
        }

        static double Rms(float[] x) => Math.Sqrt(x.Sum(v => (double)v * v) / x.Length);

        /// <summary>energy within +-<paramref name="width"/> Hz of <paramref name="f"/>, in 5 Hz steps</summary>
        static double Goertzel(double[] x, double f, double width)
        {
            double sum = 0;
            for (double g = f - width; g <= f + width; g += 5)
            {
                double w = 2 * Math.PI * g / Sr, coeff = 2 * Math.Cos(w), s1 = 0, s2 = 0;
                foreach (var v in x) { double s0 = v + coeff * s1 - s2; s2 = s1; s1 = s0; }
                sum += s1 * s1 + s2 * s2 - coeff * s1 * s2;
            }
            return sum;
        }
    }
}
