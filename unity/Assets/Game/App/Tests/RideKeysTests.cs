using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The riding keys of TS RidingState in the production ride, pressed on a virtual keyboard and pad through the app's
    /// own loop: B and E strap out and in (and what the prompt says), R held restarts, P shows the piste lines (and the
    /// mountain view shows them), Settings > Controls rebinds the camera, map and track keys, the squat slot. Play mode,
    /// needs packs/vail.
    /// </summary>
    public sealed class RideKeysTests
    {
        App _app;
        Keyboard _kb;
        Gamepad _pad;
        InputSettings.BackgroundBehavior _background;
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;

        [SetUp]
        public void Devices()
        {
            App.TestProfile = true;
            _background = InputSystem.settings.backgroundBehavior;
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("RideKeysKeyboard");
            _pad = InputSystem.AddDevice<Gamepad>("RideKeysPad");
        }

        [TearDown]
        public void NoDevices()
        {
            InputSystem.RemoveDevice(_kb);
            InputSystem.RemoveDevice(_pad);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            App.TestProfile = false;
        }

        IEnumerator BootToMenu()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            _app = UnityEngine.Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (_app.Menu == null || !_app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
        }

        IEnumerator Boot(Mode mode = Mode.free)
        {
            yield return BootToMenu();
            _app.Menu.Pick(mode);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            for (int i = 0; i < 10; i++) yield return null;
        }

        RideFlow Rides => _app.Rides;
        Rider Rider => _app.Rides.Session.Rider;

        void Keys(params Key[] keys)
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
        }

        IEnumerator Tap(Key k)
        {
            Keys(k);
            yield return null;
            Keys();
            yield return null;
        }

        IEnumerator TapPad(GamepadButton b)
        {
            _pad.MakeCurrent();
            InputSystem.QueueStateEvent(_pad, new GamepadState(b));
            yield return null;
            InputSystem.QueueStateEvent(_pad, new GamepadState());
            yield return null;
        }

        /// <summary>the rider at rest for the next frame's keys (on a slope the sim would have them sliding)</summary>
        void Still()
        {
            var r = Rider;
            r.Vx = r.Vy = r.Vz = 0;
            r.Speed = 0;
        }

        IEnumerator Seconds(float s)
        {
            float t0 = Time.time;
            while (Time.time - t0 < s) yield return null;
        }

        /// <summary>a spot on a run with no lift's prompt in reach, so E is the strap key there</summary>
        void AwayFromLifts()
        {
            var lifts = _app.Scene.Lifts;
            foreach (var run in _app.Rides.Session.Pack.Features.Runs)
                foreach (var p in run.Points)
                    if (lifts == null || lifts.NearestBoardable(p[0], p[1], 3 * LiftRide.PROMPT_RANGE) == null)
                    {
                        _app.Rides.Session.Place(p[0], p[1], 0, false);
                        Still();
                        return;
                    }
            Assert.Fail("Vail has a run point away from every lift");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator BStrapsOutWalksAndStrapsIn()
        {
            yield return Boot();
            AwayFromLifts();
            yield return null;
            Rider.Speed = 20;
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.None, Rider.StrapState, "too fast: still strapped in");
            Assert.AreEqual("slow down to unstrap", _app.Hud.promptText, "and the prompt says why");
            yield return Seconds(1.7f);
            StringAssert.DoesNotContain("slow down", _app.Hud.promptText, "for 1.5 s");

            Rider.Speed = 20;
            yield return Tap(Key.B);
            Assert.AreEqual("slow down to unstrap", _app.Hud.promptText);
            Still();
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.Off, Rider.StrapState, "at rest, B unstraps");
            StringAssert.DoesNotContain("slow down", _app.Hud.promptText, "a strap that starts clears the message");
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.Off, Rider.StrapState, "B mid-strap does nothing (busy)");
            yield return Seconds(1.2f);
            Assert.True(Rider.IsOnFoot, "on foot once the straps are off");
            StringAssert.Contains("strap in", _app.Hud.promptText);
            StringAssert.Contains("sprint", _app.Hud.promptText);
            yield return Seconds(0.3f);
            StringAssert.Contains("walk", _app.Hud.hintsText, "the hints are the walking ones");

            double x = Rider.X, y = Rider.Y;
            Keys(Key.W);
            yield return Seconds(1);
            Keys();
            Assert.Greater(Geom2D.Length(Rider.X - x, Rider.Y - y), 0.5, "W walks");
            yield return Seconds(0.5f);

            Still();
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.On, Rider.StrapState, "B straps back in");
            yield return Seconds(1.3f);
            Assert.False(Rider.IsOnFoot || Rider.Unstrapped, "on the board again");

            Still();
            yield return Tap(Key.E);
            Assert.AreEqual(StrapState.Off, Rider.StrapState, "away from lifts E unstraps too");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ByALiftBStrapsAndEBoards()
        {
            yield return Boot();
            var lifts = _app.Scene.Lifts;
            var lift = lifts.All.First(l => l.kind == LiftKind.chair
                && lifts.BoardableNear(l.bottom[0], l.bottom[1], 2 * LiftRide.BOARD_RANGE).Count == 1);
            double dx = lift.top[0] - lift.bottom[0], dy = lift.top[1] - lift.bottom[1];
            Rides.Session.Place(lift.bottom[0], lift.bottom[1], Math.Atan2(dx, dy), false);
            Still();
            yield return null;
            Assert.NotNull(Rides.Session.Lift.nearby);
            Still();
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.Off, Rider.StrapState, "B straps by a lift too");
            Assert.False(Rides.Session.OnLift, "and never boards");
            yield return Seconds(1.2f);
            Assert.True(Rider.IsOnFoot);

            // on foot, E boards (strapping in on the way) and the prompt is the lift's again
            Rides.Session.Place(lift.bottom[0], lift.bottom[1], Math.Atan2(dx, dy), false);
            Rider.IsOnFoot = true;
            Still();
            yield return null;
            Still();
            yield return Tap(Key.E);
            Assert.True(Rides.Session.OnLift, "E boards from on foot");
            Assert.False(Rider.Unstrapped, "strapped in on the chair (Rider.StrapInNow)");
            StringAssert.Contains("skip to the top", _app.Hud.promptText);
            Still();
            yield return Tap(Key.B);
            Assert.False(Rider.Unstrapped, "no strap on a lift");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator NoStrapInFreeFlyOrWithL3BoostingAChase()
        {
            yield return Boot(Mode.outrun);
            AwayFromLifts();
            _app.Scene.Rig.mode = CameraMode.free;
            yield return null;
            Still();
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.None, Rider.StrapState, "no strap in free fly");
            _app.Scene.Rig.mode = CameraMode.chase;
            yield return null;
            Assert.True(Rides.Outrun.active, "the chase runs");
            Still();
            yield return TapPad(GamepadButton.LeftStick);
            Assert.AreEqual(StrapState.None, Rider.StrapState, "L3 boosts while a chase runs, it does not strap");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator AnUnstrapStopsATrialRun()
        {
            yield return Boot(Mode.trial);
            var trial = Rides.Trial;
            Keys(Key.W);
            for (int i = 0; i < 1800 && trial.state != TrialState.running; i++) yield return null;
            Keys();
            Assert.AreEqual(TrialState.running, trial.state, "out of the start gate the run starts");
            Still();
            yield return Tap(Key.B);
            Assert.AreEqual(StrapState.Off, Rider.StrapState);
            Assert.AreEqual(TrialState.idle, trial.state, "unstrapping stops the run (TS modes.interrupt)");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator RHeldRestartsATapDoesNot()
        {
            yield return Boot();
            double sx = Rider.X, sy = Rider.Y; // ten frames from the run's start, where a restart puts the rider
            Keys(Key.W);
            yield return Seconds(3);
            Keys();
            double x = Rider.X, y = Rider.Y;
            Assert.That(Geom2D.Length(x - sx, y - sy), Is.GreaterThan(5), "away from the start");
            yield return Tap(Key.R);
            Assert.That(Geom2D.Length(Rider.X - x, Rider.Y - y), Is.LessThan(5), "a tap does not restart");
            Assert.IsNull(_app.Hud.restartRing.Shown);

            Keys(Key.R);
            yield return Seconds(0.3f);
            Assert.That(_app.Hud.restartRing.Shown, Is.InRange(0.3f, 0.8f), "the ring fills while R is held");
            Keys();
            yield return null;
            Assert.IsNull(_app.Hud.restartRing.Shown, "let go: the ring goes");

            // 0.4 s, the pause menu, 0.4 s: the hold starts again after the menu (TS RidingState.exit)
            Keys(Key.R);
            yield return Seconds(0.4f);
            Rides.OpenPause();
            yield return null;
            Assert.True(Rides.Paused);
            _app.Pause.Hide();
            yield return Seconds(0.4f);
            Assert.That(Geom2D.Length(Rider.X - sx, Rider.Y - sy), Is.GreaterThan(3), "no restart across the menu");
            yield return Seconds(0.4f);
            Keys();
            Assert.That(Geom2D.Length(Rider.X - sx, Rider.Y - sy), Is.LessThan(3), "held 0.6 s: back at the start");
            Assert.IsNull(_app.Hud.restartRing.Shown, "the ring hides once it fires");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator PShowsThePisteLinesAndTheMountainViewDoesToo()
        {
            yield return Boot();
            Assert.False(_app.Scene.PisteLines, "hidden at the start");
            yield return Tap(Key.P);
            Assert.True(_app.Scene.PisteLines, "P shows them");
            yield return TapPad(GamepadButton.DpadLeft);
            Assert.False(_app.Scene.PisteLines, "D-pad left hides them");
            _app.OpenMap();
            yield return null;
            yield return Tap(Key.V);
            Assert.True(_app.Scene.PisteLines, "the mountain view shows them");
            yield return Tap(Key.V);
            Assert.False(_app.Scene.PisteLines, "back to the 2D map: as the ride had them");
            yield return Tap(Key.M);
            Assert.AreEqual(AppState.Ride, _app.State, "M closes the map");
        }

        /// <summary>
        /// D-pad down (TS's track action with N) skips the song only where TS reads it: riding, on the map and in the
        /// replay viewer (RidingState, MapState, ReplayState). On the main menu and the pause menu it only moves the focus.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator DpadDownSkipsTheTrackOnlyRidingOnTheMapAndInReplay()
        {
            yield return BootToMenu();
            var music = _app.Scene.Music.queue;
            object playing = music.queue[music.qi];
            var focus = _app.Menu.nav.focused;
            yield return TapPad(GamepadButton.DpadDown);
            yield return null;
            Assert.AreNotSame(focus, _app.Menu.nav.focused, "on the main menu D-pad down moves the focus");
            Assert.AreSame(playing, music.queue[music.qi], "and the song plays on");

            var ride = _app.Menu.el.Q<Button>("ride");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            for (int i = 0; i < 10; i++) yield return null;
            playing = music.queue[music.qi];
            yield return TapPad(GamepadButton.DpadDown);
            Assert.AreNotSame(playing, music.queue[music.qi], "riding, D-pad down skips");

            yield return Tap(Key.Escape);
            yield return null;
            Assert.True(Rides.Paused, "Esc pauses");
            playing = music.queue[music.qi];
            yield return TapPad(GamepadButton.DpadDown);
            yield return null;
            Assert.AreSame(playing, music.queue[music.qi], "on the pause menu the song plays on");
            yield return Tap(Key.Escape);
            yield return null;
            Assert.False(Rides.Paused, "Esc resumes");

            yield return Tap(Key.M);
            yield return null;
            Assert.AreEqual(AppState.Map, _app.State, "M opens the map");
            playing = music.queue[music.qi];
            yield return TapPad(GamepadButton.DpadDown);
            Assert.AreNotSame(playing, music.queue[music.qi], "on the map, D-pad down skips");
            yield return Tap(Key.M);
            yield return null;
            Assert.AreEqual(AppState.Ride, _app.State, "M closes it");

            yield return Seconds(2); // something recorded to rewind and replay
            Keys(Key.Backspace);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.True(Rides.Replays.Rewinding, "Backspace held rewinds");
            playing = music.queue[music.qi];
            yield return TapPad(GamepadButton.DpadDown);
            yield return null;
            Assert.AreSame(playing, music.queue[music.qi], "in the rewind the song plays on (TS RewindState reads only the rewind key)");
            Keys();
            yield return null;
            yield return null;
            Assert.False(Rides.Replays.Rewinding, "let go, the rewind lands");
            Rides.OpenReplay();
            yield return null;
            yield return null;
            Assert.True(Rides.Replaying, "the replay viewer is open");
            playing = music.queue[music.qi];
            yield return TapPad(GamepadButton.DpadDown);
            Assert.AreNotSame(playing, music.queue[music.qi], "in the replay viewer, D-pad down skips");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator SettingsRebindTheCameraMapTrackAndSquat()
        {
            yield return Boot();
            var keys = _app.Settings.obj("keys");
            keys["camera"] = new List<object> { "KeyV" };
            keys["map"] = new List<object> { "KeyJ" };
            keys["squat"] = new List<object> { "ControlLeft" };
            keys["track"] = new List<object> { "KeyU" };
            _app.SettingChanged("keys");
            yield return null;

            var home = _app.Scene.Rig.mode;
            yield return Tap(Key.C);
            Assert.AreEqual(home, _app.Scene.Rig.mode, "C is no longer the camera key");
            yield return Tap(Key.V);
            Assert.AreNotEqual(home, _app.Scene.Rig.mode, "V changes camera");

            yield return Tap(Key.M);
            Assert.AreEqual(AppState.Ride, _app.State, "M no longer opens the map");
            yield return Tap(Key.J);
            Assert.AreEqual(AppState.Map, _app.State, "J opens it");
            yield return Tap(Key.J);
            Assert.AreEqual(AppState.Ride, _app.State, "and closes it");

            Assert.That(_app.Scene.Music.TrackBindings, Is.EquivalentTo(new[] { "<Keyboard>/u", "<Gamepad>/dpad/down" }), "Next track");

            Keys(Key.LeftCtrl);
            yield return null;
            yield return null;
            Assert.True(Rides.Controls.Input.Squat, "the squat slot squats");
            Assert.False(Rides.Controls.Input.Grab, "without grabbing");
            Keys(Key.LeftShift);
            yield return null;
            yield return null;
            Assert.True(Rides.Controls.Input.Squat && Rides.Controls.Input.Grab, "Shift squats and grabs");
            Keys();
        }
    }
}
