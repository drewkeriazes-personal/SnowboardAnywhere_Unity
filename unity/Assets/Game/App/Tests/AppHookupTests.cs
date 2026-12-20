using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The lines of <see cref="App.Start"/> that join tested parts: <c>-pack</c> picks the resort (an unknown one opens the
    /// first-run screen, as TS does with a <c>?pack=</c> that is not there, and the picker's choice beats it), and a build
    /// the watch sees published reaches the release toasts. Play mode; the packs tests need synth and vail (SBA_PACKS).
    /// </summary>
    public sealed class AppHookupTests
    {
        const string Catalog = "https://example.test/catalog.json", BuildIt = "http://buildit.test";
        readonly Dictionary<string, string> _env = new Dictionary<string, string>();

        [SetUp]
        public void SetUp()
        {
            App.TestProfile = true;
            App.NextPack = null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var kv in _env) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            _env.Clear();
            App.Http = new HttpClient();
            App.NextPack = null;
            App.TestAccount = null;
            App.TestProfile = false;
            RunOptions.Current = null;
        }

        void Env(string key, string value)
        {
            if (!_env.ContainsKey(key)) _env[key] = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }

        /// <summary>synth to ask for, and vail installed as the default it would open otherwise</summary>
        static void NeedPacks()
        {
            foreach (var slug in new[] { "synth", "vail" })
                if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), slug, "meta.json")))
                    Assert.Ignore($"no {slug} pack (set SBA_PACKS)");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ThePackOptionOpensThatResort()
        {
            NeedPacks();
            Fake();
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
            App app = null;
            yield return Boot(a => app = a);
            yield return Until(() => app.Menu != null && app.Menu.ready, "the menu goes live");
            Assert.AreEqual("synth", app.PackSlug, "-pack synth, not the default vail");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator AnUnknownPackOpensTheFirstRunScreen()
        {
            NeedPacks();
            Fake();
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "nowhere" });
            App app = null;
            yield return Boot(a => app = a);
            AssertNotFound(app, "nowhere");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ThePickersChoiceBeatsThePackOption()
        {
            NeedPacks();
            Fake();
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
            // the scene reloading into the picker's choice reads -pack again: the choice has to win
            App.NextPack = "nowhere";
            App app = null;
            yield return Boot(a => app = a);
            AssertNotFound(app, "nowhere");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator APublishedBuildReachesTheToasts()
        {
            NeedPacks();
            // first seen already published, within the hour: ReleaseToasts says so at once, no poll to wait for
            var service = Fake("{\"builds\":[{\"slug\":\"synth\",\"runId\":7,\"url\":\"https://github.com/x/runs/7\"," +
                $"\"state\":\"published\",\"at\":\"{DateTime.UtcNow.AddMinutes(-20):o}\",\"doneAt\":\"{DateTime.UtcNow:o}\"," +
                "\"prUrl\":\"https://github.com/x/pull/7\"}]}");
            Env("SBA_BUILDIT_URL", BuildIt);
            App.TestAccount = new Maintainer();
            RunOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
            App app = null;
            yield return Boot(a => app = a);
            yield return Until(() => app.Menu != null && app.Menu.ready, "the menu goes live");
            var toasts = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(d => d.rootVisualElement?.Q("release-toasts")).First(t => t != null);
            // the music offer may share the stack (no music bundle in a test's user folder)
            VisualElement Published() => toasts.Query(className: "rt").Where(t => t.Q<Label>(className: "rt-title").text == "A new Synth is published").First();
            yield return Until(() => Published() != null, "the published build's toast", 60);
            Assert.Greater(service.BuildsAsked, 0, "App's watch asked the Build it service");
            Assert.AreEqual("DOWNLOAD AND RIDE", Published().Q<Button>(className: "rt-go").text);
        }

        /// <summary>the catalog and the Build it service on a fake: offline, but for the builds answer when one is given</summary>
        FakeService Fake(string builds = null)
        {
            var service = new FakeService(builds);
            Env("SBA_CATALOG", Catalog);
            App.Http = new HttpClient(service);
            return service;
        }

        static void AssertNotFound(App app, string slug)
        {
            Assert.AreEqual(AppState.FirstRun, app.State);
            Assert.AreEqual("RESORT NOT FOUND", app.FirstRun.el.Q<Label>(className: "h1").text);
            StringAssert.Contains($"{slug} is not on this PC", app.FirstRun.el.Q<Label>(className: "facts").text);
        }

        static IEnumerator Boot(Action<App> got)
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            got(app);
        }

        static IEnumerator Until(Func<bool> ok, string what, float seconds = 540)
        {
            for (float t0 = Time.realtimeSinceStartup; !ok();)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, seconds, what);
                yield return null;
            }
        }

        /// <summary>a signed-in maintainer, so the build watch asks</summary>
        internal sealed class Maintainer : IAccount
        {
            public AccountState State { get; } = AccountState.SignedIn(new Player
            {
                Uid = "u", DisplayName = "Maintainer", Role = Role.Maintainer, Providers = new string[0],
            });
            public event Action<AccountState> Changed { add { } remove { } }
            public Task<string> IdToken() => Task.FromResult("tok");
        }

        /// <summary>the Build it service's builds route answers <c>builds</c> (when given); anything else 503</summary>
        sealed class FakeService : HttpMessageHandler
        {
            readonly string _builds;
            int _asked;
            public int BuildsAsked => _asked;

            public FakeService(string builds) => _builds = builds;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
            {
                // a real answer comes back on a later frame, after App.Start has joined the watch to the toasts
                await Task.Yield();
                bool builds = req.RequestUri.ToString() == BuildIt + "/api/resorts/builds" && _builds != null;
                if (builds) Interlocked.Increment(ref _asked);
                return builds
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_builds, Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") };
            }
        }
    }
}
