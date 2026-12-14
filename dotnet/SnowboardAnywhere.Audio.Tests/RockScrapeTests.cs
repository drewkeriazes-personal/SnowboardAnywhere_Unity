using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The rock sounds beyond TS: the scrapes no longer loop their 2 s buffer, and the stone scrape under the gravel.</summary>
    public class RockScrapeTests
    {
        const double SR = 48000;

        static float[] Render(Synth synth, double secs)
        {
            var output = new float[(int)(secs * SR)];
            synth.Render(output, 0, output.Length);
            return output;
        }

        static double Rms(float[] x, int from, int len)
        {
            double s = 0;
            for (int i = from; i < from + len; i++) s += x[i] * x[i];
            return Math.Sqrt(s / len);
        }

        static double Correlation(float[] x, int a, int b, int len)
        {
            double ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < len; i++) { ab += x[a + i] * x[b + i]; aa += x[a + i] * x[a + i]; bb += x[b + i] * x[b + i]; }
            return ab / Math.Sqrt(aa * bb);
        }

        [TestCase(Synth.GRIND)]
        [TestCase(Synth.DRAG)]
        [TestCase(Synth.SKID)]
        public void ScrapeDoesNotRepeatEveryTwoSeconds(int scrape)
        {
            var synth = new Synth(SR, new Rng(1).next);
            synth.p[Synth.SGAIN + scrape] = 0.5f;
            var x = Render(synth, 5);
            int len = (int)SR;
            double c = Correlation(x, (int)(0.5 * SR), (int)(2.5 * SR), len);
            TestContext.WriteLine($"scrape {scrape}: correlation 2 s apart {c:F3}, rms {Rms(x, 0, x.Length):F3}");
            Assert.That(Math.Abs(c), Is.LessThan(0.2), "the click buffer loops audibly");
            Assert.That(Rms(x, 0, x.Length), Is.GreaterThan(0.015), "as loud as before (0.017 to 0.025 at this gain)");
        }

        [Test]
        public void StoneScrapeIsSilentAtZeroAndSoundsWhenDriven()
        {
            var synth = new Synth(SR, new Rng(1).next);
            Assert.That(Rms(Render(synth, 0.5), 0, (int)(0.5 * SR)), Is.EqualTo(0), "silent with every gain at 0");
            var st = synth.stone.Params;
            st[StoneScrape.Gain] = 0.18f;
            st[StoneScrape.Rate] = 50;
            st[StoneScrape.Tone] = 1500;
            var x = Render(synth, 2);
            double rms = Rms(x, 0, x.Length);
            TestContext.WriteLine($"stone scrape rms at gain 0.18: {rms:F3}");
            Assert.That(rms, Is.InRange(0.015, 0.06));
            Assert.That(Math.Abs(Correlation(x, 0, (int)SR / 2, (int)SR / 2)), Is.LessThan(0.2), "noise, not a loop");
        }

        [Test]
        public void SquealsOnlyWhenAsked()
        {
            var synth = new Synth(SR, new Rng(1).next);
            var st = synth.stone.Params;
            st[StoneScrape.SquealGain] = 0.25f;
            Assert.That(Rms(Render(synth, 2), 0, (int)(2 * SR)), Is.EqualTo(0), "no squeals at a rate of 0");
            st[StoneScrape.Squeals] = 4;
            var x = Render(synth, 3);
            int W = (int)(SR / 20), loud = 0;
            double top = 0;
            for (int w = 0; w + W <= x.Length; w += W) { double l = Rms(x, w, W); top = Math.Max(top, l); if (l > 0.01) loud++; }
            TestContext.WriteLine($"squeal windows: {loud} of {x.Length / W}, loudest {top:F3}");
            Assert.That(loud, Is.InRange(3, 50), "short squeals, a few a second");
        }

        [Test]
        public void RideDrivesTheStoneScrapeOnRockOnly()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = new Riding { speed = 12, onGround = true, edgeAngle = 0.8, toeSign = 1, skid = 0.6 };
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            var st = audio.synth.stone.Params;
            Assert.That(st[StoneScrape.Gain], Is.EqualTo(0), "no stone on snow");
            Assert.That(st[StoneScrape.Squeals], Is.EqualTo(0));
            r.surface.Rock = 1;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            TestContext.WriteLine(
                $"on rock: gain {st[StoneScrape.Gain]:F3}, rate {st[StoneScrape.Rate]:F1} Hz, squeals {st[StoneScrape.Squeals]:F2}/s");
            Assert.That(st[StoneScrape.Gain], Is.GreaterThan(0.05));
            Assert.That(st[StoneScrape.Squeals], Is.GreaterThan(0), "a hard edge on bare rock squeals now and then");
            r.surface.Rock = 0; r.surface.Scree = 1;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            Assert.That(st[StoneScrape.Squeals], Is.EqualTo(0), "loose scree rolls, it does not squeal");
            Assert.That(st[StoneScrape.Gain], Is.GreaterThan(0));
        }

        /// <summary>
        /// 12 s over rock for listening: speeding up across bare rock with the edge swinging toe to heel, a skid, then
        /// scree. With SBA_ROCK_RENDER=<file> it writes raw float32 mono at 48 kHz for tools/audio_parity/wav.mjs.
        /// </summary>
        [Test, Explicit]
        public void RenderForEars()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = new Riding { onGround = true, toeSign = 1 };
            const int FRAMES = 12 * 60;
            var output = new float[(int)(SR * FRAMES / 60)];
            int per = (int)(SR / 60);
            for (int f = 0; f < FRAMES; f++)
            {
                double t = f / 60.0;
                r.speed = Math.Min(16, 4 + 2 * t);
                r.edgeAngle = 0.9 * Math.Sin(t * 1.3);
                r.skid = t > 5 && t < 7 ? 0.8 : 0.1;
                r.surface.Rock = t < 8 ? 1 : 0.2; r.surface.Scree = t < 8 ? 0 : 0.8;
                audio.Update(r, 1 / 60.0);
                audio.synth.Render(output, f * per, per);
            }
            for (int i = 0; i < output.Length; i++) output[i] *= 0.8f;
            Assert.That(Rms(output, 0, output.Length), Is.GreaterThan(0.01));
            var path = Environment.GetEnvironmentVariable("SBA_ROCK_RENDER");
            if (string.IsNullOrEmpty(path)) return;
            var bytes = new byte[output.Length * 4];
            Buffer.BlockCopy(output, 0, bytes, 0, bytes.Length);
            System.IO.File.WriteAllBytes(path, bytes);
        }

        /// <summary>a rider on the ground at speed; the test sets the surface</summary>
        sealed class Riding : IRideSounds
        {
            public double speed { get; set; }
            public bool onGround { get; set; }
            public bool onLift => false;
            public bool chairPassed => false;
            public bool tuck => false;
            public double treeThump => 0;
            public double edgeAngle { get; set; }
            public double toeSign { get; set; }
            public double hardCarve => 0;
            public double lateralG => 0;
            public double skid { get; set; }
            public double scrape => 0;
            public double landingShock => 0;
            public double slopeDeg => 20;
            public double airTime => 0;
            public double vz => 0;
            public double crashed => 0;
            public string lastHit => "";
            public SurfaceInfo surface { get; } = new SurfaceInfo();
            public SnowState snow { get; } = new SnowState();
            public bool unstrapped => false;
            public bool onFoot => false;
            public double exertion => 0;
            public StrapState strapState => StrapState.None;
            public SkateState skate => SkateState.None;
            public Discipline discipline => Discipline.Board;
            public bool pressing => false;
            public double pressBalance => 0;
        }
    }
}
