using System;
using System.Linq;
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
            synth.Render(output, new float[output.Length], 0, output.Length);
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
        public void EdgeBiteIsLouderAndBrighter()
        {
            double Level(float bite)
            {
                var synth = new Synth(SR, new Rng(1).next);
                var st = synth.stone.Params;
                st[StoneScrape.Gain] = 0.18f; st[StoneScrape.Rate] = 50; st[StoneScrape.Tone] = 1500; st[StoneScrape.Bite] = bite;
                var x = Render(synth, 1);
                return Rms(x, 0, x.Length);
            }
            double soft = Level(0), bitten = Level(1);
            TestContext.WriteLine($"stone scrape rms: no bite {soft:F3}, full bite {bitten:F3}");
            Assert.That(bitten, Is.GreaterThan(soft * 1.1));
        }

        [Test]
        public void EachRockCrossingAndLongStretchGetsANewCharacter()
        {
            var synth = new Synth(SR, new Rng(1).next);
            var seen = new System.Collections.Generic.HashSet<int>();
            int last = -1;
            for (int crossing = 0; crossing < 8; crossing++)
            {
                synth.stone.Params[StoneScrape.Gain] = 0.1f;
                Render(synth, 0.5);
                Assert.That(synth.rock.Index, Is.Not.EqualTo(last), $"crossing {crossing} sounds like the last rock");
                last = synth.rock.Index; seen.Add(last);
                synth.stone.Params[StoneScrape.Gain] = 1e-5f; // as RideAudio's ease leaves it, never quite 0
                Render(synth, 0.5);
            }
            TestContext.WriteLine($"rock characters over 8 crossings: {string.Join(",", seen)}");
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(3));
            synth.stone.Params[StoneScrape.Gain] = 0.1f;
            Render(synth, 0.5);
            int start = synth.rock.Index;
            Render(synth, 9);
            Assert.That(synth.rock.Index, Is.Not.EqualTo(start), "a long stretch moves on within 8 s");
        }

        [Test]
        public void RideDrivesTheStoneScrapeOnRockOnly()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = new Riding { speed = 12, onGround = true, edgeAngle = 0.8, toeSign = 1, skid = 0.6 };
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            var st = audio.synth.stone.Params;
            Assert.That(st[StoneScrape.Gain], Is.EqualTo(0), "no stone on snow");
            Assert.That(st[StoneScrape.Bite], Is.EqualTo(0));
            r.surface.Rock = 1;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            TestContext.WriteLine(
                $"on rock: gain {st[StoneScrape.Gain]:F3}, rate {st[StoneScrape.Rate]:F1} Hz, bite {st[StoneScrape.Bite]:F2}");
            Assert.That(st[StoneScrape.Gain], Is.GreaterThan(0.05));
            Assert.That(st[StoneScrape.Bite], Is.GreaterThan(0), "a hard edge on bare rock bites");
            r.surface.Rock = 0; r.surface.Scree = 1;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            Assert.That(st[StoneScrape.Bite], Is.EqualTo(0), "loose scree rolls, the edge does not bite");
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
            var right = new float[output.Length];
            int per = (int)(SR / 60);
            for (int f = 0; f < FRAMES; f++)
            {
                double t = f / 60.0;
                r.speed = Math.Min(16, 4 + 2 * t);
                r.edgeAngle = 0.9 * Math.Sin(t * 1.3);
                r.skid = t > 5 && t < 7 ? 0.8 : 0.1;
                r.surface.Rock = t < 8 ? 1 : 0.2; r.surface.Scree = t < 8 ? 0 : 0.8;
                audio.Update(r, 1 / 60.0);
                audio.synth.Render(output, right, f * per, per);
            }
            for (int i = 0; i < output.Length; i++) output[i] *= 0.8f;
            Assert.That(Rms(output, 0, output.Length), Is.GreaterThan(0.01));
            var path = Environment.GetEnvironmentVariable("SBA_ROCK_RENDER");
            if (string.IsNullOrEmpty(path)) return;
            var bytes = new byte[output.Length * 4];
            Buffer.BlockCopy(output, 0, bytes, 0, bytes.Length);
            System.IO.File.WriteAllBytes(path, bytes);
        }

        [Test]
        public void ARailRingsMetalAndABoxHissesWhileTheSnowGoesQuiet()
        {
            float Gain(RideAudio a, int i) => a.synth.p[i];
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = new Riding { speed = 8, onGround = true, toeSign = 1 };
            r.surface.Groomed = 1; r.snow.groomed = 1;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            float snow = Gain(audio, Synth.GAIN + (int)Synth.L.flowGroom);
            Assert.That(snow, Is.GreaterThan(0.05f), "riding groomed snow");
            audio.log = new System.Collections.Generic.List<Voice>();
            r.grind = JibType.Rail;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            Assert.That(audio.log.Count(v => v.frame == audio.frame - 29), Is.GreaterThanOrEqualTo(3), "the clank on the first frame");
            float railMetal = Gain(audio, Synth.SGAIN + Synth.GRIND), railHiss = Gain(audio, Synth.SGAIN + Synth.SKID);
            Assert.That(Gain(audio, Synth.GAIN + (int)Synth.L.flowGroom), Is.LessThan(snow / 4), "the snow goes quiet");
            Assert.That(railMetal, Is.GreaterThan(0.2f), "the rail rings");
            r.grind = JibType.Box;
            for (int f = 0; f < 30; f++) audio.Update(r, 1 / 60.0);
            Assert.That(Gain(audio, Synth.SGAIN + Synth.SKID), Is.GreaterThan(railHiss + 0.1f), "the box hisses");
            Assert.That(Gain(audio, Synth.SGAIN + Synth.GRIND), Is.LessThan(railMetal / 3), "with little metal");
            r.grind = null;
            for (int f = 0; f < 60; f++) audio.Update(r, 1 / 60.0);
            Assert.That(Gain(audio, Synth.SGAIN + Synth.SKID), Is.LessThan(0.02f), "off the box, the hiss lets go");
        }

        /// <summary>the board creaks from the amber on, quicker the nearer he is to going, on a press and on a rail</summary>
        [Test]
        public void ItCreaksQuickerAsHisBalanceGoes([Values] bool rail)
        {
            int Voices(double balance, JumpMode mode = JumpMode.Real)
            {
                var r = new Rider(null, null) { JumpMode = mode, Speed = 8, OnGround = true };
                if (rail) { r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0); r.Rail.Balance = balance; }
                else { r.Pressing = true; r.PressDir = 1; r.PressBalance = balance; }
                var audio = new RideAudio(SR, new Rng(1).next);
                var heard = new RiderSounds(r);
                for (int f = 0; f < 60; f++) audio.Update(heard, 1 / 60.0);
                audio.log = new System.Collections.Generic.List<Voice>();
                for (int f = 0; f < 180; f++) audio.Update(heard, 1 / 60.0);
                return audio.log.Count;
            }
            int green = Voices(0.2), amber = Voices(0.45), red = Voices(0.9);
            Assert.That(amber, Is.GreaterThan(green + 5));
            Assert.That(red, Is.GreaterThan(1.3 * amber));
            Assert.That(Voices(0.6, JumpMode.Arcade), Is.EqualTo(Voices(0, JumpMode.Arcade)), "Arcade: only a press, and later");
            Assert.That(Voices(double.NaN), Is.EqualTo(green));
        }

        [TestCase(JumpMode.Real, true)]
        [TestCase(JumpMode.Arcade, false)]
        public void TheScrapeComesInAsTheBoardComesRound(JumpMode mode, bool scrapes)
        {
            var r = new Rider(null, null) { JumpMode = mode, Speed = 8, OnGround = true };
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 0, 0, 5, 0);
            var audio = new RideAudio(SR, new Rng(1).next);
            float Skid(double brake)
            {
                r.BrakeAmt = brake;
                for (int f = 0; f < 30; f++) audio.Update(new RiderSounds(r), 1 / 60.0);
                return audio.synth.p[Synth.SGAIN + Synth.SKID];
            }
            float along = Skid(0), half = Skid(0.5), square = Skid(1);
            Assert.That(along, Is.LessThan(0.01f), "a 50-50 only rings");
            Assert.That((half > 0.05f, square > half * 1.5f), Is.EqualTo((scrapes, scrapes)));
        }

        /// <summary>a rider on the ground at speed; the test sets the surface</summary>
        internal sealed class Riding : IRideSounds
        {
            public double speed { get; set; }
            public bool onGround { get; set; }
            public bool onLift { get; set; }
            public bool chairPassed { get; set; }
            public bool tuck { get; set; }
            public double treeThump => 0;
            public double listenerCanopy { get; set; }
            public double edgeAngle { get; set; }
            public double toeSign { get; set; }
            public double hardCarve { get; set; }
            public double lateralG { get; set; }
            public double skid { get; set; }
            public double scrape { get; set; }
            public double landingShock { get; set; }
            public double slopeDeg => 20;
            public double airTime => 0;
            public double vz { get; set; }
            public double crashed { get; set; }
            public string lastHit => "";
            public SurfaceInfo surface { get; } = new SurfaceInfo();
            public SnowState snow { get; } = new SnowState();
            public bool unstrapped => Unstrapped;
            public bool Unstrapped { get; set; }
            public bool onFoot { get; set; }
            public double exertion { get; set; }
            public StrapState strapState => StrapState.None;
            public SkateState skate => SkateState.None;
            public double skateUnclip => Tuning.SkateUnclip;
            public Discipline discipline => Discipline.Board;
            public bool pressing => false;
            public double pressBalance => 0;
            public double tipping { get; set; }
            public JibType? grind { get; set; }
        }
    }
}
