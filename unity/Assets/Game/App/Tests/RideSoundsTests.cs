using System.Collections;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Options;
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
            RunOptions.Current = null;
        }

        App _app;
        RideSounds _sounds;

        /// <summary>Main.unity to a live menu, RIDE in free ride, then about 3 s down the start run tucking</summary>
        IEnumerator RideThreeSeconds()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            var app = _app = Object.FindAnyObjectByType<App>();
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

            _sounds = Object.FindAnyObjectByType<RideSounds>();
            Assert.NotNull(_sounds, "the ride scene makes the ride sounds");
            for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 3;)
            {
                app.Rides.Step(Time.deltaTime, new Sim.Input { Tuck = true });
                yield return null;
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator RideIsNotSilent()
        {
            yield return RideThreeSeconds();
            var (app, sounds) = (_app, _sounds);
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
            double speed = app.Rides.Session.Rider.Speed;
            TestContext.WriteLine($"speed {speed:F1} m/s, peak output RMS {sounds.PeakOutputRms:F4}, SFX bus {sfxDb:F1} dB");
            Assert.Greater(speed, 3, "the rider got going");
            Assert.Greater(sounds.PeakOutputRms, 1e-3f, "the audio thread wrote the ride sounds");
            app.BackToMenu();
        }

        /// <summary>
        /// -mute (the tools' runs) silences only the listener: the ride sounds still render on the audio thread, so a muted
        /// run costs what a played one does, and the dev console's `reset mute` turns the sound back on.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator MuteKeepsTheSoundsRunningSilent()
        {
            RunOptions.Current = GameOptions.Parse(new[] { "-mute" });
            yield return RideThreeSeconds();
            Assert.AreEqual(0f, AudioListener.volume, "-mute silences the listener");
            Assert.True(_sounds.GetComponent<AudioSource>().isPlaying, "the sounds' source still plays");
            Assert.Greater(_sounds.PeakOutputRms, 1e-3f, "the audio thread still writes the ride sounds");
            Assert.True(RunOptions.Current.Reset("mute"), "the console's reset mute");
            Assert.AreEqual(1f, AudioListener.volume, "sound back on");
            _app.BackToMenu();
        }

        /// <summary>
        /// Settings > Audio drives the mixer (TS Session applySettings, GameAudio setVolumes and setDuck): the volumes from
        /// the menu's settings, Mute silences both buses, and behind the pause menu the effects go silent and the music
        /// drops to 0.3 of its volume, a volume changed there included, until the ride resumes.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator VolumesMuteAndPauseDriveTheMixer()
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
            var s = app.Settings;
            Levels(s.SfxVolume, s.MusicVolume, "the saved volumes on start");

            s.SfxVolume = 0.4;
            app.SettingChanged("sfx");
            s.MusicVolume = 0.25;
            app.SettingChanged("music");
            Levels(0.4, 0.25, "set on the menu");

            app.Menu.Pick(Mode.free);
            var ride = app.Menu.el.Q<Button>("ride");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, app.State);
            yield return null;
            yield return null;
            Levels(0.4, 0.25, "riding");

            s.Muted = true;
            app.SettingChanged("mute");
            Levels(0, 0, "muted");
            s.Muted = false;
            app.SettingChanged("mute");
            Levels(0.4, 0.25, "unmuted");

            app.Rides.OpenPause();
            yield return null; // LateUpdate reads the paused view after this frame's Update
            yield return null;
            Levels(0, 0.25 * MusicPlayer.PausedDuck, "paused");
            s.SfxVolume = 0.6;
            app.SettingChanged("sfx");
            Levels(0, 0.25 * MusicPlayer.PausedDuck, "an Effects change behind the pause stays silent");

            app.Pause.Hide();
            yield return null;
            yield return null;
            Levels(0.6, 0.25, "resumed");

            s.SfxVolume = 0.8;
            s.MusicVolume = 0.5;
            app.SettingChanged("sfx");
            app.BackToMenu();
        }

        static void Levels(double sfx, double music, string what)
        {
            Assert.True(GameMixer.Mixer.GetFloat("SfxVolume", out float sfxDb), "SfxVolume is exposed");
            Assert.True(GameMixer.Mixer.GetFloat("MusicVolume", out float musicDb), "MusicVolume is exposed");
            Assert.AreEqual(GameMixer.Db((float)sfx), sfxDb, 0.01, $"{what}: SFX dB");
            Assert.AreEqual(GameMixer.Db((float)music), musicDb, 0.01, $"{what}: music dB");
        }
    }
}
