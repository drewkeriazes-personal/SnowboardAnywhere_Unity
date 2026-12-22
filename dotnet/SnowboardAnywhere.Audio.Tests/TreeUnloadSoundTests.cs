using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// A tree letting go of its snow: the brush puff's thump and sift, quieter, later and darker with distance; a bomb at full gain.
    /// </summary>
    public class TreeUnloadSoundTests
    {
        const double Dt = 1 / 60.0;

        /// <summary>the one-shots heard over frames after a tree d m off lets go</summary>
        static List<Voice> Heard(double d, bool bomb, int frames = 30)
        {
            var audio = new RideAudio(48000, new Rng(1).next) { log = new List<Voice>() };
            var r = new RockScrapeTests.Riding { onGround = true };
            audio.Update(r, Dt);
            audio.log.Clear();
            audio.TreeUnload(d, 1, bomb);
            for (int f = 0; f < frames; f++) audio.Update(r, Dt);
            return audio.log.Where(v => !v.tone).ToList();
        }

        [Test]
        public void ADistantTreeIsQuieterLaterAndDarker()
        {
            var near = Heard(8, false);
            var far = Heard(30, false);
            Assert.That(near, Has.Count.EqualTo(2), "a thump and a sift");
            Assert.That(far, Has.Count.EqualTo(2));
            Assert.That(far[0].frame, Is.GreaterThan(near[0].frame), "sound takes d / 340 s");
            Assert.That(far[0].frame - near[0].frame, Is.EqualTo(4).Within(1), "22 m more is about 0.065 s, 4 frames");
            Assert.That(near[0].gain / far[0].gain, Is.EqualTo((1 + 30 / 8.0) / (1 + 8 / 8.0)).Within(0.25), "1 / (1 + d / 8)");
            Assert.That(far[1].arg, Is.LessThanOrEqualTo(2500 - 40 * 30), "the sift lowpassed by distance");
        }

        [Test]
        public void ASnowBombIsThePuffAtFullGainAtOnce()
        {
            var bomb = Heard(0, true, 1);
            Assert.That(bomb, Has.Count.EqualTo(2));
            Assert.That(bomb[1].gain, Is.EqualTo(0.05).Within(1e-12), "the sift at the puff's full gain");
        }
    }
}
