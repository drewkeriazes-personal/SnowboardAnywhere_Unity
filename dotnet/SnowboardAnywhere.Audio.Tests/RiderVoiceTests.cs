using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The rider's voice through the shipped RideAudio: rare, never a take twice running, and off when it is off.</summary>
    public class RiderVoiceTests
    {
        const int SR = 48000;
        const double Dt = 1 / 60.0;

        /// <summary>recordings in the voice slots alone, so every take logged is his</summary>
        static RideAudio Audio(int takes, params VoiceSlot[] slots) => new RideAudio(SR, new Rng(1).next, SoundTakesTests.Takes(slots
            .Select(s => (SoundTakes.FolderOf(s), Words(takes)))
            .ToArray()), 5) { log = new List<Voice>() };

        static WindClip[] Words(int takes) => Enumerable.Range(1, takes).Select(i => SoundTakesTests.Noise(0.5, seed: (uint)i)).ToArray();

        static Take[] Said(RideAudio audio) => audio.log.Where(v => v.take != null).Select(v => v.take).ToArray();

        static void Ride(RideAudio audio, RockScrapeTests.Riding r, double seconds)
        {
            for (int f = 0; f < seconds * 60; f++) audio.Update(r, Dt);
        }

        static RockScrapeTests.Riding Rolling() => new RockScrapeTests.Riding { speed = 12, onGround = true, toeSign = 1 };

        /// <summary><paramref name="times"/> falls, each long after the last; a fall holds `crashed` over 1.15 for nine frames</summary>
        static void Fall(RideAudio audio, RockScrapeTests.Riding r, int times, double apart)
        {
            for (int i = 0; i < times; i++)
            {
                r.crashed = 1.3;
                Ride(audio, r, 0.15);
                r.crashed = 0;
                Ride(audio, r, apart);
            }
        }

        [Test]
        public void SomeFallsGetOneWordAndNeverTheSameTakeTwiceRunning([Values(2, 4)] int takes)
        {
            var audio = Audio(takes, VoiceSlot.Oof);
            Fall(audio, Rolling(), 60, RiderVoice.Gap + 1);
            var said = Said(audio);
            Assert.That(said.Length, Is.InRange(20, 50), "one a fall at the most, and not every fall");
            for (int i = 1; i < said.Length; i++) Assert.That(said[i], Is.Not.SameAs(said[i - 1]));
        }

        [Test]
        public void HeIsQuietForAWhileAfterAWord()
        {
            var audio = Audio(3, VoiceSlot.Oof);
            Fall(audio, Rolling(), 80, 0.85);
            Assert.That(Said(audio).Length, Is.InRange(1, (int)(80 / RiderVoice.Gap) + 1));
        }

        [Test]
        public void EmptySlotsAreSilent()
        {
            var audio = Audio(0);
            Fall(audio, Rolling(), 20, 9);
            Assert.That(Said(audio), Is.Empty);
        }

        /// <summary>a replay shows a fall as `crashed` 0.5 (Replay.overlay)</summary>
        [Test]
        public void AReplayedFallSaysNothing()
        {
            var audio = Audio(3, VoiceSlot.Oof);
            var r = Rolling();
            for (int i = 0; i < 20; i++)
            {
                r.crashed = i % 2 == 0 ? 0.5 : 0;
                Ride(audio, r, 9);
            }
            Assert.That(Said(audio), Is.Empty);
        }

        [Test]
        public void OffIsOffAndCutsAWordShort()
        {
            var audio = Audio(3, VoiceSlot.Oof);
            var r = Rolling();
            audio.Board.RiderVoice.On = false;
            Fall(audio, r, 20, 9);
            Assert.That(Said(audio), Is.Empty);

            audio.Board.RiderVoice.On = true;
            for (int i = 0; i < 40 && Said(audio).Length == 0; i++) Fall(audio, r, 1, i == 0 ? 9 : 0.3);
            Assert.That(Said(audio), Has.Length.EqualTo(1));
            var alone = new Synth(SR, new Rng(1).next); // his word without the fall's own sounds
            alone.Play(audio.log.Single(v => v.take != null));
            var left = new float[SR / 10];
            var right = new float[left.Length];
            alone.Render(left, right, 0, left.Length);
            Assert.That(left.Max(System.Math.Abs), Is.GreaterThan(0.02f), "he is speaking");
            audio.Board.RiderVoice.On = false;
            alone.Render(left, right, 0, left.Length);
            Assert.That(left.Skip(SR / 20).Max(System.Math.Abs), Is.LessThan(1e-3f), "gone within 50 ms, of a take 0.5 s long");
        }

        [Test]
        public void AWobbleThatHoversIsOneWhoa()
        {
            var audio = Audio(3, VoiceSlot.Whoa);
            var r = Rolling();
            for (int i = 0; i < 1200; i++)
            {
                r.tipping = i % 2 == 0 ? 0.8 : 0.7;
                Ride(audio, r, 0.5);
            }
            Assert.That(Said(audio).Length, Is.LessThanOrEqualTo(1));
        }

        [Test]
        public void AHardLandingGruntsAndASoftOneDoesNot([Values(0.1, 0.45, 0.9)] double shock)
        {
            var audio = Audio(3, VoiceSlot.GruntSmall, VoiceSlot.GruntBig);
            var r = Rolling();
            for (int i = 0; i < 40; i++)
            {
                r.onGround = false;
                r.landingShock = 0;
                Ride(audio, r, 1);
                r.onGround = true;
                r.landingShock = shock;
                Ride(audio, r, 9);
            }
            Assert.That(Said(audio).Length, shock < 0.2 ? Is.EqualTo(0) : Is.InRange(4, 35));
        }

        /// <summary>a laugh comes 0.9 s after its landing: a restart or a menu before then takes it away</summary>
        [Test]
        public void NothingLeftToSayAfterARestart([Values] bool placed)
        {
            var audio = Audio(3, VoiceSlot.Laugh);
            var r = Rolling();
            for (int i = 0; i < 60; i++)
            {
                r.onGround = false;
                Ride(audio, r, 2);
                r.onGround = true;
                Ride(audio, r, 0.2);
                if (placed) audio.Placed(r); else audio.Rest(Dt);
                Ride(audio, r, 9);
            }
            Assert.That(Said(audio), Is.Empty);
        }
    }
}
