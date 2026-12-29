using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The menu's still and the shot's conditions (TS FEAT-177): the still under the menu until it goes live, then a
    /// 0.6 s fade; the kept still read only under its own key and written through the shipped save; and Main.unity's menu
    /// drawing its shot's conditions until RIDE or a condition pick. Play mode; the last needs packs/vail and the GPU.
    /// </summary>
    public sealed class MenuStillTests
    {
        GameObject _go;
        VisualElement _root;
        string _dir;

        [SetUp]
        public void Make()
        {
            _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "sba-menu-still-" + Guid.NewGuid().ToString("N"))).FullName;
        }

        [TearDown]
        public void Drop()
        {
            if (_go != null) Object.Destroy(_go);
            App.TestProfile = false;
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }

        IEnumerator Panel()
        {
            _go = new GameObject("Menu still test");
            var doc = _go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            _root = doc.rootVisualElement;
            _root.style.width = 1280; _root.style.height = 720;
        }

        static MainMenu Menu() => new MainMenu(new MenuInfo { place = "Test", region = "", facts = "", resortName = "R", resortMeta = "", start = "", built = 1 });

        /// <summary>a small JPEG on disk, as a pack ships one</summary>
        string Jpeg(string name)
        {
            var tex = new Texture2D(8, 4, TextureFormat.RGB24, false);
            string path = Path.Combine(_dir, name);
            File.WriteAllBytes(path, tex.EncodeToJPG());
            Object.Destroy(tex);
            return path;
        }

        [UnityTest]
        public IEnumerator TheStillShowsUntilTheMenuGoesLiveThenFades()
        {
            yield return Panel();
            var menu = Menu();
            var tex = MenuStillKeep.Load(Jpeg("bowl.jpg"));
            Assert.NotNull(tex);
            menu.SetStill(tex);
            _root.Add(menu.el);
            yield return null;
            Assert.AreSame(menu.el[0], menu.still, "behind the shades and the text");
            Assert.AreEqual(1f, menu.still.resolvedStyle.opacity);
            Assert.AreEqual(Visibility.Visible, menu.still.resolvedStyle.visibility);
            menu.el.style.visibility = Visibility.Hidden; // the settings open over the menu
            yield return null;
            Assert.AreEqual(Visibility.Visible, menu.still.resolvedStyle.visibility, "the still stays under the settings, as TS's");
            menu.el.style.visibility = Visibility.Visible;
            menu.SetReady();
            yield return null;
            yield return null;
            Assert.Greater(menu.still.resolvedStyle.opacity, 0.2f, "fading, not cut");
            for (float s = Time.realtimeSinceStartup; Time.realtimeSinceStartup - s < 0.8f;) yield return null;
            Assert.AreEqual(0f, menu.still.resolvedStyle.opacity, 1e-3f, "gone once live");

            menu.Dispose();
            yield return null;
            Assert.True(tex == null, "the menu frees its still");
        }

        [UnityTest]
        public IEnumerator UnderReduceMotionTheStillGoesAtOnce()
        {
            yield return Panel();
            _root.AddToClassList("reduce-motion");
            var menu = Menu();
            menu.SetStill(MenuStillKeep.Load(Jpeg("bowl.jpg")));
            _root.Add(menu.el);
            yield return null;
            menu.SetReady();
            yield return null;
            yield return null;
            Assert.AreEqual(0f, menu.still.resolvedStyle.opacity, 1e-3f);
            menu.Dispose();
        }

        [Test]
        public void AFileThatIsNotAPictureGivesNoStill()
        {
            string junk = Path.Combine(_dir, "junk.jpg");
            File.WriteAllBytes(junk, new byte[] { 1, 2, 3, 4 });
            Assert.IsNull(MenuStillKeep.Load(junk), "TS removes the img on error: the dark background");
            Assert.IsNull(MenuStillKeep.Load(Path.Combine(_dir, "missing.jpg")));
            Assert.IsNull(MenuStillKeep.Load(null));
            var menu = Menu();
            menu.SetStill(null);
            Assert.IsNull(menu.still);
        }

        static readonly AttractShot Shot = new AttractShot { id = "bowl", conditions = ShotConditions.Default };

        [Test]
        public void TheKeptStillReadsOnlyUnderItsOwnKey()
        {
            var keep = new MenuStillKeep(_dir, "1.0-abc", "vail", "b1", Shot);
            Assert.IsNull(keep.Kept("medium"), "nothing kept yet");
            keep.Write(new byte[8 * 4 * 4], GraphicsFormat.R8G8B8A8_SRGB, 8, 4, keep.Key("medium"));
            Assert.AreEqual(Path.Combine(_dir, "menu-still", "vail", "bowl.jpg"), keep.Kept("medium"));
            Assert.NotNull(MenuStillKeep.Load(keep.Kept("medium")), "a JPEG the menu reads");
            Assert.IsNull(keep.Kept("high"), "another Quality preset");
            Assert.IsNull(new MenuStillKeep(_dir, "1.1-abd", "vail", "b1", Shot).Kept("medium"), "another game build");
            Assert.IsNull(new MenuStillKeep(_dir, "1.0-abc", "vail", "b2", Shot).Kept("medium"), "another pack build");
            var storm = new AttractShot { id = "bowl", conditions = new ShotConditions(Cover.Storm, null, 2, "none", Sim.SnowDay.mid, false, 0) };
            Assert.IsNull(new MenuStillKeep(_dir, "1.0-abc", "vail", "b1", storm).Kept("medium"), "other conditions");
            Assert.IsNull(new MenuStillKeep(_dir, "1.0-abc", "vail", "b1", new AttractShot { id = "ridge", conditions = ShotConditions.Default }).Kept("medium"),
                "another shot");
            File.Delete(keep.Jpg + ".key");
            Assert.IsNull(keep.Kept("medium"), "no key, no still");
            Assert.IsNull(MenuStillKeep.ForThisBuild(_dir, "vail", "b1", Shot), "the Editor keeps none (no build id, as TS's dev server)");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheSaveKeepsWhatTheCameraDraws()
        {
            var cam = new GameObject("Still camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.8f, 0.2f, 0.1f);
            // a menu over the camera, as the app lays it: the still is the view without it
            var green = new Color32(0, 255, 0, 255);
            _go = new GameObject("Menu still test");
            var doc = _go.AddComponent<UIDocument>();
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            var ui = SrgbPanel.Attach(_go, settings, cam);
            doc.panelSettings = settings;
            doc.rootVisualElement.Add(UiMarks.Box(green));
            for (int i = 0; i < 5; i++) yield return null; // the panel lays it out and draws it
            Assert.Greater(UiMarks.Count(UiMarks.Pixels(ui.Target), green), 100, "the menu is on the screen");
            var keep = new MenuStillKeep(_dir, "1.0-abc", "vail", "b1", Shot);
            keep.Save(cam, "medium");
            for (float s = Time.realtimeSinceStartup; keep.Kept("medium") == null;)
            {
                Assert.Less(Time.realtimeSinceStartup - s, 30, "the readback and the write finish");
                yield return null;
            }
            var tex = new Texture2D(2, 2); // the menu's own load leaves no pixels to read
            Assert.True(tex.LoadImage(File.ReadAllBytes(keep.Kept("medium"))));
            Object.Destroy(cam.gameObject);
            Assert.AreEqual((Screen.width, Screen.height), (tex.width, tex.height), "the window's size");
            Assert.AreEqual(0, UiMarks.Count(tex.GetPixels32(), green), "no menu in the still");
            Object.Destroy(tex);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheMenuDrawsItsShotsConditionsUntilRideOrAPick()
        {
            App.TestProfile = true;
            SceneManager.LoadScene("Main");
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            for (float t0 = Time.realtimeSinceStartup; app.Menu == null || !app.Menu.ready;)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 540, "the menu goes live");
                yield return null;
            }
            // Vail's back-bowls shot: a bluebird late morning in February (StreamingAssets/attract/vail/shots.json)
            var scene = app.Scene;
            var held = scene.HeldConditions;
            Assert.NotNull(held, "the menu holds its shot's conditions");
            Assert.AreEqual((Cover.Off, (double?)11), (held.Clouds, held.Hour));
            Assert.AreEqual((Cover.Off, SkyClock.Mode.Hour, 11.0), (scene.Sky.Cover, scene.Sky.Clock.Setting, scene.Sky.Clock.SettingHour),
                "drawn, whatever the settings say (TS defaults: scattered, the pack's sun)");
            Assert.Less(scene.Sky.CloudTime, 30, "the clouds start where the still has them");

            // RIDE hands the player's back, and the way back to the menu holds the shot again
            Submit(app.Menu.el.Q<Button>("ride"));
            yield return null;
            Assert.IsNull(scene.HeldConditions, "riding: the player's conditions");
            Assert.AreEqual(Cover.Scattered, scene.Sky.Cover);
            scene.Sky.CloudTime = 500;
            app.BackToMenu();
            yield return null;
            Assert.NotNull(scene.HeldConditions, "back on the menu: the shot's again");
            Assert.AreEqual(Cover.Off, scene.Sky.Cover);
            Assert.Less(scene.Sky.CloudTime, 5, "the clouds from the shot's start again");

            // a Weather pick in the menu's settings shows the player's, and nothing is saved
            app.Settings["clouds"] = "storm";
            app.SettingChanged("clouds");
            Assert.IsNull(scene.HeldConditions, "a condition picked: the hold ends");
            Assert.AreEqual((Cover.Storm, SkyClock.Mode.Pack), (scene.Sky.Cover, scene.Sky.Clock.Setting), "the player's weather and sun");
        }

        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }
    }
}
