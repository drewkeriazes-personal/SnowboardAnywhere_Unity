using NUnit.Framework;
using UnityEngine;

namespace SnowboardAnywhere.Game.Audio.Tests
{
    /// <summary>The forest's sounds on their own SFX source: a creak in a closed stand comes out panned, on any channel count</summary>
    public class ForestSoundsTests
    {
        [TestCase(1)] [TestCase(2)] [TestCase(6)]
        public void ACreakComesOutOnEveryLayout(int channels)
        {
            var go = new GameObject("ForestSounds", typeof(AudioSource));
            try
            {
                var fs = go.AddComponent<ForestSounds>();
                fs.Init(1);
                Assert.That(go.GetComponent<AudioSource>().outputAudioMixerGroup, Is.SameAs(GameMixer.Group("SFX")));
                fs.Step(1 / 60.0, 1, 8, 0.1);
                fs.Step(1000, 1, 8, 0.05); // a lull: creaks fall due
                fs.Step(1 / 60.0, 1, 8, 0.2); // the swell rises: one starts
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
                var data = new float[512];
                for (int i = 0; i < data.Length; i++) data[i] = 1;
                fs.Fill(data, 2);
                Assert.That(data, Has.All.EqualTo(0f));
                fs.Init(1);
                for (int i = 0; i < 60 * 600; i++) fs.Step(1 / 60.0, 0, 8, (i % 600) / 600.0);
                Assert.That(fs.Creaks.Fired, Is.EqualTo(0));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
