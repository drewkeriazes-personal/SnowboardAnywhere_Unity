using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// FEAT-487: a fresh install. With an empty user folder (SBA_USER_DIR) and SBA_PACKS on an empty folder (so the packs/
    /// beside the checkout are not read), Main.unity opens the first-run screen, no exceptions. Offline it says so with
    /// Retry; Retry over a fake catalog lists Vail (focused) and a tiny generated pack; picking that downloads it and the
    /// scene reloads into the live menu over it, and the next start opens it again (the lastPack save). A picked resort that
    /// is not on disk opens the screen as "Resort not found". A maintainer's build published while the screen is up
    /// downloads, and its toast rides it. Play mode, no packs or network needed.
    /// </summary>
    public sealed class FirstRunTests
    {
        const string CAT = "https://example.test/catalog.json", ZIP = "https://example.test/tinyhill/v1.zip";
        const string BUILDIT = "http://buildit.test", BUILDS = BUILDIT + "/api/resorts/builds";
        string tmp;
        readonly Dictionary<string, string> env = new Dictionary<string, string>();
        Fake http;

        [SetUp]
        public void SetUp()
        {
            tmp = Path.Combine(Path.GetTempPath(), "sba-firstrun-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(tmp, "dev"));
            foreach (var (k, v) in new[] { ("SBA_USER_DIR", Path.Combine(tmp, "user")), ("SBA_PACKS", Path.Combine(tmp, "dev")), ("SBA_CATALOG", CAT) })
                Env(k, v);
            App.Http = new HttpClient(http = new Fake());
            App.NextPack = null;
            // no account and no Build it service unless a test gives them: the picker lists what any player sees
            App.TestProfile = true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var kv in env) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            App.Http = new HttpClient();
            App.NextPack = null;
            RunOptions.Current = null;
            App.TestAccount = null;
            App.TestProfile = false;
            try { Directory.Delete(tmp, true); } catch (IOException) { }
        }

        void Env(string key, string value)
        {
            if (!env.ContainsKey(key)) env[key] = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EmptyFolderToFirstRunToMenu()
        {
            App app = null;
            yield return Boot(a => app = a);
            Assert.AreEqual(AppState.FirstRun, app.State, "no pack: the first-run screen");
            Assert.Null(app.Menu, "no menu without a resort");
            var fr = app.FirstRun;
            Assert.AreEqual("NO RESORTS YET", fr.el.Q<Label>(className: "h1").text);
            yield return Until(() => fr.retry.resolvedStyle.display == DisplayStyle.Flex, "offline: Retry shows");
            StringAssert.Contains("Could not reach", fr.note.text);

            var zip = TinyPack.Zip();
            http.routes[CAT] = Encoding.UTF8.GetBytes(TinyPack.Catalog(zip));
            http.routes[ZIP] = zip;
            Submit(fr.retry);
            yield return Until(() => fr.note.text.StartsWith("Pick one"), "Retry lists the catalog");
            Assert.AreEqual("vail", app.FirstRun.picker.nav.focused?.userData, "Vail's row has the focus");

            var row = fr.el.Query<Button>(className: "course").Where(b => (string)b.userData == "tinyhill").First();
            Assert.NotNull(row, "the tiny pack is listed to download");
            Submit(row);
            yield return Until(() => ReloadedIntoMenu(app), "the download reloads into the live menu");
            app = Object.FindAnyObjectByType<App>();
            Assert.AreEqual(AppState.Menu, app.State);
            Assert.AreEqual("tinyhill", app.PackSlug);
            Assert.True(File.Exists(Path.Combine(tmp, "user", "packs", "tinyhill", "meta.json")), "installed in the user folder");

            // the next start (no pick) opens the last resort ridden
            App.NextPack = null;
            yield return Boot(a => app = a);
            yield return Until(() => app.Menu != null && app.Menu.ready, "the menu over the last resort");
            Assert.AreEqual("tinyhill", app.PackSlug);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator GetPicksTheResortOnceTheListIsIn()
        {
            RunOptions.Current = GameOptions.Parse(new[] { "-get", "tinyhill" });
            App app = null;
            yield return Boot(a => app = a);
            var fr = app.FirstRun;
            yield return Until(() => fr.retry.resolvedStyle.display == DisplayStyle.Flex, "offline: nothing to get yet");

            var zip = TinyPack.Zip();
            http.routes[CAT] = Encoding.UTF8.GetBytes(TinyPack.Catalog(zip));
            http.routes[ZIP] = zip;
            Submit(fr.retry);
            yield return Until(() => ReloadedIntoMenu(app), "-get downloads it and reloads into the live menu");
            Assert.AreEqual("tinyhill", Object.FindAnyObjectByType<App>().PackSlug);
            Assert.True(File.Exists(Path.Combine(tmp, "user", "packs", "tinyhill", "meta.json")), "installed in the user folder");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator GetOfAResortNotListed()
        {
            RunOptions.Current = GameOptions.Parse(new[] { "-get", "nowhere" });
            http.routes[CAT] = Encoding.UTF8.GetBytes(TinyPack.Catalog(TinyPack.Zip()));
            LogAssert.Expect(LogType.Error, "FirstRun: -get nowhere is not a resort in the list");
            App app = null;
            yield return Boot(a => app = a);
            yield return Until(() => app.FirstRun.note.text.StartsWith("Pick one"), "the list is in");
            Assert.AreEqual(AppState.FirstRun, app.State, "the screen stays");
            Assert.AreEqual("vail", app.FirstRun.picker.nav.focused?.userData, "Vail's row keeps the focus");

            // the list read again: -get was spent on the first one, so no second error
            app.FirstRun.Load();
            yield return Until(() => app.FirstRun.note.text.StartsWith("Pick one"), "the list is in again");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator PickedResortMissing()
        {
            App.NextPack = "nowhere";
            App app = null;
            yield return Boot(a => app = a);
            Assert.AreEqual(AppState.FirstRun, app.State);
            Assert.AreEqual("RESORT NOT FOUND", app.FirstRun.el.Q<Label>(className: "h1").text);
            StringAssert.Contains("nowhere is not on this PC", app.FirstRun.el.Q<Label>(className: "facts").text);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator APublishedBuildDownloadsWithARideToast()
        {
            // a maintainer's build of tinyhill, first seen already published within the hour: the toasts act at once
            var zip = TinyPack.Zip();
            http.routes[CAT] = Encoding.UTF8.GetBytes(TinyPack.Catalog(zip));
            http.routes[ZIP] = zip;
            http.routes[BUILDS] = Encoding.UTF8.GetBytes(
                "{\"builds\":[{\"slug\":\"tinyhill\",\"runId\":7,\"url\":\"https://github.com/x/runs/7\"," +
                $"\"state\":\"published\",\"at\":\"{DateTime.UtcNow.AddMinutes(-20):o}\",\"doneAt\":\"{DateTime.UtcNow:o}\"}}]}}");
            Env("SBA_BUILDIT_URL", BUILDIT);
            App.TestAccount = new AppHookupTests.Maintainer();
            App app = null;
            yield return Boot(a => app = a);
            Assert.AreEqual(AppState.FirstRun, app.State);
            var fr = app.FirstRun;
            var toasts = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(d => d.rootVisualElement?.Q("release-toasts")).First(t => t != null);
            VisualElement Ready() =>
                toasts.Query(className: "rt").Where(t => t.Q<Label>(className: "rt-title").text == "Tiny Hill is ready").First();
            yield return Until(() => Ready() != null, "the published build downloads and says it is ready");
            Assert.True(File.Exists(Path.Combine(tmp, "user", "packs", "tinyhill", "meta.json")), "installed in the user folder");
            // the picker lists it again once installed: no longer a Download row
            Button Row() => fr.el.Query<Button>(className: "course").Where(b => (string)b.userData == "tinyhill").First();
            yield return Until(() => Row() != null && !Row().ClassListContains("get"), "the picker lists the installed pack");

            var ride = Ready().Q<Button>(className: "rt-go");
            Assert.AreEqual("RIDE", ride.text);
            Submit(ride);
            yield return Until(() => ReloadedIntoMenu(app), "Ride reloads into the live menu");
            Assert.AreEqual("tinyhill", Object.FindAnyObjectByType<App>().PackSlug);
        }

        /// <summary>the scene has reloaded: another App than <paramref name="before"/>, its menu live</summary>
        static bool ReloadedIntoMenu(App before) =>
            Object.FindAnyObjectByType<App>() is App a && a != before && a.Menu != null && a.Menu.ready;

        static IEnumerator Boot(Action<App> got)
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            got(app);
        }

        static IEnumerator Until(Func<bool> ok, string what, float seconds = 120)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!ok())
            {
                Assert.Less(Time.realtimeSinceStartup - t0, seconds, what);
                yield return null;
            }
        }

        static void Submit(Button b)
        {
            b.Focus();
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }

        /// <summary>answers the URLs in `routes` (set from the test), 503 for the rest: offline until the catalog is in</summary>
        sealed class Fake : HttpMessageHandler
        {
            public readonly Dictionary<string, byte[]> routes = new Dictionary<string, byte[]>();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
            {
                // a real answer comes back on a later frame, after App has joined the build watch to the toasts
                await Task.Yield();
                byte[] b;
                lock (routes) routes.TryGetValue(req.RequestUri.ToString(), out b);
                return b == null ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) };
            }
        }

        /// <summary>a 2 km pack with one far tile (a 7 degree slope to the south) and a Born Free down it, about 20 KB zipped</summary>
        static class TinyPack
        {
            public static byte[] Zip()
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        // Terrarium: r * 256 + g + b / 256 - 32768; texture row 0 is the south edge
                        double v = 2500 + 4.0 * y + 32768;
                        px[y * n + x] = new Color32((byte)(v / 256), (byte)(v % 256), 0, 255);
                    }
                tex.SetPixels32(px);
                tex.Apply();
                byte[] png = tex.EncodeToPNG();
                Object.DestroyImmediate(tex);
                var ms = new MemoryStream();
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    Entry(z, "meta.json", Encoding.UTF8.GetBytes("{\"version\":1,\"formatVersion\":1,\"slug\":\"tinyhill\",\"name\":\"Tiny Hill\",\"build\":\"20261130T000000Z-test\",\"crs\":\"local\",\"lonlat\":[-106.35,39.6]," + // every real pack has lonlat (the sky reads it, FEAT-478)
                        "\"zRange\":[2400,2800]," +
                        "\"start\":{\"x\":0,\"y\":594,\"heading\":3.141592653589793}," + // the top of its Born Free, facing down it
                        "\"bounds\":{\"minX\":-1024,\"minY\":-1024,\"maxX\":1024,\"maxY\":1024}," +
                        "\"terrain\":{\"far\":{\"res\":32,\"tileSize\":64,\"minX\":-1024,\"minY\":-1024,\"maxX\":1024,\"maxY\":1024,\"tilesX\":1,\"tilesY\":1}}}"));
                    Entry(z, "features.json", Encoding.UTF8.GetBytes("{\"runs\":[{\"name\":\"Born Free\",\"difficulty\":\"easy\",\"points\":[[0,600,2800],[0,-600,2560]]}]}"));
                    Entry(z, "far/0_0.png", png);
                }
                return ms.ToArray();
            }

            static void Entry(ZipArchive z, string name, byte[] b)
            {
                using var s = z.CreateEntry(name).Open();
                s.Write(b, 0, b.Length);
            }

            public static string Catalog(byte[] zip)
            {
                string sha = BitConverter.ToString(SHA256.Create().ComputeHash(zip)).Replace("-", "").ToLowerInvariant();
                string Row(string slug, string name, long bytes, string hash, string url) =>
                    $"{{\"slug\":\"{slug}\",\"name\":\"{name}\",\"status\":\"playable\",\"pack\":{{\"version\":1,\"formatVersion\":1,\"build\":\"20261130T000000Z-test\",\"bytes\":{bytes},\"sha256\":\"{hash}\",\"url\":\"{url}\"}}}}";
                return $"{{\"formatVersion\":1,\"resorts\":[{Row("tinyhill", "Tiny Hill", zip.Length, sha, ZIP)},{Row("vail", "Vail", 270000000, "x", "https://example.test/vail/v1.zip")}],\"test\":[]}}";
            }
        }
    }
}
