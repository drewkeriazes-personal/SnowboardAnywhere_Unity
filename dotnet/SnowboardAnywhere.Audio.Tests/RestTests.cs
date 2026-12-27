using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>The ride sounds with the rider held still behind a screen (Rest), and moved somewhere else (Placed).</summary>
    public class RestTests
    {
        const double Dt = 1 / 60.0;
        /// <summary>the unload chime's two tones, first and second (Hz); the boarding chime plays them the other way round</summary>
        const double UnloadFirst = 1320, UnloadSecond = 880;

        static RideAudio Audio() => new RideAudio(48000, new Rng(1).next) { log = new List<Voice>() };

        static void Ride(RideAudio audio, RockScrapeTests.Riding r, int frames)
        {
            for (int i = 0; i < frames; i++) audio.Update(r, Dt);
        }

        static void Rest(RideAudio audio, int frames)
        {
            for (int i = 0; i < frames; i++) audio.Rest(Dt);
        }

        static int Tones(RideAudio audio, double hz) => audio.log.Count(v => v.tone && v.arg == hz);

        /// <summary>every level in the param blocks: a level added without a rest fails here</summary>
        [Test]
        public void EveryLayerRestsWithoutAStep()
        {
            var audio = Audio();
            var p = audio.synth.p;
            var stone = audio.synth.stone.Params;
            var levels = Enumerable.Range(0, Synth.PARAMS).Where(i => !(i >= Synth.FREQ && i < Synth.SGAIN)
                && !(i >= Synth.SRATE && i < Synth.RUMBLE) && i != Synth.RUMBLE_F).ToArray();
            foreach (int i in levels) p[i] = 0.3f;
            stone[StoneScrape.Gain] = 0.3f;
            audio.Rest(Dt);
            foreach (int i in levels) Assert.That(p[i], Is.InRange(0.2f, 0.29f), $"param {i} eases, not cut");
            Rest(audio, 60);
            foreach (int i in levels) Assert.That(p[i], Is.LessThan(1e-3f), $"param {i} silent within a second");
            Assert.That(stone[StoneScrape.Gain], Is.LessThan(1e-3f), "the stone scrape silent");
        }

        [Test]
        public void TheRideComesBackAfterARest()
        {
            var audio = Audio();
            var r = new RockScrapeTests.Riding { speed = 12, onGround = true, edgeAngle = 0.5, toeSign = 1 };
            int carve = Synth.GAIN + (int)Synth.L.carveToe;
            Ride(audio, r, 60);
            float before = audio.synth.p[carve];
            Rest(audio, 60);
            Assert.That(audio.synth.p[carve], Is.LessThan(before / 100));
            Ride(audio, r, 60);
            Assert.That(audio.synth.p[carve], Is.EqualTo(before).Within(1e-4));
        }

        /// <summary>stepping off at the top behind the map: the chime ends in the rest, not in the next ride</summary>
        [Test]
        public void AOneShotOnItsWayFinishesInTheRest()
        {
            var audio = Audio();
            var r = new RockScrapeTests.Riding { onGround = true, onLift = true };
            Ride(audio, r, 60);
            audio.log.Clear();
            r.onLift = false;
            Ride(audio, r, 1);
            Assert.That(Tones(audio, UnloadFirst), Is.EqualTo(1));
            Assert.That(Tones(audio, UnloadSecond), Is.EqualTo(0), "the second note is 0.11 s later");
            Rest(audio, 60);
            Assert.That(Tones(audio, UnloadSecond), Is.EqualTo(1), "heard in the rest");
            Ride(audio, r, 60);
            Assert.That(Tones(audio, UnloadFirst) + Tones(audio, UnloadSecond), Is.EqualTo(2), "and once only");
        }

        [Test]
        public void AResumedLiftHumsWithoutBoardingAgain()
        {
            var audio = Audio();
            var r = new RockScrapeTests.Riding { onGround = true, onLift = true };
            Ride(audio, r, 60);
            audio.log.Clear();
            Rest(audio, 60);
            Assert.That(audio.synth.p[Synth.LIFT], Is.LessThan(1e-3f));
            Ride(audio, r, 60);
            Assert.That(audio.synth.p[Synth.LIFT], Is.EqualTo(0.08f).Within(1e-3f));
            Assert.That(audio.log, Is.Empty);
        }

        [Test]
        public void ResumingOnARailOrInTheAirSoundsNoHit([Values] bool rail)
        {
            var audio = Audio();
            var r = new RockScrapeTests.Riding { onGround = rail, grind = rail ? JibType.Rail : (JibType?)null };
            Ride(audio, r, 30);
            audio.log.Clear();
            Rest(audio, 30);
            Ride(audio, r, 30);
            Assert.That(audio.log, Is.Empty);
        }

        /// <summary>a restart in mid-air, a drop-in from a chair</summary>
        [Test]
        public void APlacementSoundsNoLandingOrUnload([Values] bool fromLift)
        {
            var audio = Audio();
            var r = new RockScrapeTests.Riding { onGround = fromLift, onLift = fromLift };
            Ride(audio, r, 30);
            audio.log.Clear();
            r.onGround = true;
            r.onLift = false;
            audio.Placed(r);
            Ride(audio, r, 30);
            Assert.That(audio.log, Is.Empty);
        }
    }
}
