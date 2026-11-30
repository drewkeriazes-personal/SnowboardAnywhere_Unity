using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>FEAT-457 (U-74): TS releasecheck's cases for ReleaseToasts over the fake catalog, with no waits</summary>
    public class ToastTests
    {
        sealed class View : IToastView
        {
            public readonly Dictionary<string, ToastModel> shown = new Dictionary<string, ToastModel>();
            public void Put(ToastModel m) => shown[m.id] = m;
            public void Drop(string id) => shown.Remove(id);
        }

        const string CAT = "https://example.test/catalog.json";
        string root;
        FakeHttp http;
        PackLibrary lib;
        View view;
        MemorySaveStore store;
        readonly List<string> rode = new List<string>();
        string current;

        [SetUp]
        public void SetUp()
        {
            root = FakePack.TempDir();
            http = new FakeHttp();
            lib = new PackLibrary(Path.Combine(root, "install"), new[] { Path.Combine(root, "dev") }, new HttpClient(http), CAT);
            view = new View();
            store = new MemorySaveStore();
            current = "vail";
            rode.Clear();
        }

        [TearDown]
        public void TearDown() { try { Directory.Delete(root, true); } catch (IOException) { } }

        ReleaseToasts Toasts() => new ReleaseToasts(lib, view, store, () => current, rode.Add, () => new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), _ => Task.Delay(1));

        void Publish(string slug, int version, byte[] zip)
        {
            http.Text(CAT, FakePack.Catalog(FakePack.Entry(slug, version, zip)));
            http.Bytes($"{FakePack.URL}{slug}/v{version}.zip", zip);
        }

        static BuildDone Published(long run, string slug, string state = "published") => new BuildDone { runId = run, slug = slug, state = state, prevState = "publishing", label = "Published" };

        async Task Until(Func<bool> done)
        {
            for (int i = 0; i < 500 && !done(); i++) await Task.Delay(10);
            Assert.That(done(), "timed out");
        }

        [Test]
        public async Task APublishedResortDownloadsAndSaysReady()
        {
            Publish("breck", 1, FakePack.Zip("breck"));
            var t = Toasts();
            t.Changed(new[] { Published(7, "breck") });
            await Until(() => view.shown.TryGetValue("7", out var m) && m.kind != ToastKind.downloading);
            var r = view.shown["7"];
            Assert.That((r.kind, r.title, r.actionLabel), Is.EqualTo((ToastKind.ready, "Breckenridge is ready", "Ride")));
            r.action();
            Assert.That(rode, Is.EqualTo(new[] { "breck" }));
            // the same run again, and after a restart: not announced again
            view.shown.Clear();
            t.Changed(new[] { Published(7, "breck") });
            Toasts().Changed(new[] { Published(7, "breck") });
            Assert.That(view.shown, Is.Empty);
        }

        [Test]
        public async Task TheResortBeingRiddenAsksFirst()
        {
            Publish("vail", 2, FakePack.Zip("vail"));
            Toasts().Changed(new[] { Published(8, "vail") });
            var u = view.shown["8"];
            Assert.That((u.kind, u.actionLabel), Is.EqualTo((ToastKind.update, "Download and ride")));
            Assert.That(lib.Job("vail"), Is.Null, "not downloaded under the running game");
            u.action();
            await Until(() => rode.Count > 0);
            Assert.That(rode, Is.EqualTo(new[] { "vail" }));
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(2));
        }

        [Test]
        public async Task AnotherFormatIsBlocked()
        {
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("breck", 1, null, format: 0)));
            Toasts().Changed(new[] { Published(9, "breck") });
            await Until(() => view.shown.TryGetValue("9", out var m) && m.kind != ToastKind.downloading);
            var b = view.shown["9"];
            Assert.That((b.kind, b.detail, b.action), Is.EqualTo((ToastKind.blocked, "It needs rebuild: the pack is format 0, this game reads 1.", (Action)null)));
        }

        [Test]
        public async Task NoChangeFailedAndOldBuilds()
        {
            var t = Toasts();
            t.Changed(new[]
            {
                Published(10, "vail", "no-change"), Published(11, "vail", "failed"),
                // first sight of a build done two hours ago: not announced
                new BuildDone { runId = 12, slug = "vail", state = "published", doneAt = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc) },
            });
            Assert.That(view.shown.Keys, Is.EquivalentTo(new[] { "10", "11" }));
            Assert.That(view.shown["10"].kind, Is.EqualTo(ToastKind.noChange));
            Assert.That(view.shown["11"].title, Is.EqualTo("Vail: the build failed"));
            await Task.CompletedTask;
        }

        [Test]
        public async Task APackBuiltHereGetsReplaceOrKeepMine()
        {
            current = "";
            FakePack.Built(lib.installDir, "breck", 1);
            Publish("breck", 3, FakePack.Zip("breck"));
            Toasts().Changed(new[] { Published(13, "breck") });
            await Until(() => view.shown.TryGetValue("13", out var m) && m.kind == ToastKind.local);
            var l = view.shown["13"];
            Assert.That((l.actionLabel, l.altLabel), Is.EqualTo(("Replace", "Keep mine")));
            StringAssert.Contains("built on this PC. Replace it with the published v3? Your local build is deleted.", l.detail);
            Assert.That(lib.Local()["breck"].version, Is.Null);
            l.action();
            await Until(() => view.shown.TryGetValue("13", out var m) && m.kind == ToastKind.ready);
            Assert.That(lib.Local()["breck"].version, Is.EqualTo(3));
        }

        [Test]
        public async Task StaleCheckOncePerPublishedBuild()
        {
            FakePack.Built(Path.Combine(root, "dev"), "vail", 1, "20261117T212451Z");
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 9, null, build: "20261121T080000Z-abc")));
            await Toasts().CheckStale();
            var s = view.shown.Values.Single();
            Assert.That((s.kind, s.title), Is.EqualTo((ToastKind.local, "A newer Vail is published")));
            StringAssert.StartsWith("Local Vail build from Nov 17; v9 from Nov 21 is published. Replace it?", s.detail);
            view.shown.Clear();
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "Keep mine: not asked again until a newer build");
        }
    }
}
