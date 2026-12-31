using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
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
    /// The replay viewer and the practice rewind in the production ride (TS statecheck's replay and rewind states): the
    /// recording, the frozen sim under it, the trees shaken without their snow, the cameras, the hour and the photo, the
    /// rewind's landing and the trial it stops, and the keys with the app's own loop. Play mode, needs packs/vail.
    /// </summary>
    public sealed class ReplayRideTests
    {
        const float Dt = 1f / 60;
        static readonly string[] OwnTracks = { "board tracks", "boot skid tracks" };
        App _app;

        [SetUp] public void TestProfile() => App.TestProfile = true;
        [TearDown] public void PlayerProfile() => App.TestProfile = false;

        IEnumerator Boot(Mode mode = Mode.free)
        {
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            float t0 = Time.realtimeSinceStartup;
            while (_app.Menu == null || !_app.Menu.ready)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            _app.enabled = false;
            _app.Menu.Pick(mode);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            yield return null;
        }

        RideFlow Rides => _app.Rides;
        ReplayFlow Replays => _app.Rides.Replays;
        Rider Rider => _app.Rides.Session.Rider;

        void Ride(int frames, Sim.Input input = null)
        {
            for (int i = 0; i < frames; i++)
            {
                Rides.Step(Dt, input ?? new Sim.Input());
                _app.Scene.LateFrame(Dt, RideView.Riding);
                Rides.HudFrame(Dt);
            }
        }

        /// <summary>one viewer frame as App runs it: the keys, the camera on the replayed pose, then the sim's rider back</summary>
        void View(ReplayKeys keys = default)
        {
            Rides.ReplayFrame(Dt, keys);
            _app.Scene.LateFrame(Dt, RideView.Replay);
            Rides.AfterCamera();
        }

        void RewindHeld(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Rides.RewindFrame(Dt);
                _app.Scene.LateFrame(Dt, RideView.Replay);
                Rides.AfterCamera();
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator RecordsAndFreezesTheSim()
        {
            yield return Boot();
            Assert.AreEqual("ride a little first", Replays.Blocked(false), "no recording yet");
            Ride(120);
            Assert.That(Replays.Recording.samples.Count, Is.InRange(39, 41), "2 s at 20 Hz: the first step, then every sixth");
            _app.Scene.Rig.mode = CameraMode.free;
            int n = Replays.Recording.samples.Count;
            Ride(30);
            Assert.AreEqual(n, Replays.Recording.samples.Count, "no steps in free fly, no samples");
            _app.Scene.Rig.mode = CameraMode.chase;
            Ride(60);
            Assert.IsNull(Replays.Blocked(false));

            _app.Settings["inputView"] = true;
            Ride(1);
            Assert.AreEqual(DisplayStyle.Flex, _app.Hud.input.el.style.display.value, "the input display while riding");
            var r = Rider;
            double x = r.X, y = r.Y, z = r.Z, speed = r.Speed, edge = r.Edge, dist = Rides.RunStats.distance;
            int tracks = _app.Scene.TrackSections, samples = Replays.Recording.samples.Count;
            double t = Replays.Recording.t;
            Rides.OpenReplay();
            Assert.True(Replays.ViewerOpen);
            Assert.AreEqual(Replays.Recording.start, Replays.Viewer.Time, 1e-9, "under 30 s recorded: from the start");
            for (int i = 0; i < 60; i++)
            {
                r.Pressing = true; // the ride's own press is not the recording's
                Rides.ReplayFrame(Dt, default);
                var s = Replays.Recording.at(Replays.Viewer.Time);
                Assert.AreEqual(s.x, r.X, 1e-9, "the recorded moment on the rider");
                _app.Scene.LateFrame(Dt, RideView.Replay);
                Rides.AfterCamera();
                Assert.AreEqual(x, r.X, "the sim's rider back after the camera");
                r.Pressing = false;
            }
            Assert.False(_app.Hud.balance.State.Visible, "no balance meter in the viewer");
            Assert.AreEqual(DisplayStyle.None, _app.Hud.input.el.style.display.value, "no input display in the viewer");
            Assert.True(_app.Hud.replayBar.Visible);
            StringAssert.Contains("REPLAY", _app.Hud.replayBar.HeadText);
            Assert.AreEqual(y, r.Y); Assert.AreEqual(z, r.Z); Assert.AreEqual(speed, r.Speed); Assert.AreEqual(edge, r.Edge);
            Assert.AreEqual(dist, Rides.RunStats.distance, "no run stats under the recording");
            Assert.AreEqual(tracks, _app.Scene.TrackSections, "no tracks laid along the replayed line");
            Assert.AreEqual(samples, Replays.Recording.samples.Count, "nothing recorded while it plays");
            Assert.AreEqual(t, Replays.Recording.t);

            // the speed lines stay off under a fast recording
            foreach (var s in Replays.Recording.samples) s.vx = 40;
            for (int i = 0; i < 60; i++) View();
            Assert.AreEqual(0, _app.Hud.speedLines.lines.Strength, "no speed lines in a replay");

            Rides.CloseReplay();
            Assert.False(Replays.ViewerOpen);
            Assert.False(_app.Hud.replayBar.Visible);
            Assert.AreEqual(x, r.X, "closed: the ride carries on from where it was");
            RewindHeld(1);
            Assert.AreEqual(DisplayStyle.Flex, _app.Hud.input.el.style.display.value, "the input display stays in the rewind, as TS");
            Rides.LandRewind();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator CamerasHourAndPhoto()
        {
            yield return Boot();
            Ride(180, new Sim.Input { Tuck = true });
            Rides.OpenReplay();
            var rig = _app.Scene.Rig;
            var cam = Camera.main;
            double FromRider()
            {
                var s = Replays.Recording.at(Replays.Viewer.Time);
                var (x, y, _) = WorldFrame.ToPack(cam.transform.position);
                return Geom2D.Length(x - s.x, y - s.y);
            }
            Vector3 stood = cam.transform.position;
            View();
            Assert.Less(FromRider(), 12, "it opens on the follow camera, already behind the recorded rider");
            Assert.Greater(Vector3.Distance(stood, cam.transform.position), 1, "not where the ride stopped");
            for (int i = 0; i < 30; i++) View();
            Assert.Less(FromRider(), 12, "and stays with the rider");
            View(new ReplayKeys { NextCamera = true });
            Assert.AreEqual(ReplayCamera.Trackside, Replays.Viewer.Camera);
            var (cx, cy, cz) = WorldFrame.ToPack(cam.transform.position);
            Replays.Recording.overlay(Rider, Replays.Recording.at(Replays.Viewer.Time), Rides.Session.RiderGround);
            double d = Geom2D.Length(cx - Rider.X, cy - Rider.Y);
            Rides.AfterCamera();
            Assert.That(d, Is.InRange(20.0, 46.0), "beside the line, 25 m ahead and 10 m out, moved on past 45 m");
            Assert.AreEqual(Rides.Session.RiderGround.groundHeight(cx, cy) + 1.6, cz, 0.05, "1.6 m over the snow");
            Assert.AreEqual(Mathf.Max(15, (float)_app.Settings.num("fov") - 25), cam.fieldOfView, 1e-3);

            View(new ReplayKeys { NextCamera = true });
            Assert.AreEqual(CameraMode.free, rig.mode, "the viewer's free camera");
            yield return AStickFliesIt(cam);
            View(new ReplayKeys { Later = true });
            var clock = _app.Scene.Sky.Clock;
            Assert.AreEqual(12.5, clock.HeldHour, "the viewer's hour held over the day");
            Assert.AreEqual(12.5, clock.Hour(System.DateTime.UtcNow), "the viewer's hour on the sky");
            Assert.False(clock.OnPackSun, "the sun drawn from the viewer's hour, not the pack's");
            Assert.AreEqual(SnowboardAnywhere.Game.Sky.SkyClock.Mode.Pack, clock.Setting, "the day's setting kept under the viewer");
            View(new ReplayKeys { ZoomIn = true });
            Assert.AreEqual(5, _app.Scene.PhotoFov);

            View(new ReplayKeys { Clean = true });
            Assert.True(_app.Hud.el.ClassListContains("clean"), "H: the clean view");
            Assert.False(_app.Hud.replayBar.Visible);
            var marks = new UiMarks(_app);
            for (int i = 0; i < 3; i++) yield return null; // the panel lays them out and draws them
            marks.AssertOnScreen("before the photo");
            View(new ReplayKeys { Photo = true });
            Assert.True(Replays.TakingPhoto);
            for (int i = 0; i < 10 && Replays.TakingPhoto; i++) yield return null;
            Assert.False(Replays.TakingPhoto);
            Assert.NotNull(Replays.LastPhoto);
            Assert.True(File.Exists(Replays.LastPhoto), Replays.LastPhoto);
            Assert.Greater(new FileInfo(Replays.LastPhoto).Length, 1000, "a PNG of the view");
            UiMarks.AssertNotIn(Replays.LastPhoto);
            yield return null;
            marks.AssertOnScreen("after the photo");
            marks.Remove();

            View(new ReplayKeys { NextCamera = true });
            Assert.AreEqual(ReplayCamera.Follow, Replays.Viewer.Camera);
            Assert.AreEqual(rig.home, rig.mode);
            Assert.Less(FromRider(), 12, "round again to follow: cut to the rider");
            View(new ReplayKeys { NextCamera = true });
            View(new ReplayKeys { NextCamera = true });

            Rides.CloseReplay();
            Assert.AreEqual(rig.home, rig.mode, "the free camera ends with the viewer");
            Assert.Null(clock.HeldHour, "the viewer's hour let go");
            Assert.True(clock.OnPackSun, "the setting's sun back");
            Assert.AreEqual(0, _app.Scene.PhotoFov);
            Assert.False(_app.Hud.el.ClassListContains("clean"));
        }

        /// <summary>the left stick on a virtual pad moves the viewer's free camera</summary>
        IEnumerator AStickFliesIt(Camera cam)
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var pad = InputSystem.AddDevice<Gamepad>("ReplayTestPad");
            try
            {
                View();
                var from = cam.transform.position;
                View();
                Assert.AreEqual(0, Vector3.Distance(from, cam.transform.position), 1e-4, "it holds still untouched");
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.right });
                yield return null;
                View();
                Assert.Greater(Vector3.Dot(cam.transform.position - from, cam.transform.right), 0.5f, "stick right: it moves right");
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheMarkedSpanIsSavedAsAMenuTake()
        {
            yield return Boot();
            Ride(240, new Sim.Input { Tuck = true });
            string dir = Path.Combine(Path.GetTempPath(), "sba-takes-" + System.Guid.NewGuid().ToString("N"));
            Replays.AttractDir = dir;
            AttractGhost saved = null;
            Replays.TakeSaved += g => saved = g;
            int ghosts = _app.Ghosts.count;
            Rides.OpenReplay();
            View(new ReplayKeys { SaveTake = true });
            Assert.False(Directory.Exists(dir), "no marks: nothing written");
            Assert.Null(saved);
            View(new ReplayKeys { MarkIn = true });
            for (int i = 0; i < 90; i++) View();
            View(new ReplayKeys { MarkOut = true });
            View(new ReplayKeys { SaveTake = true });
            try
            {
                var files = Directory.GetFiles(dir, "take-1.json", SearchOption.AllDirectories);
                Assert.AreEqual(1, files.Length, "take-1.json in the resort's folder");
                string file = files[0];
                Assert.True(File.ReadAllText(Path.Combine(dir, "index.json")).Contains("take-1.json"), "listed in index.json");
                Assert.NotNull(saved, "handed to the menu's ghosts");
                Assert.AreEqual("take-1.json", saved.file);
                var take = AttractTake.parse(File.ReadAllText(file));
                Assert.AreEqual(_app.Settings.str("discipline"), take.discipline);
                Assert.AreEqual(0, take.replay.samples[0].t, 1e-9, "times from the in");
                Assert.That(take.replay.end, Is.InRange(1.4, 1.6), "the 1.5 s marked");
                Assert.AreEqual(ghosts + 1, _app.Ghosts.count, "riding behind the menu now");
            }
            finally { Directory.Delete(dir, true); }
            Assert.Null(_app.Hud.replayBar.TakeText, "no take line without -debug");
            Rides.CloseReplay();
        }

        /// <summary>the quads of his own track that are drawn: those that join two sections</summary>
        int DrawnQuads()
        {
            int n = 0;
            foreach (var f in _app.Scene.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!OwnTracks.Contains(f.name)) continue;
                var idx = f.sharedMesh.GetIndices(0);
                for (int i = 0; i < idx.Length; i += 6) if (idx[i] != idx[i + 1]) n++;
            }
            return n;
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheTrackIsCutAsTheReplayRides()
        {
            yield return Boot();
            Ride(240, new Sim.Input { Tuck = true, Grab = true });
            Assert.True(Replays.Recording.samples.Last().trick.Grab, "the grab he held is recorded");
            int whole = DrawnQuads();
            Assert.Greater(whole, 0, "he cut a track");
            Rides.OpenReplay();
            View();
            int first = DrawnQuads();
            Assert.Less(first, whole / 2, "at the start of the recording most of it is not cut yet");
            for (int i = 0; i < 120; i++) View();
            int half = DrawnQuads();
            Assert.That(half, Is.GreaterThan(first).And.LessThan(whole), "two seconds on, more of it is");
            Rides.CloseReplay();
            Assert.AreEqual(whole, DrawnQuads(), "closed: all of it is back");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator RewindLandsOnTheSnowEarlier()
        {
            yield return Boot();
            Ride(240, new Sim.Input { Tuck = true });
            double end = Replays.Recording.end;
            int cut = DrawnQuads();
            RewindHeld(30);
            Assert.True(Replays.Rewinding);
            Assert.AreEqual(1, Replays.Rewind.Back, 1e-3, "back twice as fast as it is held");
            int shown = DrawnQuads();
            Assert.Less(shown, cut, "the track he rewinds over is not cut yet");
            Rides.LandRewind();
            Assert.False(Replays.Rewinding);
            _app.Scene.LateFrame(Dt, RideView.Riding);
            Assert.That(DrawnQuads(), Is.InRange(1, shown), "and gone once he lands before it");
            var last = Replays.Recording.samples.Last();
            Assert.That(last.t, Is.LessThanOrEqualTo(end - 0.95), "the recording cut where the rider lands");
            Assert.AreEqual(last.x, Rider.X, 1e-9);
            Assert.AreEqual(last.y, Rider.Y, 1e-9);
            Assert.AreEqual(0, Rider.Vz);
            Assert.True(Rider.OnGround);
            Ride(30, new Sim.Input { Tuck = true });
            Assert.Greater(Replays.Recording.end, last.t, "it records on from there");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheTrialStopsAsTs()
        {
            yield return Boot(Mode.trial);
            var trial = Rides.Trial;
            var tuck = new Sim.Input { Tuck = true };
            for (int i = 0; i < 1200 && trial.state != TrialState.running; i++) Ride(1, tuck);
            Assert.AreEqual(TrialState.running, trial.state, "out of the start gate");
            Ride(60, tuck);
            RewindHeld(10);
            Assert.AreEqual(TrialState.running, trial.state, "held, the run waits (TS cancels it on landing)");
            Rides.LandRewind();
            Assert.AreEqual(TrialState.idle, trial.state, "landed: Rewound");

            Rides.TrialKey();
            for (int i = 0; i < 1200 && trial.state != TrialState.running; i++) Ride(1, tuck);
            Ride(60, tuck);
            int n = Replays.Recording.samples.Count;
            for (int i = n - 40; i < n; i++) Replays.Recording.samples[i].on = 1; // on foot over the last two seconds
            RewindHeld(10);
            Assert.AreEqual(TrialState.idle, trial.state, "rewinding over an on-foot span ends the run (the trial's frozen frame)");
            Rides.LandRewind();

            Rides.TrialKey();
            for (int i = 0; i < 1200 && trial.state != TrialState.running; i++) Ride(1, tuck);
            Ride(60, tuck);
            Rides.OpenReplay();
            Assert.AreEqual(TrialState.idle, trial.state, "the viewer stops the run (Replay)");
            Rides.CloseReplay();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ReplayShakesTreesWithoutTakingSnow()
        {
            yield return Boot();
            Ride(120);
            var trees = _app.Scene.Trees;
            for (int i = 0; i < 600 && !trees.Settled; i++) { Ride(1); yield return null; }
            var crowns = new TreeCrowns(trees.Stream.Cells, trees.Pack.Meta.Instances);
            var ground = Rides.Session.RiderGround;
            var hit = new CrownHit();
            double tx = double.NaN, ty = 0;
            for (int j = -80; j <= 80 && double.IsNaN(tx); j++)
                for (int i = -80; i <= 80; i++)
                {
                    double x = Rider.X + i, y = Rider.Y + j;
                    if (crowns.CrownContact(x, y, ground.groundHeight(x, y), hit)) { tx = x; ty = y; break; }
                }
            Assert.False(double.IsNaN(tx), "a needled crown near the start");
            Assert.AreEqual(0, Shader.GetGlobalFloat("_TreeShedN"), "no tree shaken yet");
            // the recording rides through that crown
            var samples = Replays.Recording.samples;
            for (int k = 0; k < samples.Count; k++)
            {
                var s = samples[k];
                s.x = tx + (k - samples.Count / 2) * 0.2; s.y = ty; s.z = ground.groundHeight(s.x, s.y);
                s.vx = 4; s.vy = 0; s.f = 1;
            }
            Rides.OpenReplay();
            for (int i = 0; i < 300; i++) View();
            Assert.Greater(Shader.GetGlobalFloat("_TreeShedN"), 0, "the replayed pass shakes the tree");
            Rides.CloseReplay();
            Ride(1);
            Assert.AreEqual(0, Shader.GetGlobalFloat("_TreeShedN"), "and leaves the live trees their snow");
        }

        /// <summary>K, R, Backspace and Esc on a virtual keyboard with the app's own loop (TS statecheck's replay checks)</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator KeysAsTs()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var kb = InputSystem.AddDevice<Keyboard>("ReplayTestKeyboard");
            try
            {
                yield return Boot();
                _app.enabled = true;
                for (int i = 0; i < 900 && Replays.Recording.samples.Count <= 21; i++) yield return null;
                Assert.IsNull(Replays.Blocked(false), "recorded enough to open");

                IEnumerator Press(Key k)
                {
                    kb.MakeCurrent();
                    InputSystem.QueueStateEvent(kb, new KeyboardState(k));
                    yield return null;
                    InputSystem.QueueStateEvent(kb, new KeyboardState());
                    yield return null;
                }

                yield return Press(Key.K);
                Assert.True(Replays.ViewerOpen, "K opens the viewer");
                Replays.Restore(); // the sim's rider, not the replayed pose the coroutine sees between Update and LateUpdate
                double x = Rider.X, y = Rider.Y;
                yield return Press(Key.R);
                Replays.Restore();
                Assert.AreEqual(x, Rider.X, "R does nothing in the viewer");
                Assert.AreEqual(y, Rider.Y);
                yield return Press(Key.Escape);
                Assert.False(Replays.ViewerOpen, "Esc closes it");
                yield return null;
                Assert.False(Rides.Paused, "and does not pause");
                yield return Press(Key.K);
                Assert.True(Replays.ViewerOpen);
                yield return Press(Key.K);
                Assert.False(Replays.ViewerOpen, "K again closes it");

                kb.MakeCurrent();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Backspace));
                for (int i = 0; i < 10; i++) yield return null;
                Assert.True(Replays.Rewinding, "Backspace held rewinds");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null;
                yield return null;
                Assert.False(Replays.Rewinding, "let go, it lands");

                _app.OpenMap();
                Assert.AreEqual(AppState.Map, _app.State);
                x = Rider.X;
                yield return Press(Key.K);
                yield return Press(Key.R);
                Assert.False(Replays.ViewerOpen, "nothing opens behind the map");
                Assert.AreEqual(x, Rider.X, "and R does nothing there");
                Assert.AreEqual(AppState.Map, _app.State, "R does not leave the map");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        /// <summary>Esc while the rewind is held lands it, then opens the pause menu (TS RewindState)</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator EscInTheRewindLandsThenPauses()
        {
            var background = InputSystem.settings.backgroundBehavior;
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var kb = InputSystem.AddDevice<Keyboard>("ReplayTestKeyboard");
            try
            {
                yield return Boot();
                _app.enabled = true;
                for (int i = 0; i < 900 && Replays.Recording.samples.Count <= 21; i++) yield return null;
                kb.MakeCurrent();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Backspace));
                for (int i = 0; i < 10; i++) yield return null;
                Assert.True(Replays.Rewinding);
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Backspace, Key.Escape));
                yield return null;
                Assert.False(Replays.Rewinding, "Esc in the rewind lands");
                Assert.True(Rides.Paused, "and pauses");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        [Test]
        public void ReplayAndRewindRebind()
        {
            string file = Path.Combine(Application.dataPath, "Game", "Ride", "Ride.inputactions");
            var actions = InputActionAsset.FromJson(File.ReadAllText(file));
            var map = actions.FindActionMap("Ride", true);
            Assert.That(map.FindAction("Replay", true).bindings.Select(b => b.path),
                Is.EquivalentTo(new[] { "<Keyboard>/k", "<Gamepad>/select" }));
            Assert.That(map.FindAction("Rewind", true).bindings.Select(b => b.path), Is.EquivalentTo(new[] { "<Keyboard>/backspace" }));
            Assert.Contains(("Replay", "replay"), Bindings.RIDE);
            Assert.Contains(("Rewind", "rewind"), Bindings.RIDE);
            Object.DestroyImmediate(actions);
        }
    }
}
