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

        /// <summary>the volume settings' linear 0..1 as mixer dB: 1 is 0 dB, silence is the -80 dB floor</summary>
        [Test]
        public void DbMapsGainToTheMixerFloor()
        {
            Assert.That(GameMixer.Db(1), Is.EqualTo(0).Within(1e-6f));
            Assert.That(GameMixer.Db(0.5f), Is.EqualTo(-6.0206f).Within(1e-3f));
            Assert.That(GameMixer.Db(0.8f), Is.EqualTo(-1.9382f).Within(1e-3f));
            Assert.That(GameMixer.Db(0), Is.EqualTo(-80));
            Assert.That(GameMixer.Db(1e-5f), Is.EqualTo(-80), "below the floor");
            Assert.That(GameMixer.Db(-1), Is.EqualTo(-80), "negative");
            Assert.That(GameMixer.Db(float.NaN), Is.EqualTo(-80), "a broken settings value");
            Assert.That(GameMixer.Db(2), Is.EqualTo(0), "a hand-edited volume above 1");
        }

        /// <summary>
        /// Every board slot has recordings that play, two or more where a sound is heard over and over (the wind's one is
        /// read from random spots)
        /// </summary>
        [Test]
        public void EveryBoardSlotLoadsItsRecordings()
        {
            var takes = RideSounds.Takes();
            foreach (BoardSlot slot in System.Enum.GetValues(typeof(BoardSlot)))
                Assert.That(takes.Of(slot).Length, Is.GreaterThanOrEqualTo(slot == BoardSlot.Wind ? 1 : 2), SoundTakes.FolderOf(slot));
            Assert.That(takes.LiftClunk.Length, Is.GreaterThanOrEqualTo(2), "the rider's own chair over a tower");
            Assert.That(takes.LiftRumble.Length, Is.GreaterThanOrEqualTo(2), "the low roll under it");
        }

        /// <summary>every world slot has two or more recordings, and what is asked of it reaches a stereo output on its side</summary>
        [Test]
        public void EveryWorldSlotLoadsAndPlays()
        {
            var takes = WorldSounds.Takes();
            foreach (WorldSlot slot in System.Enum.GetValues(typeof(WorldSlot)))
                Assert.That(takes.Of(slot).Length, Is.GreaterThanOrEqualTo(2), WorldTakes.FolderOf(slot));
            var go = new GameObject("WorldSounds");
            try
            {
                var ws = go.AddComponent<WorldSounds>();
                ws.enabled = false; // keeps the Editor's audio thread out of the test's calls
                ws.Init();
                Assert.That(go.GetComponent<AudioSource>().outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")));
                var buffer = new float[1600];
                double left = 0, right = 0;
                for (int f = 0; f < 60; f++)
                {
                    ws.Sound.Keep(1, WorldSlot.LiftMotor, new V3(15, 0, 0), 0.2);
                    ws.Sound.Step();
                    ws.Fill(buffer, 2);
                    for (int i = 0; i < buffer.Length; i += 2) { left += Mathf.Abs(buffer[i]); right += Mathf.Abs(buffer[i + 1]); }
                }
                Assert.That(right, Is.GreaterThan(1).And.GreaterThan(3 * left), "to the east, facing north");
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>the shipped ice, flat and on edge, is one scrape: knocks in a dropped-in recording would show here</summary>
        [TestCase(0)] [TestCase(0.8)]
        public void TheIceRecordingsAreOneScrape(double edge)
        {
            const int Rate = 48000;
            var audio = new RideAudio(Rate, new Rng(1).next, RideSounds.Takes(), 7);
            var rider = new Rider(null, null) { Speed = 14, OnGround = true, EdgeAngle = edge, Snow = { ice = 1, groomed = 0 } };
            var sounds = new RiderSounds(rider);
            var left = new float[Rate * 6];
            var right = new float[left.Length];
            for (int at = 0; at < left.Length; at += Rate / 60)
            {
                audio.Update(sounds, 1 / 60.0);
                audio.synth.Render(left, right, at, Rate / 60);
            }
            new Roughness(left[Rate..], Rate).AssertOneScrape($"edge {edge}");
        }

        [Test]
        public void RideSoundsRenderWindAndCarve()
        {
            var go = new GameObject("RideSounds");
            try
            {
                var rs = go.AddComponent<RideSounds>();
                // the Editor's audio thread would call Fill on the playing source too, racing the test's calls on one synth
                rs.enabled = false;
                rs.Init();
                Assert.That(go.GetComponent<AudioSource>().outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")));
                var r = new Rider(null, null) { Speed = 18, OnGround = true, EdgeAngle = 0.6 };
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

        /// <summary>
        /// In a closed stand the tail makes left and right differ; a mono output gets their mean and a 5.1 one
        /// left and right on its first two channels and the mean on the rest
        /// </summary>
        [Test]
        public void RideSoundsFillStereoMonoAndSurround()
        {
            var go = new GameObject("RideSounds");
            try
            {
                var rs = go.AddComponent<RideSounds>();
                // the Editor's audio thread would call Fill on the playing source too, racing the test's calls on one synth
                rs.enabled = false;
                rs.Init();
                var r = new Rider(null, null) { Speed = 18, OnGround = true, EdgeAngle = 0.6 };
                rs.sounds = new RiderSounds(r) { listenerCanopy = 1 };
                var stereo = new float[1024 * 2];
                bool wide = false;
                for (int f = 0; f < 60; f++)
                {
                    rs.Step(1 / 60.0);
                    rs.Fill(stereo, 2);
                    for (int i = 0; i < 1024; i++) wide |= stereo[2 * i] != stereo[2 * i + 1];
                }
                Assert.That(wide, Is.True, "the forest tail is stereo");
                var six = new float[512 * 6];
                rs.Fill(six, 6);
                for (int i = 0; i < 512; i++)
                {
                    float mid = 0.5f * (six[6 * i] + six[6 * i + 1]);
                    for (int c = 2; c < 6; c++) Assert.That(six[6 * i + c], Is.EqualTo(mid), $"channel {c} at {i}");
                }
                var mono = new float[512];
                rs.Fill(mono, 1);
                double sum = 0;
                foreach (var x in mono) sum += x * x;
                Assert.That(sum, Is.GreaterThan(0), "a mono output still sounds");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
