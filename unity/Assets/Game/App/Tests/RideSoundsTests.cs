using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The ride sounds reach the speakers: Main.unity on synth, RIDE, about 3 s down the start run tucking, then the
    /// sounds' AudioSource plays into the mixer's SFX group, unmuted, and the audio thread has written real output (not
    /// only a synth that renders when a test calls it). Play mode, needs packs/synth.
    /// </summary>
    public sealed class RideSoundsTests
    {
        [SetUp]
        public void TestProfile()
        {
            App.TestProfile = true;
            App.NextPack = "synth";
        }

        [TearDown]
        public void PlayerProfile()
        {
            App.TestProfile = false;
            App.NextPack = null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator RideIsNotSilent()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (app.Menu == null || !app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 300, "the menu goes live");
                yield return null;
            }
            app.enabled = false; // the frames below are the script's, not the devices'
            app.Menu.Pick(Mode.free);
            var ride = app.Menu.el.Q<Button>("ride");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, app.State);

            var sounds = Object.FindAnyObjectByType<RideSounds>();
            Assert.NotNull(sounds, "the ride scene makes the ride sounds");
            for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 3;)
            {
                app.Rides.Step(Time.deltaTime, new Sim.Input { tuck = true });
                yield return null;
            }

            var src = sounds.GetComponent<AudioSource>();
            Assert.True(sounds.isActiveAndEnabled, "the sounds' filter runs only while the component is enabled");
            Assert.True(src.isPlaying, "the sounds' source plays");
            Assert.AreSame(GameMixer.Group("SFX"), src.outputAudioMixerGroup, "into the SFX group");
            Assert.False(src.mute, "not muted");
            Assert.Greater(src.volume, 0, "source volume");
            Assert.False(AudioListener.pause, "the listener is not paused");
            Assert.Greater(AudioListener.volume, 0, "listener volume");
            Assert.True(GameMixer.Mixer.GetFloat("SfxVolume", out float sfxDb), "SfxVolume is exposed");
            Assert.Greater(sfxDb, -40, "SFX bus level (dB)");
            Assert.False(app.Settings.on("mute"), "the setting does not mute");
            double speed = app.Rides.Session.Rider.speed;
            TestContext.WriteLine($"speed {speed:F1} m/s, peak output RMS {sounds.PeakOutputRms:F4}, SFX bus {sfxDb:F1} dB");
            Assert.Greater(speed, 3, "the rider got going");
            Assert.Greater(sounds.PeakOutputRms, 1e-3f, "the audio thread wrote the ride sounds");
            app.BackToMenu();
        }
    }
}
