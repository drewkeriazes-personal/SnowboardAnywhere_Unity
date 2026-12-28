using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>the boughs heard brushing past him (RideAudio.Boughs), as the shrubs' brush sound</summary>
    public class BoughBrushTests
    {
        const double Dt = 1 / 60.0;

        /// <summary>the one-shot voices of a second at this speed, with him this deep in a crown</summary>
        static List<Voice> Voices(double boughs, double speed, bool onGround)
        {
            var audio = new RideAudio(48000, new Rng(1).next) { log = new List<Voice>() };
            var r = new RockScrapeTests.Riding { speed = speed, onGround = onGround };
            for (int f = 0; f < 60; f++)
            {
                audio.Boughs = boughs;
                audio.Update(r, Dt);
                Assert.That(audio.Boughs, Is.Zero, "heard once: a lift or the map never hears a stale one");
            }
            return audio.log;
        }

        /// <summary>two voices a brush, a brush every 0.1 to 0.25 s</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void BoughsAreHeardOnTheSnowAndInTheAir(bool onGround) =>
            Assert.That(Voices(1, 10, onGround).Count - Voices(0, 10, onGround).Count, Is.InRange(6, 20));

        [Test]
        public void StandingInThemIsSilent() => Assert.That(Voices(1, 0.5, true).Count, Is.EqualTo(Voices(0, 0.5, true).Count));
    }
}
