using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The gear room's camera in the room: the menu works on the way in, a press in the tour only wakes the menu, Reduce motion
    /// keeps it still, and no path of it runs into anything. Play mode, with packs/synth.
    /// </summary>
    public sealed class GearCameraTests
    {
        /// <summary>m from the eye to the nearest thing: the near plane's corners are 0.07 away at the widest shot</summary>
        const float Clear = 0.08f;
        App _app;
        Keyboard _keys;
        InputSettings.BackgroundBehavior _background;
        InputSettings.EditorInputBehaviorInPlayMode _editorInput;

        [SetUp]
        public void Profile()
        {
            App.TestProfile = true;
            _background = InputSystem.settings.backgroundBehavior;
            _editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _keys = InputSystem.AddDevice<Keyboard>();
        }

        [TearDown]
        public void NoProfile()
        {
            App.TestProfile = false;
            RunOptions.Current = null;
            InputSystem.RemoveDevice(_keys);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
        }

        VisualElement Ui => _app.GetComponent<UIDocument>().rootVisualElement;
        VisualElement Room => Ui.Children().Single(e => e.name == "gear");
        static Transform Eye => Camera.allCameras.Single().transform;
        string Outfit => GearRows.Value(_app.Settings, "outfit.preset");
        float PanelShown => Room.Q(className: "panel").resolvedStyle.opacity;

        IEnumerator Boot()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
            SceneManager.LoadScene("Main");
            yield return null;
            _app = Object.FindAnyObjectByType<App>();
            yield return Until(() => _app.Menu != null && _app.Menu.ready, 540);
        }

        /// <summary>until the room is seen: its first frames are still dark</summary>
        IEnumerator Enter(string scene)
        {
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-gearScene", scene });
            NavScreen.Press(_app.Menu.el.Q<Button>("gear-link"));
            yield return Until(() => Eye.name == "Gear room camera" && Room.Q(className: "black").style.opacity.value < 1, 60);
        }

        IEnumerator Leave()
        {
            NavScreen.Press(Ui.Q<Button>("gear-done"));
            yield return Until(() => Room.style.display == DisplayStyle.None, 30);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float from = Time.realtimeSinceStartup; Time.realtimeSinceStartup - from < seconds;) yield return null;
        }

        static IEnumerator Until(System.Func<bool> done, float seconds)
        {
            for (float from = Time.realtimeSinceStartup; !done();)
            {
                Assert.Less(Time.realtimeSinceStartup - from, seconds);
                yield return null;
            }
        }

        IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(_keys, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_keys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheMenuWorksOnTheWayInAndAPressInTheTourOnlyWakesIt()
        {
            yield return Boot();
            yield return Enter("computer");
            var from = Eye.position;
            string worn = Outfit;
            yield return Press(Key.RightArrow);
            Assert.AreNotEqual(worn, Outfit, "a press works while the room is still fading in");
            Assert.Greater(PanelShown, 0.99f);
            yield return Wait(1);
            var stop = Eye.position;
            Assert.Greater(Vector3.Distance(from, stop), 1.5f, "and the camera goes straight on, from the desk to the stop");
            yield return Wait(1);
            Assert.Less(Vector3.Distance(Eye.position, stop), 0.05f, "where it stays");

            yield return Until(() => PanelShown < 0.01f, GearDirector.Idle + 5);
            yield return Wait(2);
            Assert.Greater(Vector3.Distance(Eye.position, stop), 0.5f, "on the tour");
            worn = Outfit;
            yield return Press(Key.RightArrow);
            Assert.AreEqual(worn, Outfit, "the first press only wakes the menu");
            Assert.Greater(PanelShown, 0.99f, "which is back at once");
            Assert.Less(Vector3.Distance(Eye.position, stop), 0.05f, "and so is the stop");
            yield return Press(Key.RightArrow);
            Assert.AreNotEqual(worn, Outfit, "the second changes your gear");
            yield return Leave();
            Assert.True(UnityEngine.Cursor.visible);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ReduceMotionCutsAndKeepsStill()
        {
            yield return Boot();
            _app.Settings["reduceMotion"] = true;
            yield return Enter("cheers");
            var (eye, turn) = (Eye.position, Eye.rotation);
            yield return Wait(GearDirector.Idle + 2);
            Assert.AreEqual((eye, turn), (Eye.position, Eye.rotation), "no way in, no drift, no tour");
            Assert.Greater(PanelShown, 0.99f);
            NavScreen.Press(Room.Q<Button>("tab-Board"));
            yield return null;
            yield return null;
            var there = Eye.position;
            Assert.Greater(Vector3.Distance(eye, there), 0.3f, "a cut to the next stop");
            yield return null;
            Assert.AreEqual(there, Eye.position);
            yield return Leave();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator NothingIsInTheWayOfAnyMove()
        {
            yield return Boot();
            foreach (string word in new[] { "cheers", "computer", "game", "wax", "bolts" })
            {
                yield return Enter(word);
                var scene = LocalScenes.Named(word).Value;
                var room = new GearClearance(Eye.parent);
                foreach (var (path, views) in GearCameraPaths.All(scene))
                {
                    var near = room.Nearest(views);
                    Assert.That(near.M, Is.GreaterThan(Clear), $"{scene}, {path}: {near.Of}");
                }
                yield return Leave();
                yield return null;
            }
        }
    }
}
