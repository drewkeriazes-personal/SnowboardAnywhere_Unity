using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Pack;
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
            var formats = PackFormats.Load(Application.streamingAssetsPath);
            var lib = new PackLibrary(dir, new string[0], new HttpClient(), formats, "http://127.0.0.1:9/catalog.json");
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

        /// <summary>the list as it reads: headings in caps, each row's slug with a * when starred (TS favoritescheck list())</summary>
        static string List(ResortPicker picker) => string.Join(" ", picker.el.Q("courses").Query(className: "tier").ToList()
            .Concat(picker.el.Q("courses").Query(className: "rrow").ToList())
            .OrderBy(e => e.parent.IndexOf(e))
            .Select(e => e.ClassListContains("tier") ? ((Label)e).text
                : (string)e.Q<Button>(className: "course").userData + (e.Q<Button>("star")?.ClassListContains("on") == true ? "*" : "")));

        /// <summary>the focused item: a row by its slug, a star as star:slug</summary>
        static string Focused() =>
            MenuNav.top?.focused is Button b ? (b.name == "star" ? "star:" : "") + b.userData : MenuNav.top?.focused?.name;

        /// <summary>TS favoritescheck: right from a row to its star, Enter stars it, it lists first with the focus on its star</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TheStarListsAResortFirstAndKeepsTheFocus()
        {
            var formats = PackFormats.Load(Application.streamingAssetsPath);
            var lib = new PackLibrary(dir, new string[0], new HttpClient(), formats, "http://127.0.0.1:9/catalog.json");
            var store = new MemorySaveStore();
            var picker = new ResortPicker(lib, store, "aaa", _ => { });
            root.Add(picker.el);
            var opened = picker.Open();
            for (int i = 0; i < 600 && !opened.IsCompleted; i++) yield return null; // the catalog: offline at once
            MenuNav.Frame(0.016f); // nothing held: directions count from now
            yield return null;

            Assert.AreEqual("aaa bbb", List(picker), "no favorites: no headings");
            Assert.AreEqual(2, picker.el.Query<Button>("star").ToList().Count, "every built row has a star");
            Assert.AreEqual("aaa", Focused());
            yield return Tap(kb.downArrowKey);
            yield return Tap(kb.rightArrowKey);
            Assert.AreEqual("star:bbb", Focused(), "right from a row goes to its star");
            yield return Tap(kb.enterKey);
            Assert.AreEqual("FAVORITES bbb* ALL RESORTS aaa", List(picker), "Enter on the star: the resort lists first, under Favorites");
            Assert.AreEqual("star:bbb", Focused(), "the focus follows the star to the top");
            CollectionAssert.AreEqual(new[] { "bbb" }, ResortRows.Favorites(store), "the favorite is stored");
            yield return Tap(kb.leftArrowKey);
            Assert.AreEqual("bbb", Focused(), "left from the star goes back to its row");
            yield return Tap(kb.downArrowKey);
            Assert.AreEqual("aaa", Focused(), "down goes to the next row, past the heading");
            yield return Tap(kb.upArrowKey);
            Assert.AreEqual("bbb", Focused(), "up goes back to the favorite");

            yield return Tap(kb.rightArrowKey);
            yield return Tap(kb.enterKey);
            Assert.AreEqual("aaa bbb", List(picker), "unstarred: the list as before, no headings");
            Assert.IsEmpty(ResortRows.Favorites(store), "nothing stored");
            picker.Close();
        }

        /// <summary>a catalog with aaa's version 2</summary>
        sealed class FakeCatalog : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
                Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"formatVersion\":1,\"resorts\":[{\"slug\":\"aaa\",\"name\":\"AAA\",\"pack\":" +
                        "{\"version\":2,\"formatVersion\":1,\"bytes\":305000000,\"url\":\"https://example.test/aaa.zip\"}}]}"),
                });
        }

        /// <summary>the resort being ridden: Enter on its row stays, and its update is a button of its own one press down</summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TheCurrentResortsUpdateIsItsOwnButton()
        {
            File.WriteAllText(Path.Combine(dir, "aaa", PackInstall.MARKER), "{\"version\":1,\"sha256\":\"old\"}");
            var formats = PackFormats.Load(Application.streamingAssetsPath);
            var lib = new PackLibrary(dir, new string[0], new HttpClient(new FakeCatalog()), formats, "http://127.0.0.1:9/catalog.json");
            int updates = 0;
            string went = null;
            var picker = new ResortPicker(lib, new MemorySaveStore(), "aaa", s => went = s, update: () => updates++);
            root.Add(picker.el);
            var opened = picker.Open();
            for (int i = 0; i < 600 && !opened.IsCompleted; i++) yield return null;
            MenuNav.Frame(0.016f); // nothing held: directions count from now
            yield return null;

            Assert.AreEqual("aaa", Focused(), "the picker opens on the resort you are on");
            var button = picker.el.Q<Button>("update");
            Assert.AreEqual("Update to v2 (305 MB)", button.Q<Label>().text);
            yield return Tap(kb.downArrowKey);
            Assert.AreSame(button, MenuNav.top.focused, "down from the row goes to its update");
            yield return Tap(kb.enterKey);
            Assert.AreEqual(1, updates, "Enter on it updates");
            Assert.True(picker.open, "and the panel stays, to show the download");
            yield return Tap(kb.upArrowKey);
            yield return Tap(kb.enterKey);
            Assert.False(picker.open, "Enter on the row stays on the resort");
            Assert.AreEqual(1, updates, "with no update");
            Assert.IsNull(went, "and no reload");
        }

        /// <summary>a signed-in maintainer, whose token never changes</summary>
        sealed class Maintainer : IAccount
        {
            public AccountState State { get; } =
                AccountState.SignedIn(new Player { Uid = "u1", DisplayName = "M", Role = Role.Maintainer, Providers = new string[0] });
#pragma warning disable CS0067 // the account never changes in this test
            public event System.Action<AccountState> Changed;
#pragma warning restore CS0067
            public Task<string> IdToken() => Task.FromResult("tok");
        }

        /// <summary>the Build it service: one queued build of aaa, one ski area to find, and every Build it accepted</summary>
        sealed class FakeService : HttpMessageHandler
        {
            public readonly List<string> asked = new List<string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                string route = request.RequestUri.AbsolutePath;
                asked.Add($"{request.Method} {route}");
                string json = route.EndsWith("/builds")
                    ? "{\"builds\":[{\"slug\":\"aaa\",\"runId\":5,\"url\":\"https://github.com/x/actions/runs/5\",\"state\":\"queued\"," +
                      "\"at\":\"2026-12-10T10:00:00Z\"}],\"checkedAt\":\"2026-12-10T10:00:05.000Z\"}"
                    : route.EndsWith("/search")
                    ? "{\"query\":\"brandy\",\"matches\":[{\"slug\":\"brandywine\",\"name\":\"Brandywine Ski Resort\"," +
                      "\"osm_id\":\"way/1\"," +
                      "\"region\":\"Ohio\",\"country\":\"US\",\"runs\":9,\"lifts\":5}],\"skipped\":2}"
                    : "{\"slug\":\"brandywine\"}";
                var status = route.EndsWith("/build") ? System.Net.HttpStatusCode.Accepted : System.Net.HttpStatusCode.OK;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8,
                    "application/json") });
            }
        }

        Button RowOf(ResortPicker picker, string slug) =>
            picker.el.Query<Button>(className: "course").Where(b => (string)b.userData == slug).First();

        [UnityTest, Timeout(120000)]
        public IEnumerator AMaintainerFindsAResortAndBuildsIt()
        {
            var formats = PackFormats.Load(Application.streamingAssetsPath);
            var lib = new PackLibrary(dir, new string[0], new HttpClient(), formats, "http://127.0.0.1:9/catalog.json");
            var account = new Maintainer();
            var service = new FakeService();
            var client = new BuildItClient(new HttpClient(service));
            // the watch's timers never fire here: the picker asks it to refresh when it opens
            var watch = new BuildWatch(account, client, null, (wait, then) => () => { });
            watch.Start();
            var picker = new ResortPicker(lib, new MemorySaveStore(), "aaa", _ => { }, builds: new ResortBuilds(account, client, watch));
            root.Add(picker.el);
            _ = picker.Open();
            for (int i = 0; i < 600 && RowOf(picker, "aaa")?.Q<Label>(className: "cb") == null; i++) yield return null;

            var aaa = RowOf(picker, "aaa");
            Assert.AreEqual("Queued", aaa.Q<Label>(className: "cb")?.text, "a resort being rebuilt says how its build is going");
            Assert.True(aaa.ClassListContains("build-open"));
            Assert.AreEqual("The run on GitHub", picker.el.Q<Button>("build-link")?.text, "with the run linked under the row");

            picker.el.Q<TextField>("find").value = "brandy";
            Assert.IsNull(RowOf(picker, "brandywine"), "the search waits for a pause in the typing");
            for (int i = 0; i < 600 && RowOf(picker, "brandywine") == null; i++) yield return null;
            var found = RowOf(picker, "brandywine");
            Assert.NotNull(found, "the search lists the ski area");
            Assert.AreEqual("Build it", found.Q<Label>(className: "cb").text);
            Assert.AreEqual("Ohio, US, 9 runs, 5 lifts", found.Q<Label>(className: "cl").text);
            Assert.IsNull(found.parent.Q<Button>("star"), "a resort to build has no star");
            StringAssert.StartsWith("2 more ski areas found", picker.el.Q<Label>(className: "skipped-note")?.text);

            NavScreen.Press(found);
            for (int i = 0; i < 600 && RowOf(picker,
                "brandywine")?.Q<Label>(className: "cb").text != "Build started"; i++) yield return null;
            Assert.AreEqual("Build started", RowOf(picker, "brandywine").Q<Label>(className: "cb").text);
            Assert.False(RowOf(picker, "brandywine").enabledSelf, "a build that started cannot be started again");
            Assert.AreEqual(1, service.asked.FindAll(a => a == "POST /api/resorts/build").Count);

            picker.Close();
            _ = picker.Open();
            Assert.AreEqual("", picker.el.Q<TextField>("find").value, "it reopens with an empty field");
            Assert.AreEqual("Build started", RowOf(picker, "brandywine")?.Q<Label>(className: "cb").text,
                "and the build it started still listed");
            picker.Close();
            watch.Stop();
        }
    }
}
