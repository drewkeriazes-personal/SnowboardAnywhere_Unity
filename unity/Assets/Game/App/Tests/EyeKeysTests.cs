using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The eye camera's keys through the app's own loop, on a virtual keyboard: -cam eye holds the menu's camera, W walks
    /// it along the heading, P saves the shot into the player's shots folder, and with -debug Shift+P opens the menu shot
    /// form, which holds the keys until Esc closes it. The walk's numbers and the files are dotnet's (EngineFree.Tests
    /// EyeWalkTests, EyeShotFilesTests, MenuShotFilesTests). Play mode, with packs/synth (SBA_PACKS or packs/ beside the checkout).
    /// </summary>
    public sealed class EyeKeysTests
    {
        App _app;
        Keyboard _kb;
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
            _kb = InputSystem.AddDevice<Keyboard>("EyeKeysKeyboard");
        }

        [TearDown]
        public void NoDevices()
        {
            InputSystem.RemoveDevice(_kb);
            InputSystem.settings.backgroundBehavior = _background;
            InputSystem.settings.editorInputBehaviorInPlayMode = _editorInput;
            App.TestProfile = false;
            RunOptions.Current = null;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
        }

        void Keys(params Key[] keys)
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
        }

        IEnumerator Tap(params Key[] keys)
        {
            Keys(keys);
            yield return null;
            Keys();
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheKeysWalkTheHeldEyeAndPSavesTheShot()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json")))
                Assert.Ignore("no synth pack (set SBA_PACKS)");
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth", "-cam", "eye", "-h", "0", "-pitch", "-5", "-debug" });
            SceneManager.LoadScene("Main");
            yield return null;
            _app = UnityEngine.Object.FindAnyObjectByType<App>();
            for (float t0 = Time.realtimeSinceStartup; _app.Menu == null || !_app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            yield return null;
            var cam = Camera.main;
            var (x0, y0, _) = WorldFrame.ToPack(cam.transform.position);

            Keys(Key.W);
            for (int i = 0; i < 30; i++) yield return null;
            Keys();
            yield return null;
            var (x1, y1, _) = WorldFrame.ToPack(cam.transform.position);
            Assert.Greater(y1 - y0, 0.1, "W walks the eye north, its heading");
            Assert.AreEqual(x0, x1, 0.01, "and not across");

            var marks = new UiMarks(_app);
            for (int i = 0; i < 3; i++) yield return null; // the panel lays them out and draws them
            marks.AssertOnScreen("before P");
            yield return Tap(Key.P);
            var toast = _app.Hud.el.Q<Label>("toast");
            for (int i = 0; i < 30 && !toast.text.Contains("Saved the shot to "); i++) yield return null;
            StringAssert.Contains("Saved the shot to ", toast.text, "P saves the shot");
            string file = toast.text.Substring(toast.text.IndexOf("Saved the shot to ", StringComparison.Ordinal) + 18)
                .Replace("</noparse>", "");
            Assert.True(File.Exists(file), file);
            StringAssert.StartsWith("synth_", Path.GetFileName(file));
            UiMarks.AssertNotIn(file);
            yield return null;
            marks.AssertOnScreen("after P");
            marks.Remove();
            File.Delete(file);

            var form = _app.Menu.el.panel.visualTree.Q("menu-shot-form");
            yield return Tap(Key.LeftShift, Key.P);
            Assert.AreEqual(DisplayStyle.Flex, form.resolvedStyle.display, "-debug Shift+P opens the menu shot form");
            var (x2, y2, _) = WorldFrame.ToPack(cam.transform.position);
            Keys(Key.W);
            for (int i = 0; i < 10; i++) yield return null;
            Keys();
            var (x3, y3, _) = WorldFrame.ToPack(cam.transform.position);
            Assert.AreEqual(y2, y3, 0.001, "the form holds the eye's keys");
            yield return Tap(Key.Escape);
            yield return null;
            Assert.AreEqual(DisplayStyle.None, form.resolvedStyle.display, "Esc closes it");
            Assert.False(_app.Menu.shown, "the held eye stays, the menu away");
        }
    }
}
