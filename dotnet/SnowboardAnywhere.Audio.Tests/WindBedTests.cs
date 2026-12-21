using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The ear wind and the sough as they render, on stand-in recordings (seeded white noise, a sine): the stand, the
    /// wind and the snow move what comes out, the sides are panned and decorrelated, the clips are levelled and looped
    /// at the output rate, and every level eases in.
    /// </summary>
    public class WindBedTests
    {
        const int Sr = 48000, Chunk = 800; // a 60 fps frame of samples

        static WindClip Noise(double seconds, int rate = Sr, float scale = 1, int seed = 1, int channels = 1)
        {
            var random = new Random(seed);
            var s = new float[(int)(seconds * rate) * channels];
            for (int i = 0; i < s.Length; i++) s[i] = scale * (float)(random.NextDouble() * 2 - 1);
            return new WindClip(s, channels, rate);
        }

        /// <summary>`seconds` of one frame's levels each frame; returns what came out after the first `settle` seconds</summary>
        static (float[] L, float[] R) Run(WindBed bed, ForestLevels levels, double seconds, double settle = 2)
        {
            int total = (int)(seconds * Sr), skip = (int)(settle * Sr);
            float[] left = new float[total], right = new float[total], l = new float[Chunk], r = new float[Chunk];
            for (int at = 0; at < total; at += Chunk)
            {
                bed.Set(levels);
                Array.Clear(l, 0, Chunk);
                Array.Clear(r, 0, Chunk);
                bed.Render(l, r, Chunk);
                Array.Copy(l, 0, left, at, Math.Min(Chunk, total - at));
                Array.Copy(r, 0, right, at, Math.Min(Chunk, total - at));
            }
            return (left[skip..], right[skip..]);
        }

        static double Rms(float[] x)
        {
            double sum = 0;
            foreach (var v in x) sum += v * v;
            return Math.Sqrt(sum / x.Length);
        }

        /// <summary>the share of the energy above `hz`</summary>
        static double Above(float[] x, double hz)
        {
            var hp = new Biquad(FilterType.highpass);
            hp.Set((float)hz, 0, Sr);
            double high = 0, all = 0;
            foreach (var v in x)
            {
                double y = hp.Process(v);
                high += y * y;
                all += v * v;
            }
            return high / all;
        }

        static WindBed EarOnly(WindClip clip) => new WindBed(Sr, clip, default, 7);
        static WindBed SoughOnly(WindClip clip) => new WindBed(Sr, default, clip, 7);

        [Test]
        public void TheEarWindFallsAtLeast80PercentIntoTheStand()
        {
            double open = Rms(Run(EarOnly(Noise(10)), ForestMix.Of(0, 6, 0), 6).L);
            double closed = Rms(Run(EarOnly(Noise(10)), ForestMix.Of(1, 6, 0), 6).L);
            Assert.That(open, Is.GreaterThan(0.005), "it sounds in the open");
            Assert.That(closed, Is.LessThanOrEqualTo(0.2 * open));
        }

        [Test]
        public void TheEarWindIsInBothEarsAlike()
        {
            var (l, r) = Run(EarOnly(Noise(10)), ForestMix.Of(0, 8, 0), 3);
            Assert.That(Rms(l), Is.GreaterThan(0));
            Assert.That(r, Is.EqualTo(l));
        }

        [Test]
        public void NoSoughInTheOpen()
        {
            var (l, r) = Run(SoughOnly(Noise(10)), ForestMix.Of(0, 8, 0), 3, settle: 0);
            Assert.That(Rms(l) + Rms(r), Is.EqualTo(0));
        }

        [Test]
        public void TheNeedleBandRisesWithTheWind()
        {
            // the same level both times, so only the band moves
            ForestLevels At(double u)
            {
                var m = ForestMix.Of(1, u, 0);
                return new ForestLevels(0, m.EarCutoff, 0, 0.1, m.SoughCentre, m.DarkCutoff);
            }
            double slow = Above(Run(SoughOnly(Noise(10)), At(3), 8).L, 650), fast = Above(Run(SoughOnly(Noise(10)), At(7), 8).L, 650);
            Assert.That(fast, Is.GreaterThan(slow + 0.1), $"above 650 Hz: {slow:F3} at 3 m/s, {fast:F3} at 7");
        }

        [Test]
        public void ALoadedForestSighsDarker()
        {
            double bare = Above(Run(SoughOnly(Noise(10)), ForestMix.Of(1, 8, 0), 8).L, 2000);
            double laden = Above(Run(SoughOnly(Noise(10)), ForestMix.Of(1, 8, 1), 8).L, 2000);
            Assert.That(laden, Is.LessThan(0.8 * bare), $"above 2 kHz: {bare:F4} bare, {laden:F4} laden");
        }

        [Test]
        public void TheSidesAreDecorrelatedAndPanned()
        {
            var (l, r) = Run(SoughOnly(Noise(10)), ForestMix.Of(1, 8, 0), 8);
            double lr = 0, ll = 0, rr = 0;
            for (int i = 0; i < l.Length; i++) { lr += l[i] * r[i]; ll += l[i] * l[i]; rr += r[i] * r[i]; }
            double correlation = lr / Math.Sqrt(ll * rr);
            Assert.That(correlation, Is.InRange(0.2, 0.8), "two reads half a loop apart, each panned 0.6 to a side, over a shared roar");
            Assert.That(Math.Sqrt(rr / ll), Is.EqualTo(1).Within(0.25), "balanced");
        }

        [Test]
        public void AQuietClipIsLevelledLikeALoudOne()
        {
            var levels = ForestMix.Of(0, WindBed.ReferenceWind, 0);
            double loud = Rms(Run(EarOnly(Noise(10)), levels, 6).L), quiet = Rms(Run(EarOnly(Noise(10, scale: 0.01f)), levels, 6).L);
            Assert.That(quiet, Is.EqualTo(loud).Within(1).Percent);
            // white noise is its own reference: at the reference wind the ear wind is the research's gain on filtered noise
            double white = 0;
            for (int i = 0; i < 2048; i++)
            {
                Biquad.Response(FilterType.lowpass, levels.EarCutoff, WindBed.EarQ, Sr, (i + 0.5) * Sr / 2.0 / 2048, out var mag, out _);
                white += mag * mag;
            }
            Assert.That(loud, Is.EqualTo(levels.EarGain * Math.Sqrt(white / 2048 / 3)).Within(10).Percent);
        }

        [Test]
        public void AStereoClipIsMadeMono()
        {
            var mono = Noise(10);
            var stereo = new float[mono.Samples.Length * 2];
            for (int i = 0; i < mono.Samples.Length; i++) stereo[2 * i] = stereo[2 * i + 1] = mono.Samples[i];
            var levels = ForestMix.Of(0, 6, 0);
            var both = Run(EarOnly(new WindClip(stereo, 2, Sr)), levels, 3).L;
            Assert.That(both, Is.EqualTo(Run(EarOnly(mono), levels, 3).L), "both sides alike: the mono clip");
        }

        [Test]
        public void AClipAtAnotherRateKeepsItsPitch()
        {
            const int Rate = 44100;
            var s = new float[Rate * 10];
            for (int i = 0; i < s.Length; i++) s[i] = (float)Math.Sin(2 * Math.PI * 100 * i / Rate);
            var (l, _) = Run(EarOnly(new WindClip(s, 1, Rate)), ForestMix.Of(0, 5, 0), 5, settle: 3);
            int crossings = 0;
            for (int i = 1; i < l.Length; i++) if ((l[i - 1] < 0) != (l[i] < 0)) crossings++;
            Assert.That(crossings / 2.0 / (l.Length / (double)Sr), Is.EqualTo(100).Within(1), "Hz, read at 44.1/48 of a sample a sample");
        }

        [Test]
        public void AMissingOrSilentClipIsSilent()
        {
            var none = new WindBed(Sr, default, default, 1);
            var silent = new WindBed(Sr, new WindClip(new float[Sr * 5], 1, Sr), new WindClip(new float[Sr * 5], 1, Sr), 1);
            var tiny = new WindBed(Sr, new WindClip(new float[1], 1, Sr), new WindClip(Array.Empty<float>(), 1, Sr), 1);
            foreach (var bed in new[] { none, silent, tiny })
            {
                Assert.That((bed.HasEar, bed.HasSough), Is.EqualTo((false, false)));
                var (l, r) = Run(bed, ForestMix.Of(0.5, 8, 0), 1, settle: 0);
                Assert.That(Rms(l) + Rms(r), Is.EqualTo(0));
            }
        }

        [Test]
        public void SilentUntilTheFirstFrame()
        {
            var bed = new WindBed(Sr, Noise(5), Noise(5, seed: 2), 1);
            float[] l = new float[Chunk], r = new float[Chunk];
            bed.Render(l, r, Chunk);
            Assert.That(Rms(l) + Rms(r), Is.EqualTo(0));
        }

        [Test]
        public void LevelsEaseInAndNeverOvershoot()
        {
            var bed = new WindBed(Sr, Noise(5), Noise(5, seed: 2), 1);
            var target = ForestMix.Of(0.5, 8, 0);
            float[] l = new float[Chunk], r = new float[Chunk];
            double last = 0;
            bed.Set(target);
            for (int frame = 0; frame < 180; frame++)
            {
                bed.Render(l, r, Chunk);
                var now = bed.Now;
                Assert.That(now.EarGain, Is.GreaterThanOrEqualTo(last).And.LessThanOrEqualTo(target.EarGain));
                Assert.That(now.SoughGain, Is.LessThanOrEqualTo(target.SoughGain));
                if (frame == 0)
                {
                    Assert.That(now.EarGain, Is.LessThan(0.2 * target.EarGain), "no pop on the first frame");
                    Assert.That(now.SoughCentre, Is.EqualTo(target.SoughCentre).Within(1e-9), "the band starts at the first frame's");
                }
                last = now.EarGain;
            }
            Assert.That(last, Is.EqualTo(target.EarGain).Within(1).Percent, "there after 3 s, 10 time constants");
        }

        [Test]
        public void TheLoopHasNoSeam()
        {
            var mono = Noise(2).Samples;
            const int Seam = 1000;
            var loop = WindBed.Seamless(mono, Seam);
            Assert.That(loop.Length, Is.EqualTo(mono.Length - Seam));
            Assert.That(loop[^1], Is.EqualTo(mono[loop.Length - 1]), "the tail ends as it was");
            Assert.That(loop[0], Is.EqualTo(mono[loop.Length]), "and wraps into the sample that followed it");
            Assert.That(loop[Seam], Is.EqualTo(mono[Seam]), "past the seam the head is untouched");
        }
    }
}
