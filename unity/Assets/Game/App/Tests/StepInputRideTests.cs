using System.Collections;
using System.Linq;
using System.Threading;
using NUnit.Framework;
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
    /// The devices' own times through RideControls to the sim step they fell in, and the production ride ridden again from
    /// the inputs it kept. The rules are dotnet's (StepHandsTests, ResimTests); this is the Input System and the scene under
    /// them. Play mode, needs packs/vail.
    /// </summary>
    public sealed class StepInputRideTests
    {
        const float Dt = 1f / 60;
        App _app;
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
            _pad = InputSystem.AddDevice<Gamepad>("StepInputPad");
        }

        [TearDown]
        public void NoDevices()
        {
            InputSystem.RemoveDevice(_pad);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            App.TestProfile = false;
        }

        RideFlow Rides => _app.Rides;

        IEnumerator Boot()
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
            _app.Menu.Pick(Mode.free);
            var ride = _app.Menu.el.Q<Button>("ride");
            ride.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = ride; ride.SendEvent(e); }
            Assert.AreEqual(AppState.Ride, _app.State);
            yield return null;
        }

        /// <summary>a frame read, then a pad event `ms` after it for each, then the next frame's four steps: Cross on each</summary>
        IEnumerator FourSteps(float[] into, params (double ms, bool down)[] events)
        {
            Rides.Controls.Read();
            Rides.Controls.Step(1, Rides.Session.Rider);
            double read = InputState.currentTime;
            foreach (var (ms, down) in events)
                InputSystem.QueueStateEvent(_pad, down ? new GamepadState(GamepadButton.South) : new GamepadState(), read + ms / 1000);
            Thread.Sleep(40); // a step is then 10 ms or more of it, and every event is in the past
            yield return null;
            Rides.Controls.Read();
            for (int i = 0; i < 4; i++)
            {
                Rides.Controls.Step((i + 1) / 4.0, Rides.Session.Rider);
                into[i] = Rides.Controls.Now.Jump;
            }
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator AFlickShorterThanAFrameReachesTheStepItFellIn()
        {
            yield return Boot();
            _pad.MakeCurrent();
            var jump = new float[4];
            yield return FourSteps(jump);
            Assert.AreEqual(new float[4], jump);
            yield return FourSteps(jump, (1, true), (3, false));
            Assert.AreEqual(new float[] { 1, 0, 0, 0 }, jump, "down and up again before the frame: one step's press");
            yield return FourSteps(jump, (1, true));
            Assert.AreEqual(new float[] { 1, 1, 1, 1 }, jump, "held from the first");

            // the button held through a menu press reads as up until let go, between frames too
            Rides.Controls.MutePad();
            yield return FourSteps(jump);
            Assert.AreEqual(new float[4], jump, "muted");
            yield return FourSteps(jump, (1, false));
            Assert.AreEqual(new float[4], jump, "let go");
            yield return FourSteps(jump, (1, true), (3, false));
            Assert.AreEqual(1, jump.Sum(), "and live again");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator TheSceneRidesTheSameRunAgain()
        {
            yield return Boot();
            var s = Rides.Session;
            double from = Rides.Replays.Inputs.T;
            var input = new Sim.Input();
            void Ride(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    input.Steer = Mathf.Sin(i * 0.03f) * 0.8;
                    input.Tuck = i % 200 < 60;
                    bool charge = i % 150 > 100;
                    input.JumpReleased |= input.JumpHeld && !charge;
                    input.JumpHeld = charge;
                    Rides.Step(Dt, input);
                }
            }
            var log = Rides.Replays.Inputs;
            Ride(400);
            int parts = log.Parts.Count;
            Rides.OpenReplay();
            Assert.True(Rides.Replaying);
            Rides.ReplayFrame(Dt, default);
            Rides.AfterCamera();
            Rides.CloseReplay();
            Ride(200);
            Assert.AreEqual(parts + 1, log.Parts.Count, "the viewer closed: a part of its own");
            for (int i = 0; i < 30; i++) { Rides.RewindFrame(Dt); Rides.AfterCamera(); }
            Rides.LandRewind();
            Ride(200);
            Assert.AreEqual(Rides.Replays.Recording.t, log.T, "one clock");
            var run = RunRecording.Read(log.Cut(from, log.T).ToText());
            var r = new Rider(s.RiderGround, s.Colliders.Collider)
            {
                Lines = s.Ground.treeLines, Jibs = s.Rider.Jibs, Pipes = s.Rider.Pipes,
            };
            var again = Resim.Run(run, r, Rides.Replays.Recording.samples, x => s.Surround(x.X, x.Y), s.Ground);
            Debug.Log($"the scene's ride again: {again}");
            Assert.Greater(again.Compared, 150);
            Assert.True(again.Same, again.ToString());
        }
    }
}
