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
            lib = new PackLibrary(Path.Combine(root, "install"), new[] { Path.Combine(root, "dev") }, new HttpClient(http),
                FakePack.Formats, CAT);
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

        static BuildInfo Info(long run, string slug, BuildState state, string doneAt = null) =>
            new BuildInfo { RunId = run, Slug = slug, State = state, Url = $"https://github.com/x/runs/{run}", At = "2026-11-30T09:00:00Z", DoneAt = doneAt };

        /// <summary>a build the watcher saw publishing that now ended</summary>
        static BuildChange Published(long run, string slug, BuildState state = BuildState.Published) =>
            new BuildChange(Info(run, slug, state), Info(run, slug, BuildState.Publishing));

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
            var installed = new List<string>();
            t.Installed += installed.Add;
            t.Changed(new[] { Published(7, "breck") });
            await Until(() => view.shown.TryGetValue("7", out var m) && m.kind != ToastKind.downloading);
            Assert.That(installed, Is.EqualTo(new[] { "breck" }), "the picker is told a pack was installed");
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
            await Until(() => view.shown.ContainsKey("8"));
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
        public void NoChangeFailedAndOldBuilds()
        {
            var t = Toasts();
            t.Changed(new[]
            {
                Published(10, "vail", BuildState.NoChange), Published(11, "vail", BuildState.Failed),
                // first sight of a build done two hours ago: not announced
                new BuildChange(Info(12, "vail", BuildState.Published, "2026-11-30T10:00:00Z"), null),
                // first sight of one done ten minutes ago: announced
                new BuildChange(Info(14, "vail", BuildState.NoChange, "2026-11-30T11:50:00Z"), null),
                // already seen finished (its PR changed): nothing new to say
                new BuildChange(Info(15, "vail", BuildState.Failed), Info(15, "vail", BuildState.Failed)),
            });
            Assert.That(view.shown.Keys, Is.EquivalentTo(new[] { "10", "11", "14" }));
            Assert.That(view.shown["10"].kind, Is.EqualTo(ToastKind.noChange));
            Assert.That(view.shown["11"].title, Is.EqualTo("Vail: the build failed"));
            Assert.That((view.shown["11"].detail, view.shown["11"].linkHref), Is.EqualTo(("Failed", "https://github.com/x/runs/11")));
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

        // ---------------------------------------------------------------- a newer release of the resort being ridden

        string Tile => File.ReadAllText(Path.Combine(lib.installDir, "vail", "tiles", "fine", "0_0.bin"));

        async Task Installed(int version)
        {
            Publish("vail", version, FakePack.Zip("vail", tile: $"v{version}"));
            await lib.Download("vail").task;
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(version));
        }

        void Newer(int version) => Publish("vail", version, FakePack.Zip("vail", tile: $"v{version}"));

        [Test]
        public async Task ANewerReleaseIsOfferedAndLoads()
        {
            await Installed(19);
            Newer(20);
            await Toasts().CheckStale();
            var o = view.shown["vail@v20"];
            Assert.That((o.kind, o.title, o.detail), Is.EqualTo((ToastKind.update, "Vail v20 is out",
                "You are on v19. Get the new one (1 MB) and the resort reloads.")));
            Assert.That((o.actionLabel, o.altLabel), Is.EqualTo(("Download and ride", "Later")));
            Assert.That((lib.Local()["vail"].version, rode.Count), Is.EqualTo(((int?)19, 0)), "nothing downloads without a yes");
            o.action();
            await Until(() => rode.Count > 0);
            Assert.That((Tile, view.shown.Count), Is.EqualTo(("v20", 0)));
        }

        [Test]
        public async Task TheOfferComesOncePerVersion()
        {
            await Installed(19);
            Newer(20);
            var t = Toasts();
            await t.CheckStale();
            view.shown.Values.Single().alt();
            view.shown.Clear();
            t.Riding(true);
            t.Riding(false);
            Assert.That(view.shown, Is.Empty, "Later: not back with the menu");
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "nor after a restart");
            Newer(21);
            await Toasts().CheckStale();
            Assert.That(view.shown.Keys, Is.EqualTo(new[] { "vail@v21" }));
        }

        [Test]
        public async Task TheOfferWaitsForTheMenu()
        {
            await Installed(19);
            Newer(20);
            var t = Toasts();
            t.Riding(true); // RIDE pressed before the catalog answered
            await t.CheckStale();
            Assert.That(view.shown, Is.Empty, "nothing over the ride");
            t.Riding(false);
            Assert.That(view.shown.Keys, Is.EqualTo(new[] { "vail@v20" }));
            t.Riding(true);
            Assert.That(view.shown, Is.Empty, "a ride takes the unanswered ask down");
            t.Riding(false);
            Assert.That(view.shown.Keys, Is.EqualTo(new[] { "vail@v20" }), "and the menu brings it back");
        }

        [Test]
        public async Task NothingToOffer()
        {
            await Installed(19);
            http.routes.Remove(CAT);
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "offline");
            Newer(18);
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "a catalog older than the pack here");
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 20, null, format: 2)));
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "a format this game does not read");
            Newer(20);
            current = "breck";
            await Toasts().CheckStale();
            Assert.That(view.shown, Is.Empty, "not the resort being ridden: Change resort says Update");
        }

        [Test]
        public async Task AnOwnPackIsNeverOfferedTheUpdate()
        {
            FakePack.Built(lib.installDir, "vail", 1, "20261117T212451Z");
            Newer(20);
            var t = Toasts();
            await t.CheckStale();
            Assert.That(view.shown.Values.Select(m => m.altLabel), Is.EqualTo(new[] { "Keep mine" }), "Replace / Keep mine only");
            t.Update();
            Assert.That(lib.Job("vail"), Is.Null);
        }

        [TestCase(true), TestCase(false)]
        public async Task OneToastForOneRelease(bool watchFirst)
        {
            await Installed(19);
            Newer(20);
            var t = Toasts();
            void watch() => t.Changed(new[] { Published(8, "vail") });
            if (watchFirst) watch(); else await t.CheckStale();
            await Until(() => view.shown.Count > 0);
            if (watchFirst) await t.CheckStale(); else watch();
            await Until(() => t.Announced().Contains("8"));
            Assert.That(view.shown.Keys, Is.EqualTo(new[] { "vail@v20" }));
        }

        [Test]
        public async Task TheUpdateWaitsForTheRideToEnd()
        {
            await Installed(19);
            Newer(20);
            await lib.ReadCatalog();
            var t = Toasts();
            t.Riding(true);
            t.Update();
            await Until(() => view.shown.TryGetValue("vail@v20", out var m) && m.detail == "Ready. It loads when you are back on the menu.");
            await Task.Delay(300);
            Assert.That((Tile, rode.Count), Is.EqualTo(("v19", 0)), "the ride's files stay, and nothing reloads");
            t.Riding(false);
            await Until(() => rode.Count > 0);
            Assert.That(Tile, Is.EqualTo("v20"));
        }

        [Test]
        public async Task SwitchingAwayLeavesTheOldPack()
        {
            await Installed(19);
            Newer(20);
            await lib.ReadCatalog();
            var t = Toasts();
            t.Riding(true);
            t.Update();
            await Until(() => lib.Job("vail").phase == "wait");
            var j = lib.Job("vail");
            t.Stop();
            lib.CancelAll();
            await Until(() => j.task.IsCompleted);
            Assert.That((j.phase, Tile, rode.Count), Is.EqualTo(("cancelled", "v19", 0)));
            Assert.That(Directory.GetFileSystemEntries(lib.installDir).Select(Path.GetFileName), Is.EqualTo(new[] { "vail" }), "no leftovers");
        }

        [Test]
        public async Task AFailedUpdateLeavesTheOldPackAndTheOffer()
        {
            await Installed(19);
            Newer(20);
            http.Status($"{FakePack.URL}vail/v20.zip", System.Net.HttpStatusCode.InternalServerError);
            await Toasts().CheckStale();
            view.shown["vail@v20"].action();
            await Until(() => view.shown.TryGetValue("vail@v20", out var m) && m.kind == ToastKind.failed);
            Assert.That((view.shown["vail@v20"].title, Tile, rode.Count), Is.EqualTo(("Vail: the download failed", "v19", 0)));
            Assert.That(ResortRows.Rows("vail", lib.Local(), lib.catalog, lib.formats).Single().update, Is.EqualTo("Update to v20 (1 MB)"));
        }
    }
}
