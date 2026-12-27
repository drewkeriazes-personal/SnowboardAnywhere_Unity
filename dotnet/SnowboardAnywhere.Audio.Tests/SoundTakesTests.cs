using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The recordings behind the ride sounds: what a dropped-in file may be, and which take comes next.</summary>
    public class SoundTakesTests
    {
        const int SR = 48000;

        internal static WindClip Noise(double seconds, double level = 0.3, int channels = 1, int rate = SR, uint seed = 3)
        {
            var random = new Rng(seed);
            var x = new float[(int)(seconds * rate) * channels];
            for (int i = 0; i < x.Length; i++) x[i] = (float)(level * (2 * random.next() - 1));
            return new WindClip(x, channels, rate);
        }

        /// <summary>recordings for these folders, none for any other</summary>
        internal static SoundTakes Takes(params (string folder, WindClip[] clips)[] slots) => new SoundTakes(folder =>
            slots.Where(s => s.folder == folder).SelectMany(s => s.clips));

        [Test]
        public void EverySlotHasItsOwnFolder()
        {
            var folders = Enum.GetValues(typeof(BoardSlot)).Cast<BoardSlot>().Select(SoundTakes.FolderOf)
                .Concat(Enum.GetValues(typeof(VoiceSlot)).Cast<VoiceSlot>().Select(SoundTakes.FolderOf)).ToArray();
            Assert.That(folders, Is.Unique);
            Assert.That(folders, Has.Length.EqualTo(17).And.All.StartsWith("RideSounds/"));
        }

        [Test]
        public void AQuietOrStereoOrSlowerRecordingPlaysAtTheSameLevel(
            [Values(0.01, 0.9)] double level, [Values(1, 2)] int channels, [Values(44100, 48000)] int rate)
        {
            var band = SnowBand.Of(BoardSlot.Brake);
            var take = Take.Steady(Noise(2, level, channels, rate), band);
            var heard = band.Keep(take.Samples, rate);
            Assert.That(Math.Sqrt(heard.Average(x => (double)x * x)), Is.EqualTo(Take.SteadyRms).Within(0.01));
        }

        [Test]
        public void AKnockInAGlideIsEvenedOut()
        {
            var clip = Noise(3, 0.05);
            for (int i = SR; i < SR + SR / 20; i++) clip.Samples[i] *= 12;
            var band = SnowBand.Of(BoardSlot.Groomed);
            var heard = band.Keep(Take.Steady(clip, band).Samples, SR);
            double Rms(int from) => Math.Sqrt(heard.Skip(from).Take(SR / 20).Average(x => (double)x * x));
            Assert.That(Rms(SR) / Rms(2 * SR), Is.LessThan(3), "12 times as loud in the recording");
        }

        static IEnumerable<TestCaseData> Unplayable()
        {
            yield return new TestCaseData(default(WindClip)).SetName("missing");
            yield return new TestCaseData(new WindClip(new float[0], 1, SR)).SetName("empty");
            yield return new TestCaseData(new WindClip(new float[SR], 1, SR)).SetName("silent");
            yield return new TestCaseData(new WindClip(Enumerable.Repeat(float.NaN, SR).ToArray(), 1, SR)).SetName("not numbers");
            yield return new TestCaseData(new WindClip(new float[SR], 1, 0)).SetName("no rate");
        }

        [TestCaseSource(nameof(Unplayable))]
        public void AnUnplayableRecordingIsLeftOut(WindClip clip)
        {
            Assert.That(Take.Steady(clip, SnowBand.Of(BoardSlot.Ice)), Is.Null);
            Assert.That(Take.Hit(clip), Is.Null);
        }

        [Test]
        public void AHitStartsAtItsFirstSound()
        {
            var x = new float[SR];
            for (int i = SR / 2; i < SR; i++) x[i] = 0.2f;
            var take = Take.Hit(new WindClip(x, 1, SR));
            Assert.That(take.Samples, Has.Length.EqualTo(SR / 2));
            Assert.That(take.Samples[0], Is.EqualTo(Take.HitPeak).Within(1e-5));
        }

        [Test]
        public void NoTakeComesTwiceRunning([Values(2, 3, 5)] int count)
        {
            var picker = new TakePicker(false);
            var random = new Rng(11);
            var picks = Enumerable.Range(0, 400).Select(_ => picker.Next(count, random.next())).ToArray();
            for (int i = 1; i < picks.Length; i++) Assert.That(picks[i], Is.Not.EqualTo(picks[i - 1]), $"pick {i}");
            Assert.That(picks.Distinct().Count(), Is.EqualTo(count), "and every one is heard");
        }

        [Test]
        public void ALoneTakeSitsOutEveryOtherTimeOrRepeats()
        {
            var voice = new TakePicker(true);
            Assert.That(Enumerable.Range(0, 4).Select(_ => voice.Next(1, 0.5)), Is.EqualTo(new[] { 0, -1, 0, -1 }));
            var hit = new TakePicker(false);
            Assert.That(Enumerable.Range(0, 3).Select(_ => hit.Next(1, 0.5)), Is.EqualTo(new[] { 0, 0, 0 }));
            Assert.That(hit.Next(0, 0.5), Is.EqualTo(-1));
        }
    }
}
