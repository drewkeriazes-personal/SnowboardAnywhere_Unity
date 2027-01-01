using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The gear room's sounds: quiet, never clipping, following the level, and gone when the room is.</summary>
    public class RoomMixTests
    {
        const int Rate = 48000, Block = 1024;

        static (float[] left, float[] right) Play(RoomMix mix, double seconds)
        {
            int n = (int)(seconds * Rate / Block) * Block;
            float[] left = new float[n], right = new float[n], l = new float[Block], r = new float[Block];
            for (int at = 0; at < n; at += Block)
            {
                Array.Clear(l, 0, Block);
                Array.Clear(r, 0, Block);
                mix.Render(l, r, Block);
                l.CopyTo(left, at);
                r.CopyTo(right, at);
            }
            return (left, right);
        }

        static double Rms(float[] x) => Math.Sqrt(x.Average(v => (double)v * v));

        static RoomMix At(float level)
        {
            var mix = new RoomMix(Rate, 7) { Level = level };
            Play(mix, 1);
            return mix;
        }

        [Test]
        public void TheRoomIsHeardSoftlyAndNeverClips()
        {
            var mix = At(1);
            for (int i = 0; i < 6; i++) { mix.Swing(); mix.Rustle(); Play(mix, 0.1); }
            mix.Swing();
            mix.Rustle();
            var (left, right) = Play(mix, 20);
            TestContext.WriteLine($"rms {Rms(left):F4} {Rms(right):F4}, peak {left.Concat(right).Max(Math.Abs):F3}");
            Assert.That(left.Concat(right).All(float.IsFinite), Is.True);
            Assert.That(Rms(left), Is.InRange(0.004, 0.06));
            Assert.That(Rms(right), Is.InRange(0.004, 0.06));
            Assert.That(left.Concat(right).Max(Math.Abs), Is.LessThan(0.6));
            Assert.That(right.Max(Math.Abs), Is.GreaterThan(left.Max(Math.Abs)), "the stove stands to the right");
        }

        [Test]
        public void ItFollowsTheVolume()
        {
            double full = Rms(Play(At(1), 8).right), half = Rms(Play(At(0.5f), 8).right);
            Assert.That(half / full, Is.EqualTo(0.5).Within(0.02));
        }

        [Test]
        public void ItFadesWithoutAStepAndThenIsSilent()
        {
            var mix = At(1);
            mix.Level = 0;
            var (_, fade) = Play(mix, 0.2);
            Assert.That(Rms(fade), Is.GreaterThan(0), "it eases out");
            Play(mix, 1.5);
            Assert.That(Play(mix, 0.5).right.All(v => v == 0), Is.True);
        }

        [Test]
        public void NothingIsHeardAtNoVolumeWhateverYouDo()
        {
            var mix = new RoomMix(Rate, 7);
            mix.Swing();
            mix.Rustle();
            Assert.That(Play(mix, 1).left.All(v => v == 0), Is.True);
            mix.Level = float.NaN;
            Assert.That(Play(mix, 1).left.All(v => v == 0), Is.True, "NaN is silence");
        }

        [Test]
        public void ASwingAndAChangeAreHeardOverTheRoomOnce()
        {
            foreach (var (cue, seconds) in new (Action<RoomMix>, double)[] { (m => m.Swing(), 0.7), (m => m.Rustle(), 0.3),
                (m => m.Clink(), 0.3), (m => m.Scrape(), 1.2), (m => m.Key(), 0.05) })
            {
                RoomMix quiet = At(1), cued = At(1);
                cue(cued);
                double room = Rms(Play(quiet, seconds).left), with = Rms(Play(cued, seconds).left);
                TestContext.WriteLine($"room {room:F4}, with the cue {with:F4}");
                Assert.That(with, Is.GreaterThan(room * 1.15));
                Play(quiet, 1);
                Play(cued, 1);
                Assert.That(Rms(Play(cued, 4).left), Is.EqualTo(Rms(Play(quiet, 4).left)).Within(15).Percent, "over once it has played");
            }
        }
    }
}
