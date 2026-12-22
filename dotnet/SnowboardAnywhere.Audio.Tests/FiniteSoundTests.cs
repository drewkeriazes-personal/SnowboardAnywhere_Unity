using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The ride sounds never put a NaN out: the filters after one keep it for good, and it takes the music with it, since
    /// both go through the mixer's Master.
    /// </summary>
    public class FiniteSoundTests
    {
        const double SR = 48000;
        const int Frame = 800; // samples at 60 fps

        static float[] Render(RideAudio audio, IRideSounds r, int frames)
        {
            var left = new float[frames * Frame]; var right = new float[left.Length];
            for (int f = 0; f < frames; f++) { audio.Update(r, 1 / 60.0); audio.synth.Render(left, right, f * Frame, Frame); }
            foreach (var x in right) if (!float.IsFinite(x)) return right;
            return left;
        }

        static double Rms(float[] x)
        {
            double sum = 0;
            foreach (var v in x) sum += v * v;
            return System.Math.Sqrt(sum / x.Length);
        }

        static RockScrapeTests.Riding Descending(double vz) =>
            new RockScrapeTests.Riding { speed = 18, onGround = true, edgeAngle = 0.3, toeSign = 1, listenerCanopy = 1, vz = vz };

        /// <summary>off a mogul while dropping fast: past -8.75 m/s the jump's gain is negative, past -10.5 its frequency too</summary>
        [Test]
        public void LeavingTheGroundWhileFallingIsFinite(
            [Values(3, 0, -7, -8.75, -8.8, -10.5, -12, -30)] double vz, [Values] bool forest)
        {
            var audio = new RideAudio(SR, new Rng(1).next) { Forest = forest };
            var r = Descending(vz);
            Render(audio, r, 30);
            r.onGround = false;
            var air = Render(audio, r, 12);
            r.onGround = true;
            var after = Render(audio, r, 60);
            Assert.That(air, Has.All.Matches<float>(float.IsFinite), "in the air");
            Assert.That(after, Has.All.Matches<float>(float.IsFinite), "back on the snow");
            Assert.That(Rms(after), Is.GreaterThan(0.01), "the ride still sounds");
            Assert.That(audio.synth.Faults, Is.EqualTo(0), "the guard had nothing to do");
        }

        /// <summary>Web Audio: with ends of opposite sign, or a start of 0, the value holds at the start until the end time</summary>
        [Test]
        public void AnExponentialRampAcrossZeroHoldsItsStart()
        {
            Assert.That(WebAudio.ExpRamp(-0.05, 0.001, 0.07, 0.14), Is.EqualTo(-0.05));
            Assert.That(WebAudio.ExpRamp(0, 0.001, 0, 0.14), Is.EqualTo(0));
            Assert.That(WebAudio.ExpRamp(0, 0.001, 0.07, 0.14), Is.EqualTo(0));
            Assert.That(WebAudio.ExpRamp(-0.05, 0.001, 0.14, 0.14), Is.EqualTo(0.001));
            Assert.That(WebAudio.ExpRamp(4, 1, 0.5, 1), Is.EqualTo(2).Within(1e-12), "an ordinary ramp is unchanged");
        }

        /// <summary>each param of the synth and the stone scrape, NaN for one frame while the board is on rock</summary>
        [Test]
        public void ABadParamIsDroppedAndTheRideComesBack([Values(float.NaN, float.PositiveInfinity)] float bad)
        {
            for (int i = 0; i < Synth.PARAMS + StoneScrape.Count; i++)
            {
                var audio = new RideAudio(SR, new Rng(1).next);
                var r = Descending(0);
                r.surface.Rock = 0.5;
                Render(audio, r, 10);
                var block = i < Synth.PARAMS ? audio.synth.p : audio.synth.stone.Params;
                block[i < Synth.PARAMS ? i : i - Synth.PARAMS] = bad;
                var out1 = new float[Frame]; var out2 = new float[Frame];
                audio.synth.Render(out1, out2, 0, Frame);
                Assert.That(out1, Has.All.Matches<float>(float.IsFinite), $"param {i}: nothing bad gets out");
                int faults = audio.synth.Faults;
                Assert.That(faults, Is.GreaterThan(0), $"param {i}: it is counted");
                var after = Render(audio, r, 10);
                Assert.That(after, Has.All.Matches<float>(float.IsFinite), $"param {i}");
                Assert.That(Rms(after), Is.GreaterThan(0.01), $"param {i}: the ride still sounds");
                Assert.That(audio.synth.Faults, Is.EqualTo(faults), $"param {i}: once, not for good");
            }
        }

        [Test]
        public void ABadVoiceIsSilencedAndTheRideComesBack()
        {
            var audio = new RideAudio(SR, new Rng(1).next);
            var r = Descending(0);
            Render(audio, r, 30);
            audio.synth.Play(new Voice { filter = FilterType.bandpass, freq = 900, dur = 0.1, gain = double.NaN, q = 1 });
            Assert.That(Render(audio, r, 12), Has.All.Matches<float>(float.IsFinite), "nothing bad gets out");
            Assert.That(audio.synth.Faults, Is.GreaterThan(0), "and it is counted");
            var after = Render(audio, r, 60);
            Assert.That(after, Has.All.Matches<float>(float.IsFinite));
            Assert.That(Rms(after), Is.GreaterThan(0.01), "the ride sounds again");
        }
    }
}
