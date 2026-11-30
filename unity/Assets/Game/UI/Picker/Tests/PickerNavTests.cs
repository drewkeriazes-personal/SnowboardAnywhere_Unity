using System.Collections;
using System.IO;
using System.Net.Http;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Picker.Tests
{
    /// <summary>
    /// FEAT-457 (U-74): Change resort's picker over the main menu keeps the menu keys (Input System test fixture, a virtual
    /// keyboard, two packs built in a temp folder, no catalog). While it is open the arrows move through its rows, Enter
    /// picks the focused row and never presses RIDE behind it, and Esc closes only the picker.
    /// </summary>
    public sealed class PickerNavTests : InputTestFixture
    {
        Keyboard kb;
        GameObject go;
        VisualElement root;
        string dir;

        public override void Setup()
        {
            base.Setup();
            kb = InputSystem.AddDevice<Keyboard>();
            kb.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            // alone in a fresh scene: a game left running by another test (Main.unity's App) would drive the menus too.
            // The test runner's own InitTestScene stays: unloading it hangs a run where no earlier test replaced it.
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Picker nav test " + System.Guid.NewGuid().ToString("N"));
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene")) yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Picker test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 800;
            dir = Path.Combine(Path.GetTempPath(), "sba-picker-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            foreach (var slug in new[] { "aaa", "bbb" })
            {
                Directory.CreateDirectory(Path.Combine(dir, slug));
                File.WriteAllText(Path.Combine(dir, slug, "meta.json"), $"{{\"slug\":\"{slug}\",\"name\":\"{slug.ToUpperInvariant()}\",\"formatVersion\":1,\"build\":\"20261117T212451Z\"}}");
            }
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.typing = null;
            Object.Destroy(go);
            try { Directory.Delete(dir, true); } catch (IOException) { }
            yield return null;
        }

        /// <summary>one press and release of a key (a [UnityTest]'s input lands on the next frame), the menus run on each</summary>
        IEnumerator Tap(ButtonControl k)
        {
            Press(k);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(k);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator PickerTakesTheKeysFromTheMenu()
        {
            var menu = new MainMenu(new MenuInfo { place = "Test", region = "", facts = "", resortName = "AAA", resortMeta = "", start = "", built = 2 });
            int rides = 0;
            menu.Ride += _ => rides++;
            string went = null;
            // no catalog: a closed local port answers at once, and the picker lists the packs on disk
            var lib = new PackLibrary(dir, new string[0], new HttpClient(), "http://127.0.0.1:9/catalog.json");
            var picker = new ResortPicker(lib, new MemorySaveStore(), "aaa", s => went = s);
            menu.el.Add(picker.el);
            menu.ChangeResort += picker.Toggle;
            root.Add(menu.el);
            menu.SetReady();
            MenuNav.Push(menu.nav);
            yield return null;
            NavScreen.Press(menu.el.Q<Button>("change"));
            Assert.True(picker.open, "Change resort opens the picker");
            MenuNav.Frame(0.016f); // nothing held: directions count from now
            yield return null;
            yield return null;

            Assert.True(picker.el.Contains(MenuNav.top?.focused), "the focus is in the picker");
            yield return Tap(kb.downArrowKey);
            var focused = MenuNav.top?.focused;
            Assert.True(picker.el.Contains(focused), "down stays in the picker");
            Assert.AreEqual("bbb", focused?.userData as string, "down goes to the next resort");
            yield return Tap(kb.enterKey);
            Assert.AreEqual(0, rides, "Enter in the picker never presses RIDE");
            Assert.AreEqual("bbb", went, "Enter picks the focused resort");

            went = null;
            yield return Tap(kb.escapeKey);
            Assert.False(picker.open, "Esc closes the picker");
            Assert.AreSame(menu.nav, MenuNav.top, "the menu has the keys again");
            Assert.True(menu.shown, "and the menu stays");
            Assert.AreEqual(0, rides);
        }
    }
}
