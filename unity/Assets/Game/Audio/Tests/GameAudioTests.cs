using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>U-76: the mixer has TS's buses and levels, and RideSounds plays the synth into its AudioSource</summary>
    public class GameAudioTests
    {
        [Test]
        public void MixerHasTsBusesAndLevels()
        {
            var m = GameMixer.Mixer;
            Assert.That(m, Is.Not.Null, "Resources/GameAudio.mixer");
            Assert.That(GameMixer.Group("Master"), Is.Not.Null);
            Assert.That(GameMixer.Group("SFX"), Is.Not.Null);
            Assert.That(GameMixer.Group("Music"), Is.Not.Null);
            Assert.That(GameMixer.Group("SFX").audioMixer, Is.SameAs(m));
            Assert.That(m.GetFloat("SfxVolume", out var sfx), Is.True, "SfxVolume is exposed");
            Assert.That(m.GetFloat("MusicVolume", out var music), Is.True, "MusicVolume is exposed");
            Assert.That(sfx, Is.EqualTo(20 * Mathf.Log10(0.8f)).Within(0.01f), "TS sfx default 0.8");
            Assert.That(music, Is.EqualTo(20 * Mathf.Log10(0.5f)).Within(0.01f), "TS music default 0.5");
        }

        [Test]
        public void RideSoundsRenderWindAndCarve()
        {
            var go = new GameObject("RideSounds");
            try
            {
                var rs = go.AddComponent<RideSounds>();
                rs.Init();
                Assert.That(go.GetComponent<AudioSource>().outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")));
                var r = new Rider(null, null) { speed = 18, onGround = true, edgeAngle = 0.6 };
                rs.sounds = new RiderSounds(r);
                var buf = new float[1024 * 2];
                double sum = 0;
                for (int f = 0; f < 60; f++)
                {
                    rs.Step(1 / 60.0);
                    rs.Fill(buf, 2);
                    foreach (var x in buf) sum += x * x;
                    Assert.That(buf[0], Is.EqualTo(buf[1]), "mono on both channels");
                }
                double rms = System.Math.Sqrt(sum / (60 * buf.Length));
                Debug.Log($"GameAudioTests: 1 s at 18 m/s on edge, rms {rms:F4}");
                Assert.That(rms, Is.GreaterThan(0.01));
                Assert.That(rms, Is.LessThan(0.5));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
