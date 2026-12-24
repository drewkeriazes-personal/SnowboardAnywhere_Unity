using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>
    /// The forest's sounds on their own SFX source: a creak in a closed stand comes out panned, on any channel count; the
    /// wind recordings load from Resources, and the open ear wind is in both ears
    /// </summary>
    public class ForestSoundsTests
    {
        [TestCase(1)] [TestCase(2)] [TestCase(6)]
        public void ACreakComesOutOnEveryLayout(int channels)
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>();
                fs.enabled = false; // else the Editor's audio thread calls Fill on the playing source too, racing the test's calls
                fs.Init(1, default, default); // the creak alone, no wind under it
                Assert.That(go.GetComponent<AudioSource>().outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")));
                fs.Step(1 / 60.0, 1, 8, 0.1, 0);
                fs.Step(1000, 1, 8, 0.05, 0); // a lull: creaks fall due
                fs.Step(1 / 60.0, 1, 8, 0.2, 0); // the swell rises: one starts
                Assert.That(fs.Creaks.Fired, Is.EqualTo(1));

                var data = new float[1024 * channels];
                for (int i = 0; i < data.Length; i++) data[i] = 1; // the silent clip's samples are written over
                double[] energy = new double[channels];
                for (int block = 0; block < 20; block++)
                {
                    fs.Fill(data, channels);
                    for (int i = 0; i < data.Length; i++) energy[i % channels] += data[i] * data[i];
                }
                Assert.That(energy[0], Is.GreaterThan(0), "it sounds");
                if (channels >= 2)
                {
                    double pan = fs.Creaks.Last.Pan, a = (pan + 1) * Mathf.PI / 4;
                    Assert.That(System.Math.Sqrt(energy[1] / energy[0]), Is.EqualTo(System.Math.Tan(a)).Within(1).Percent, "equal-power pan");
                }
                for (int c = 2; c < channels; c++) Assert.That(energy[c], Is.EqualTo(0), $"channel {c} silent");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void SilentBeforeInitAndInTheOpen()
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>(); // Awake does not run in edit mode
                fs.enabled = false; // else the Editor's audio thread calls Fill on the playing source too, racing the test's calls
                var data = new float[512];
                for (int i = 0; i < data.Length; i++) data[i] = 1;
                fs.Fill(data, 2);
                Assert.That(data, Has.All.EqualTo(0f));
                fs.Init(1);
                for (int i = 0; i < 60 * 600; i++) fs.Step(1 / 60.0, 0, 8, (i % 600) / 600.0, 0);
                Assert.That(fs.Creaks.Fired, Is.EqualTo(0));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void TheWindRecordingsLoad()
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>();
                fs.Init(1);
                Assert.That((fs.Wind.HasEar, fs.Wind.HasSough), Is.EqualTo((true, true)),
                    $"{ForestSounds.EarClip}, {ForestSounds.SoughClip}");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(1)] [TestCase(2)] [TestCase(6)]
        public void TheOpenWindIsInBothEars(int channels)
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>();
                fs.enabled = false; // else the Editor's audio thread calls Fill on the playing source too, racing the test's calls
                fs.Init(1);
                var data = new float[1024 * channels];
                double[] energy = new double[channels];
                for (int frame = 0; frame < 120; frame++)
                {
                    fs.Step(1 / 60.0, 0, 8, 0.5, 0); // the open: no creak, no sough
                    fs.Fill(data, channels);
                    for (int i = 0; i < data.Length; i++) energy[i % channels] += data[i] * data[i];
                    if (channels >= 2)
                        for (int i = 0; i < data.Length; i += channels) Assert.That(data[i + 1], Is.EqualTo(data[i]));
                }
                Assert.That(energy[0], Is.GreaterThan(0), "it sounds");
                for (int c = 2; c < channels; c++) Assert.That(energy[c], Is.EqualTo(0), $"channel {c} silent");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void WithNoRecordingsTheCreaksStillPlay()
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>();
                fs.enabled = false; // else the Editor's audio thread calls Fill on the playing source too, racing the test's calls
                fs.Init(1, default, default);
                Assert.That((fs.Wind.HasEar, fs.Wind.HasSough), Is.EqualTo((false, false)));
                var data = new float[1024];
                for (int frame = 0; frame < 60; frame++)
                {
                    fs.Step(1 / 60.0, 0, 8, 0.5, 0); // the open: the ear wind would sound here
                    fs.Fill(data, 2);
                    Assert.That(data, Has.All.EqualTo(0f), "no ear wind without its recording");
                }
                fs.Step(1000, 1, 8, 0.05, 0);
                fs.Step(1 / 60.0, 1, 8, 0.2, 0);
                Assert.That(fs.Creaks.Fired, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
