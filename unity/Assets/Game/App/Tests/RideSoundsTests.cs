using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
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
            PressRide();

            _sounds = Object.FindAnyObjectByType<RideSounds>();
            Assert.NotNull(_sounds, "the ride scene makes the ride sounds");
            for (float t1 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t1 < 3;)
            {
                app.Rides.Step(Time.deltaTime, new Sim.Input { Tuck = true });
                app.Scene.LateFrame(Time.deltaTime, RideView.Riding); // brings the effects back from the menu's silence
                yield return null;
            }
        }

        void PressRide()
        {
            var ride = _app.Menu.el.Q<Button>("ride");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
        }

        const float Dt = 1f / 60;

        /// <summary>the loudest continuous layer of the ride</summary>
        float Loudest()
        {
            var p = _sounds.Audio.synth.p;
            return p.Take(Synth.LAYERS).Concat(p.Skip(Synth.SGAIN).Take(Synth.SCRAPES)).Append(p[Synth.RUMBLE]).Append(p[Synth.LIFT])
                .Append(_sounds.Audio.synth.stone.Params[StoneScrape.Gain])
                .Concat(_sounds.Audio.synth.board.Params.Skip(BoardVoice.Gain).Take(SoundTakes.Steady)).Max();
        }

        void AssertHeard(string when) => Assert.That(Loudest(), Is.GreaterThan(0.02f), $"{when}: the ride is heard");
        void AssertQuiet(string when) => Assert.That(Loudest(), Is.LessThan(1e-3f), $"{when}: the ride is silent");

        static float ForestWind()
        {
            var now = Object.FindAnyObjectByType<ForestSounds>().Wind.Now;
            return (float)(now.EarGain + now.SoughGain);
        }

        /// <summary>the app's own frames for this long, and enough of them for the layers to ease</summary>
        static IEnumerator Run(float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            for (int i = 0; i < 60 || Time.realtimeSinceStartup - t0 < seconds; i++) yield return null;
        }

        /// <summary>
        /// The map and the main menu silence the ride and the forest round it, and riding brings them back; a tree's thump
        /// from the last ridden frame does not repeat behind the map, and a ride quit on a lift does not end in the next one.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TheMapAndTheMenuSilenceTheRide()
        {
            RunOptions.Current = GameOptions.Parse(new[] { "-windSpeed", "8" });
            yield return RideThreeSeconds();
            var rider = (RiderSounds)_sounds.sounds;
            _app.enabled = true;
            yield return Run(1);
            AssertHeard("riding");
            Assert.That(ForestWind(), Is.GreaterThan(0.01f), "riding: the wind is heard");

            rider.treeThump = 1;
            _app.OpenMap();
            yield return Run(3);
            Assert.AreEqual(AppState.Map, _app.State);
            AssertQuiet("the map");
            Assert.That(ForestWind(), Is.LessThan(1e-3f), "the map: no wind");
            Assert.True(GameMixer.Mixer.GetFloat("SfxVolume", out float mapDb));
            Assert.Greater(mapDb, -40, "the map: the effects bus stays up for a lift and a chase");
            var played = _sounds.Audio.log = new List<Voice>();
            yield return Run(1);
            Assert.IsEmpty(played, "the map: nothing new sounds");
            _sounds.Audio.log = null;

            _app.Map.Close();
            yield return Run(1);
            AssertHeard("the map closed");

            _app.BackToMenu();
            yield return Run(3);
            AssertQuiet("the main menu");
            Assert.That(ForestWind(), Is.LessThan(1e-3f), "the main menu: no wind");
            Assert.True(GameMixer.Mixer.GetFloat("SfxVolume", out float menuDb));
            Assert.AreEqual(GameMixer.Db(0), menuDb, 0.01, "the main menu: the effects bus is off");

            rider.onLift = true; // as a ride quit on a chair leaves it
            _sounds.Step(Dt);
            yield return Run(1);
            _sounds.Audio.log = played;
            PressRide();
            yield return Run(1);
            _sounds.Audio.log = null;
            Assert.False(played.Any(v => v.tone && v.arg == 1320), "no unload chime at the start of the next ride");
            Assert.True(GameMixer.Mixer.GetFloat("SfxVolume", out float rideDb));
            Assert.Greater(rideDb, -40, "riding again: the effects bus is back");
            _app.BackToMenu();
        }

        /// <summary>
        /// A frame that does not move the rider is silent whatever the screen: one with no ride step (the lift picker's), a
        /// paused replay, the free camera off the rider.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AHeldRiderIsSilent()
        {
            yield return RideThreeSeconds();
            var scene = _app.Scene;
            var rides = _app.Rides;
            IEnumerator Frames(int n, System.Action frame)
            {
                for (int i = 0; i < n; i++) { yield return null; frame(); }
            }
            void Ride()
            {
                rides.Step(Dt, new Sim.Input { Tuck = true });
                scene.LateFrame(Dt, RideView.Riding);
            }
            void Replay(ReplayKeys keys)
            {
                rides.ReplayFrame(Dt, keys);
                scene.LateFrame(Dt, RideView.Replay);
                rides.AfterCamera();
            }

            yield return Frames(20, Ride);
            AssertHeard("riding");
            yield return Frames(60, () => scene.LateFrame(Dt, RideView.Riding));
            AssertQuiet("no ride step, as under the lift picker");
            yield return Frames(20, Ride);
            AssertHeard("riding on");

            rides.OpenReplay();
            var viewer = rides.Replays.Viewer;
            yield return Frames(20, () => Replay(new ReplayKeys { Scrub = 1 })); // off the start, where the rider stands
            yield return Frames(30, () => Replay(default));
            Assert.True(viewer.Playing, "the replay plays");
            AssertHeard("a replay");
            yield return Frames(1, () => Replay(new ReplayKeys { PlayPause = true }));
            Assert.False(viewer.Playing, "the replay is paused");
            yield return Frames(60, () => Replay(default));
            AssertQuiet("a paused replay");
            yield return Frames(1, () => Replay(new ReplayKeys { PlayPause = true }));
            yield return Frames(20, () => Replay(default));
            AssertHeard("the replay plays on");
            rides.CloseReplay();

            yield return Frames(20, Ride);
            AssertHeard("riding after the replay");
            scene.Rig.EnterFree();
            yield return Frames(60, Ride);
            AssertQuiet("the free camera");
            _app.BackToMenu();
        }

        /// <summary>
        /// Beside a station the lift is heard, louder than further off; the frames that rest the ride's sounds rest it too (no
        /// ride step, as under the lift picker; the map), and it is back with the ride. Ambience at 0 turns it off.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ALiftIsHeardBesideItsStationAndRestsBehindAScreen()
        {
            yield return RideThreeSeconds();
            var scene = _app.Scene;
            var world = scene.World;
            var lift = scene.Lifts.All.First(l => l.kind == LiftKind.chair);
            IEnumerator At(double metres, int frames = 90)
            {
                var (x, y) = lift.UpAtBottom;
                _app.Rides.Session.Place(lift.bottom[0] - x * metres, lift.bottom[1] - y * metres, 0, false);
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    _app.Rides.Step(Dt, new Sim.Input());
                    scene.LateFrame(Dt, RideView.Riding);
                    scene.ListenFromCamera();
                }
            }
            yield return At(60);
            double far = world.Loudest;
            yield return At(5);
            Assert.That(world.Loudest, Is.GreaterThan(0.04).And.GreaterThan(1.5 * far), "beside the station");

            yield return null;
            scene.LateFrame(Dt, RideView.Riding);
            Assert.That(world.Loudest, Is.Zero, "no ride step, as under the lift picker");
            yield return At(5);
            Assert.That(world.Loudest, Is.GreaterThan(0.04), "riding on");

            _app.enabled = true;
            _app.OpenMap();
            yield return Run(0.5f);
            Assert.AreEqual(AppState.Map, _app.State);
            Assert.That(world.Loudest, Is.Zero, "the map");
            var hits = world.Log = new List<(WorldSlot, V3, double)>();
            yield return Run(10);
            Assert.IsEmpty(hits, "the map: no clunks");
            world.Log = null;
            _app.Map.Close();
            _app.enabled = false;

            _app.Settings["ambience"] = 0.0;
            _app.SettingChanged("ambience");
            Assert.AreEqual(0, world.Level, "Ambience at 0");
            _app.Settings["ambience"] = 1.0;
            _app.SettingChanged("ambience");
            Assert.AreEqual(1, world.Level);
            _app.BackToMenu();
        }

        /// <summary>
        /// The other riders are heard from the ride through the scene's own hook, and a bird's call fades with the ride's sound
        /// when the map opens.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OtherRidersAreHeardAndTheMapStopsABirdMidCall()
        {
            yield return RideThreeSeconds();
            var (scene, world, crowd) = (_app.Scene, _app.Scene.World, _app.Rides.Crowd);
            Assert.NotNull(scene.HearOthers, "the ride flow gives the scene its crowd");
            var r = _app.Rides.Session.Rider;
            crowd.Enabled = false;
            crowd.Enabled = true; // empty
            void Ride()
            {
                _app.Rides.Step(Dt, new Sim.Input());
                scene.LateFrame(Dt, RideView.Riding);
                scene.ListenFromCamera();
            }
            Ride();
            var line = crowd.Lines.Lines.OrderBy(l => { l.Nearest(r.X, r.Y, out double d); return d; }).First();
            // the nearest run people ride can be too far from the start to hear
            line.At(line.Nearest(r.X, r.Y, out _), out double x, out double y, out double tx, out double ty);
            r.Reset(x, y, System.Math.Atan2(tx, ty));
            double heard = 0;
            for (int i = 0; i < 120; i++)
            {
                if (i % 30 == 0) crowd.Add(line, line.Nearest(r.X, r.Y, out _));
                yield return null;
                Ride();
                heard = System.Math.Max(heard, world.Loudest);
            }
            Assert.That(heard, Is.GreaterThan(0.01), "a rider on the run beside you");

            var bus = Object.FindAnyObjectByType<WorldSounds>();
            Assert.IsTrue(bus.isActiveAndEnabled);
            _app.enabled = true;
            _app.OpenMap();
            yield return Run(0.5f);
            Assert.AreEqual(AppState.Map, _app.State);
            Assert.That(world.Loudest, Is.Zero, "the map");
            bus.enabled = false; // the audio thread is out of the way: what is left is read here
            world.Hit(WorldSlot.Raven, world.At + new V3(0, 5, 0), 1);
            yield return null;
            var buffer = new float[2 * 4800];
            for (int i = 0; i < 5; i++) bus.Fill(buffer, 2);
            Assert.That(buffer.All(x => x == 0), "nothing rings on behind the map");
            bus.enabled = true;
            _app.Map.Close();
            _app.BackToMenu();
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
        /// drops to 0.3 of its volume, a volume changed there included, until the ride resumes. The main menu has no effects.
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
            Levels(0, s.MusicVolume, "the menu on start: the saved music, no effects");

            s.SfxVolume = 0.4;
            app.SettingChanged("sfx");
            s.MusicVolume = 0.25;
            app.SettingChanged("music");
            Levels(0, 0.25, "set on the menu");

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
