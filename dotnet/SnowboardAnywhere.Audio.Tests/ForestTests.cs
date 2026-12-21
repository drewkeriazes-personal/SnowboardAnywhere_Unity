using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>FEAT-520: the forest on the rider's own sounds: the mix, the shelf, the tail and the routing, rendered offline.</summary>
    public class ForestTests
    {
        const double SR = 48000;

        // ---------------------------------------------------------------- the mix

        [Test]
        public void MixValuesAreTheCards()
        {
            Assert.That(ForestMix.ShelfDb(1, 1, 0), Is.EqualTo(-4), "hushed on powder in a closed stand");
            Assert.That(ForestMix.ShelfDb(0, 1, 0), Is.EqualTo(0), "no hush in the open");
            Assert.That(ForestMix.ShelfDb(0, 0, 1), Is.EqualTo(2), "ice is bright anywhere");
            Assert.That(ForestMix.WetHz(0, 0), Is.EqualTo(2500));
            Assert.That(ForestMix.WetHz(1, 0), Is.EqualTo(1500));
            Assert.That(ForestMix.WetHz(0, 1), Is.EqualTo(6000));
            Assert.That(ForestMix.WetGain(0, 0, 1), Is.EqualTo(0), "the open is dry");
            Assert.That(ForestMix.WetGain(1, 0, 0), Is.EqualTo(0.12).Within(1e-12));
            Assert.That(ForestMix.WetGain(1, 1, 0), Is.EqualTo(0.06).Within(1e-12));
            Assert.That(ForestMix.WetGain(1, 0, 1), Is.EqualTo(0.156).Within(1e-12));
            Assert.That(ForestMix.Stand(0.3, 1), Is.EqualTo(0.8).Within(1e-12), "the rider's canopy where the grid is thin");
            Assert.That(ForestMix.Stand(0.9, 1), Is.EqualTo(0.9).Within(1e-12));
            var s = new SnowState { powder = 0.7, ice = 0.2, chop = 0.4 };
            Assert.That(ForestMix.Soft(s), Is.EqualTo(0.7).Within(1e-12));
            Assert.That(ForestMix.Hard(s), Is.EqualTo(0.4).Within(1e-12));
        }

        [Test]
        public void MixClampsAndReadsNaNAsNothing()
        {
            Assert.That(ForestMix.WetGain(double.NaN, 0, 0), Is.EqualTo(0));
            Assert.That(ForestMix.WetGain(5, -1, double.PositiveInfinity), Is.EqualTo(0.12 * 1.3).Within(1e-12));
            Assert.That(ForestMix.ShelfDb(double.NaN, double.NaN, double.NaN), Is.EqualTo(0));
            Assert.That(ForestMix.WetHz(double.NaN, double.NaN), Is.EqualTo(2500));
            Assert.That(ForestMix.Stand(double.NaN, double.NaN), Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- the ride

        static RockScrapeTests.Riding Carving() => new RockScrapeTests.Riding { speed = 12, onGround = true, edgeAngle = 0.6, toeSign = 1 };

        static (float[] l, float[] r) Ride(RideAudio audio, IRideSounds r, double secs)
        {
            int per = (int)(SR / 60), frames = (int)(secs * 60);
            var l = new float[per * frames]; var rr = new float[per * frames];
            for (int f = 0; f < frames; f++) { audio.Update(r, 1 / 60.0); audio.synth.Render(l, rr, f * per, per); }
            return (l, rr);
        }

        [Test]
        public void TheOpenHasNoWetEnergy()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = Carving();
            r.snow.powder = 1; r.snow.groomed = 0; r.surface.Canopy = 0; r.listenerCanopy = 0;
            var (l, rr) = Ride(audio, r, 2);
            Assert.That(Rms(l, 0, l.Length), Is.GreaterThan(0.01), "the ride sounds");
            for (int i = 0; i < l.Length; i++) Assert.That(rr[i], Is.EqualTo(l[i]), $"left and right differ at {i}: a tail in the open");
            Assert.That(audio.synth.forest.Idle, Is.True, "the convolver never ran");
        }

        [Test]
        public void TheTreesAddAWideTail()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = Carving();
            r.listenerCanopy = 1;
            var (l, rr) = Ride(audio, r, 2);
            double diff = 0;
            for (int i = 0; i < l.Length; i++) diff += (l[i] - rr[i]) * (l[i] - rr[i]);
            Assert.That(Math.Sqrt(diff / l.Length), Is.GreaterThan(1e-3), "the decorrelated tail makes left and right differ");
            Assert.That(audio.synth.forest.Params[ForestBus.WetGain], Is.EqualTo(0.12f).Within(1e-4f), "groomed, closed stand");
        }

        [Test]
        public void ForestOffIsTheMonoMix()
        {
            var on = new RideAudio(SR, new Rng(1).next) { Forest = false };
            var r = Carving();
            r.listenerCanopy = 1; r.snow.ice = 1; r.snow.groomed = 0;
            var (l, rr) = Ride(on, r, 1);
            for (int i = 0; i < l.Length; i++) Assert.That(rr[i], Is.EqualTo(l[i]));
            Assert.That(Rms(l, 0, l.Length), Is.GreaterThan(0.01));
        }

        [Test]
        public void AnIcePatchEasesTheTailBrighter()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = Carving();
            r.listenerCanopy = 1; r.snow.groomed = 0; r.snow.powder = 1;
            for (int f = 0; f < 60; f++) audio.Update(r, 1 / 60.0);
            var fp = audio.synth.forest.Params;
            Assert.That(fp[ForestBus.WetHz], Is.EqualTo(1500).Within(1));
            Assert.That(fp[ForestBus.ShelfDb], Is.EqualTo(-4).Within(0.01));
            r.snow.powder = 0; r.snow.ice = 1;
            audio.Update(r, 1 / 60.0);
            Assert.That(fp[ForestBus.WetHz], Is.InRange(1501, 3000), "one frame moves it part way, not the whole step");
            for (int f = 0; f < 60; f++) audio.Update(r, 1 / 60.0);
            Assert.That(fp[ForestBus.WetHz], Is.EqualTo(6000).Within(1));
            audio.Update(r, double.NaN);
            audio.Update(r, 1 / 60.0);
            Assert.That(fp[ForestBus.WetHz], Is.EqualTo(6000).Within(1), "a NaN frame leaves the inputs alone");
        }

        [Test]
        public void TheRidersCanopyIsEasedLikeTheLight()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = Carving();
            r.surface.Canopy = 1;
            audio.Update(r, 0.1);
            double want = ForestMix.WetGain(ForestMix.RiderShare * 0.15, 0, 0);
            Assert.That(audio.synth.forest.Params[ForestBus.WetGain], Is.EqualTo(want).Within(1e-6), "0.1 s at 1.5 / s is 15 % of the way");
            for (int f = 0; f < 600; f++) audio.Update(r, 1 / 60.0);
            Assert.That(audio.synth.forest.Params[ForestBus.WetGain], Is.EqualTo(0.12 * ForestMix.RiderShare).Within(1e-4));
        }

        [Test]
        public void OneShotsKeepTheirRoute()
        {
            var audio = new RideAudio(SR, new Rng(1).next) { log = new List<Voice>() };
            var r = Carving();
            audio.Update(r, 1 / 60.0);
            audio.Chime();
            audio.TreePuff(0.5, 40, -0.5);
            r.onGround = false;
            audio.Update(r, 1 / 60.0); // a jump: the rider's
            for (int f = 0; f < 20; f++) audio.Update(r, 1 / 60.0); // the chime's second tone, 0.12 s later
            var chimes = audio.log.FindAll(v => v.tone && (v.arg == 880 || v.arg == 1320));
            Assert.That(chimes.Count, Is.EqualTo(2));
            Assert.That(chimes.TrueForAll(v => !v.self && v.send == 0), Is.True, "both chime tones go past the bus, the late one too");
            var puff = audio.log.FindAll(v => !v.tone && v.filter == FilterType.lowpass && !v.self);
            Assert.That(puff.Count, Is.EqualTo(1));
            Assert.That(puff[0].send, Is.EqualTo(1.0).Within(1e-12), "0.2 + 0.02 per metre at 40 m");
            Assert.That(puff[0].pan, Is.EqualTo(-0.5));
            Assert.That(audio.log.Exists(v => v.tone && v.osc == OscType.sawtooth && v.self), Is.True, "the jump is the rider's");
        }

        [Test]
        public void PanKeepsTheCentreAndIsEqualPower()
        {
            Voice.Pan(0, out var l, out var r);
            Assert.That((l, r), Is.EqualTo((1f, 1f)).Within(1e-6f));
            Voice.Pan(-1, out l, out r);
            Assert.That(l, Is.EqualTo((float)Math.Sqrt(2)).Within(1e-6f));
            Assert.That(r, Is.EqualTo(0).Within(1e-6f));
            Voice.Pan(0.3, out l, out r);
            Assert.That(l * l + r * r, Is.EqualTo(2).Within(1e-5), "equal power");
        }

        // ---------------------------------------------------------------- the bus

        static ForestBus Bus(double sr, double stand, double soft, double hard)
        {
            var bus = new ForestBus(sr, 128, new Rng(7));
            bus.Params[ForestBus.ShelfDb] = (float)ForestMix.ShelfDb(stand, soft, hard);
            bus.Params[ForestBus.WetHz] = (float)ForestMix.WetHz(soft, hard);
            bus.Params[ForestBus.WetGain] = (float)ForestMix.WetGain(stand, soft, hard);
            return bus;
        }

        /// <summary>run `input` through the bus in 128-sample quanta; the stereo out</summary>
        static (float[] l, float[] r) Through(ForestBus bus, float[] input)
        {
            var l = new float[input.Length]; var r = new float[input.Length];
            var self = new float[128]; var extra = new float[128]; var ql = new float[128]; var qr = new float[128];
            for (int at = 0; at < input.Length; at += 128)
            {
                int n = Math.Min(128, input.Length - at);
                Array.Copy(input, at, self, 0, n);
                Array.Clear(ql, 0, 128); Array.Clear(qr, 0, 128);
                bus.Process(self, extra, ql, qr, n);
                Array.Copy(ql, 0, l, at, n); Array.Copy(qr, 0, r, at, n);
            }
            return (l, r);
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void TheTailRingsForSixTenths(double sr)
        {
            var bus = Bus(sr, 1, 0, 1); // the brightest tail, so the lowpass changes least
            var input = new float[(int)sr];
            input[0] = 1;
            var (l, r) = Through(bus, input);
            foreach (var ch in new[] { l, r })
            {
                int from = (int)(ForestBus.PreDelay * sr) + 8;
                double t60 = SchroederT60(ch, from, sr);
                TestContext.WriteLine($"{sr} Hz: T60 {t60:F3} s");
                Assert.That(t60, Is.EqualTo(ForestBus.T60).Within(0.15 * ForestBus.T60));
            }
            var wide = new float[l.Length]; // the dry is the same on both sides, so the difference is the tail alone
            for (int i = 0; i < l.Length; i++) wide[i] = l[i] - r[i];
            int start = FirstAbove(wide, 0, 1e-6);
            Assert.That(start / sr, Is.EqualTo(ForestBus.PreDelay).Within(0.00025),
                "the tail starts after the pre-delay, the block's latency inside it");
        }

        /// <summary>the decay rate fitted between -5 and -35 dB of the backward-integrated energy, as 60 dB of it</summary>
        static double SchroederT60(float[] x, int from, double sr)
        {
            var e = new double[x.Length];
            double sum = 0;
            for (int i = x.Length - 1; i >= from; i--) { sum += x[i] * x[i]; e[i] = sum; }
            double top = e[from];
            int a = -1, b = -1;
            for (int i = from; i < x.Length; i++)
            {
                double db = 10 * Math.Log10(e[i] / top);
                if (a < 0 && db <= -5) a = i;
                if (b < 0 && db <= -35) { b = i; break; }
            }
            return (b - a) / sr * 60 / 30;
        }

        static int FirstAbove(float[] x, int from, double level)
        {
            for (int i = from; i < x.Length; i++) if (Math.Abs(x[i]) > level) return i;
            return -1;
        }

        [Test]
        public void TheTailIsBrighterOnIceThanPowder()
        {
            double Centroid(double soft, double hard)
            {
                var bus = Bus(SR, 1, soft, hard);
                var input = new float[(int)SR];
                var rng = new Rng(3);
                for (int i = 0; i < 4800; i++) input[i] = (float)(rng.next() * 2 - 1); // 0.1 s of noise
                var (l, _) = Through(bus, input);
                return SpectralCentroid(l, 4800 + (int)(ForestBus.PreDelay * SR) + 256, 8192);
            }
            double ice = Centroid(0, 1), powder = Centroid(1, 0);
            TestContext.WriteLine($"tail centroid: ice {ice:F0} Hz, powder {powder:F0} Hz");
            Assert.That(ice, Is.GreaterThan(powder * 1.3));
        }

        static double SpectralCentroid(float[] x, int from, int n)
        {
            var fft = new Fft(n);
            var re = new float[n]; var im = new float[n];
            for (int i = 0; i < n; i++) re[i] = x[from + i] * (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
            fft.Forward(re, im);
            double num = 0, den = 0;
            for (int k = 1; k < n / 2; k++)
            {
                double m = Math.Sqrt(re[k] * re[k] + im[k] * im[k]), f = k * SR / n;
                num += f * m; den += m;
            }
            return num / den;
        }

        [Test]
        public void TheShelfHushesPowderInAClosedStandByFourDb()
        {
            var bus = Bus(SR, 1, 1, 0);
            var input = new float[(int)(SR / 2)];
            for (int i = 0; i < input.Length; i++) input[i] = (float)Math.Sin(2 * Math.PI * 12000 * i / SR);
            var (l, r) = Through(bus, input);
            int from = input.Length / 2;
            double db = 20 * Math.Log10(Rms(l, from, input.Length - from) / Rms(input, from, input.Length - from));
            TestContext.WriteLine($"12 kHz through the bus on powder in a closed stand: {db:F2} dB");
            Assert.That(db, Is.EqualTo(-4).Within(0.3));
            var open = Bus(SR, 0, 1, 0);
            var (lo, _) = Through(open, input);
            double openDb = 20 * Math.Log10(Rms(lo, from, input.Length - from) / Rms(input, from, input.Length - from));
            Assert.That(openDb, Is.EqualTo(0).Within(0.05));
        }

        [Test]
        public void TurningTheForestOffDropsTheTail()
        {
            var bus = Bus(SR, 1, 0, 0);
            var ping = new float[4800]; ping[0] = 1;
            Through(bus, ping);
            Assert.That(bus.Idle, Is.False, "ringing");
            bus.Params[ForestBus.On] = 0;
            var noise = new float[1280];
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)Math.Sin(i * 0.1);
            var (l, r) = Through(bus, noise);
            for (int i = 0; i < noise.Length; i++)
                Assert.That((l[i], r[i]), Is.EqualTo((noise[i], noise[i])), "off: the dry self bus, untouched");
            bus.Params[ForestBus.On] = 1;
            var (l2, r2) = Through(bus, new float[(int)SR]);
            Assert.That(Rms(l2, 0, l2.Length) + Rms(r2, 0, r2.Length), Is.EqualTo(0), "back on, no old tail comes back");
        }

        // ---------------------------------------------------------------- the convolver

        [Test]
        public void ConvolverMatchesDirectConvolution()
        {
            var rng = new Rng(11);
            var hl = new float[300]; var hr = new float[300];
            for (int i = 0; i < 300; i++) { hl[i] = (float)(rng.next() - 0.5); hr[i] = (float)(rng.next() - 0.5); }
            var x = new float[1000];
            for (int i = 0; i < 1000; i++) x[i] = (float)(rng.next() - 0.5);
            var c = new Convolver(hl, hr, 64);
            var l = new float[1000]; var r = new float[1000];
            c.Process(x, l, r, 0, 1000);
            double worst = 0;
            for (int n = 0; n < 1000; n++)
            {
                double wl = 0, wr = 0;
                for (int k = 0; k < 300; k++)
                {
                    int j = n - c.Latency - k;
                    if (j >= 0) { wl += x[j] * hl[k]; wr += x[j] * hr[k]; }
                }
                worst = Math.Max(worst, Math.Max(Math.Abs(l[n] - wl), Math.Abs(r[n] - wr)));
            }
            Assert.That(worst, Is.LessThan(1e-4), "the output is the input convolved, one block late");
        }

        [Test]
        public void ConvolverOutputDoesNotDependOnCallSize()
        {
            ForestBus.Impulse(SR, new Rng(5), out var hl, out var hr);
            var x = new float[20000];
            var rng = new Rng(2);
            for (int i = 0; i < 3000; i++) x[i] = (float)(rng.next() - 0.5);
            var whole = new Convolver(hl, hr, 512); var chunked = new Convolver(hl, hr, 512);
            var l1 = new float[x.Length]; var r1 = new float[x.Length]; var l2 = new float[x.Length]; var r2 = new float[x.Length];
            whole.Process(x, l1, r1, 0, x.Length);
            var piece = new float[97];
            for (int at = 0; at < x.Length; at += 97)
            {
                int n = Math.Min(97, x.Length - at);
                Array.Copy(x, at, piece, 0, n);
                chunked.Process(piece, l2, r2, at, n);
            }
            Assert.That(l2, Is.EqualTo(l1)); Assert.That(r2, Is.EqualTo(r1));
        }

        [Test]
        public void AnIdleConvolverWakesAsANewOne()
        {
            ForestBus.Impulse(SR, new Rng(5), out var hl, out var hr);
            var used = new Convolver(hl, hr, 512);
            var sink = new float[60000];
            var x = new float[60000]; x[0] = 1;
            used.Process(x, sink, new float[60000], 0, x.Length); // a ping, then a second of silence
            Assert.That(used.Idle, Is.True, "quiet past the response's length");
            var fresh = new Convolver(hl, hr, 512);
            var l1 = new float[40000]; var r1 = new float[40000]; var l2 = new float[40000]; var r2 = new float[40000];
            var ping = new float[40000]; ping[100] = 1;
            used.Process(ping, l1, r1, 0, ping.Length);
            fresh.Process(ping, l2, r2, 0, ping.Length);
            // the same sums in another order round apart in the last bits
            Assert.That(l1, Is.EqualTo(l2).Within(1e-7)); Assert.That(r1, Is.EqualTo(r2).Within(1e-7));
        }

        [Test]
        public void TheBlockFitsThePreDelay()
        {
            Assert.That(ForestBus.Block(48000), Is.EqualTo(512));
            Assert.That(ForestBus.Block(44100), Is.EqualTo(512));
            Assert.That(ForestBus.Block(96000), Is.EqualTo(1024));
            Assert.That(ForestBus.Block(22050), Is.EqualTo(256));
        }

        /// <summary>
        /// What the forest costs the audio thread here (.NET, not Unity's Mono): 10 s of a carve in a closed stand rendered
        /// with the forest on and off. Explicit: a timing, not a check.
        /// </summary>
        [Test, Explicit]
        public void Cost()
        {
            double Seconds(bool forest)
            {
                var audio = new RideAudio(SR, new Rng(1).next) { Forest = forest };
                var r = Carving(); r.listenerCanopy = 1;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Ride(audio, r, 10);
                return sw.Elapsed.TotalSeconds;
            }
            Seconds(true); Seconds(false); // warm the JIT
            double on = Math.Min(Seconds(true), Seconds(true)), off = Math.Min(Seconds(false), Seconds(false));
            TestContext.WriteLine($"10 s rendered in {on * 1000:F0} ms with the forest, {off * 1000:F0} ms without: "
                + $"the forest is {(on - off) / 10 * 100:F2} % of a core, the ride sounds {on / 10 * 100:F2} %");
        }

        static double Rms(float[] x, int from, int len)
        {
            double s = 0;
            for (int i = from; i < from + len; i++) s += x[i] * x[i];
            return Math.Sqrt(s / len);
        }
    }
}
