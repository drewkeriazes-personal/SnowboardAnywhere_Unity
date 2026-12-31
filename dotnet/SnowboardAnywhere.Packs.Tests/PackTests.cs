using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>
    /// FEAT-457 (U-74): the picker's states over a fake catalog and fake pack zips, offline: Download, then here now;
    /// Update from a newer release or an older format; needs rebuild (a pack built here, or a catalog pack of an older
    /// format); needs a newer game; a corrupt zip, a wrong format and a pack built here leave the old pack; cancel.
    /// </summary>
    public class PackTests
    {
        const string CAT = "https://example.test/catalog.json";
        string root, install, dev;
        FakeHttp http;
        PackLibrary lib;

        [SetUp]
        public void SetUp()
        {
            root = FakePack.TempDir();
            install = Path.Combine(root, "install");
            dev = Path.Combine(root, "dev");
            http = new FakeHttp();
            lib = new PackLibrary(install, new[] { dev }, new HttpClient(http), FakePack.Formats, CAT);
        }

        [TearDown]
        public void TearDown() { try { Directory.Delete(root, true); } catch (IOException) { } }

        void Publish(params (string slug, int version, byte[] zip)[] packs)
        {
            http.Text(CAT, FakePack.Catalog(packs.Select(p => FakePack.Entry(p.slug, p.version, p.zip)).ToArray()));
            foreach (var p in packs) http.Bytes($"{FakePack.URL}{p.slug}/v{p.version}.zip", p.zip);
        }

        async Task<PackJob> Get(string slug, bool replace = false)
        {
            var j = lib.Download(slug, replace);
            await j.task;
            return j;
        }

        async Task<Row> RowOf(string slug, string current = "") =>
            ResortRows.Rows(current, lib.Local(), await lib.ReadCatalog(), lib.formats).Single(r => r.slug == slug);

        [Test]
        public async Task DownloadThenRide()
        {
            var zip = FakePack.Zip("vail");
            Publish(("vail", 1, zip));
            var row = await RowOf("vail");
            Assert.That((row.note, row.act), Is.EqualTo(("Download (1 MB)", RowAct.get)));

            var j = await Get("vail");
            Assert.That(j.phase, Is.EqualTo("done"), j.error);
            Assert.That(File.Exists(Path.Combine(install, "vail", "tiles", "fine", "0_0.bin")));
            Assert.That(lib.Find("vail"), Is.EqualTo(install));
            Assert.That(Directory.GetFileSystemEntries(install).Select(Path.GetFileName), Is.EquivalentTo(new[] { "vail" }), "no leftovers");
            var mark = File.ReadAllText(Path.Combine(install, "vail", PackInstall.MARKER));
            StringAssert.StartsWith($"{{\"version\":1,\"sha256\":\"{FakePack.Sha(zip)}\",\"build\":", mark);

            row = await RowOf("vail");
            Assert.That((row.note, row.act), Is.EqualTo(("", RowAct.load)));
            row = await RowOf("vail", "vail");
            Assert.That((row.note, row.on), Is.EqualTo(("here now, v1", true)));
            // the same release again: nothing downloaded
            int asked = http.asked.Count(u => u.EndsWith(".zip"));
            Assert.That((await Get("vail")).phase, Is.EqualTo("done"));
            Assert.That(http.asked.Count(u => u.EndsWith(".zip")), Is.EqualTo(asked));
        }

        [Test]
        public async Task UpdateFromANewerRelease()
        {
            Publish(("vail", 1, FakePack.Zip("vail")));
            await Get("vail");
            Publish(("vail", 2, FakePack.Zip("vail", tile: "v2")));
            var row = await RowOf("vail");
            Assert.That((row.note, row.act), Is.EqualTo(("Update (1 MB)", RowAct.get)));
            Assert.That((await Get("vail")).phase, Is.EqualTo("done"));
            Assert.That(File.ReadAllText(Path.Combine(install, "vail", "tiles", "fine", "0_0.bin")), Is.EqualTo("v2"));
            Assert.That((await RowOf("vail")).act, Is.EqualTo(RowAct.load));
        }

        [Test]
        public async Task TheResortBeingRiddenOffersItsUpdateBesideHereNow()
        {
            Publish(("vail", 1, FakePack.Zip("vail")));
            await Get("vail");
            Assert.That((await RowOf("vail", "vail")).update, Is.Null, "the latest");
            Publish(("vail", 2, FakePack.Zip("vail", tile: "v2")));
            var row = await RowOf("vail", "vail");
            Assert.That((row.note, row.act, row.update), Is.EqualTo(("here now, v1", RowAct.load, "Update to v2 (1 MB)")),
                "picking the row still means stay here");
            Assert.That((await RowOf("vail")).update, Is.Null, "another resort's row is its update");
        }

        [Test]
        public void TheVersionLine()
        {
            var entry = FakePack.Entry("vail", 20, null);
            string line(int? version, bool copy, params string[] entries) => ResortRows.VersionLine(
                new LocalPack { slug = "vail", formatVersion = 1, version = version, copy = copy },
                entries.Length == 0 ? null : Catalog.Parse(FakePack.Catalog(entries)), FakePack.Formats);
            Assert.That(line(20, false, entry), Is.EqualTo("v20 (latest)"));
            Assert.That(line(19, false, entry), Is.EqualTo("v19 (v20 is out)"));
            Assert.That(line(19, false), Is.EqualTo("v19"), "offline: no claim");
            Assert.That(line(19, false, FakePack.Entry("breck", 3, null)), Is.EqualTo("v19"), "not in the catalog");
            Assert.That(line(21, false, entry), Is.EqualTo("v21"), "a catalog older than the pack here");
            string newer = FakePack.Entry("vail", 21, null, format: 2);
            Assert.That(line(20, false, entry, newer), Is.EqualTo("v20 (v21 needs a newer game)"));
            Assert.That(line(19, false, entry, newer), Is.EqualTo("v19 (v20 is out)"), "the one this game reads");
            Assert.That(line(null, false, entry), Is.EqualTo("local build"));
            Assert.That(line(null, true, entry), Is.EqualTo("local copy"));
            Assert.That(ResortRows.VersionLine(null, null, FakePack.Formats), Is.EqualTo(""));
        }

        [Test]
        public async Task UpdateFromAnOlderFormat()
        {
            // a catalog download (marker) of format 0, the same release number: an update, not needs rebuild (BUG-106)
            FakePack.Built(install, "vail", 0);
            File.WriteAllText(Path.Combine(install, "vail", PackInstall.MARKER), "{\"version\":1,\"sha256\":\"old\"}");
            Publish(("vail", 1, FakePack.Zip("vail")));
            Assert.That((await RowOf("vail")).note, Is.EqualTo("Update (1 MB)"));
            Assert.That((await Get("vail")).phase, Is.EqualTo("done"));
            Assert.That(lib.Local()["vail"].formatVersion, Is.EqualTo(1));
        }

        [Test]
        public async Task NeedsRebuild()
        {
            // a pack built here in a format the game does not read: the reader refuses it, so the row says why and has no Load
            FakePack.Built(dev, "breck", 0);
            FakePack.Built(dev, "keystone", 2);
            Publish(("vail", 1, FakePack.Zip("vail")));
            var row = await RowOf("breck");
            Assert.That((row.note, row.act), Is.EqualTo(("needs rebuild", RowAct.none)));
            row = await RowOf("keystone");
            Assert.That((row.note, row.act), Is.EqualTo(("needs a newer game", RowAct.none)));
            // catalog packs in another format: not downloadable
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 1, null, format: 0), FakePack.Entry("bigsky", 1, null, format: 2)));
            var rows = ResortRows.Rows("", lib.Local(), await lib.ReadCatalog(), lib.formats);
            Assert.That(rows.Select(r => (r.slug, r.note, r.act)), Is.EqualTo(new[]
            {
                ("breck", "needs rebuild", RowAct.none), ("keystone", "needs a newer game", RowAct.none),
                ("vail", "needs rebuild", RowAct.none), ("bigsky", "needs a newer game", RowAct.none),
            }));
            var j = await Get("vail");
            Assert.That((j.phase, j.error), Is.EqualTo(("error", "the published vail pack is format 0, this game reads 1: it needs a rebuild and a new release")));
        }

        [Test]
        public void ACatalogReadsPastABrokenEntry()
        {
            var cat = Catalog.Parse("{\"formatVersion\":1,\"resorts\":[3,null,{\"slug\":\"a\",\"name\":7,\"pack\":\"x\"},"
                + "{\"slug\":\"b\",\"pack\":{\"version\":2.0,\"bytes\":4294967296,\"url\":null}}],\"test\":{}}");
            Assert.That(cat.resorts.Select(e => (e.slug, e.name, e.pack != null)),
                Is.EqualTo(new[] { ("a", (string)null, false), ("b", null, true) }));
            Assert.That((cat.resorts[1].pack.version, cat.resorts[1].pack.bytes), Is.EqualTo((2, 4294967296L)));
            Assert.That(cat.test, Is.Empty);
        }

        [TestCase("not json", "catalog: not a JSON object")]
        [TestCase("[]", "catalog: not a JSON object")]
        [TestCase("{\"resorts\":{}}", "catalog: no resorts list")]
        public void ACatalogOfAnotherShapeSaysSo(string json, string why) =>
            Assert.That(Assert.Throws<FormatException>(() => Catalog.Parse(json)).Message, Is.EqualTo(why));

        [Test]
        public void ARangeReadsEachFormatInIt()
        {
            var cat = Catalog.Parse(FakePack.Catalog(FakePack.Entry("vail", 3, null, format: 1), FakePack.Entry("vail", 4, null, format: 2),
                FakePack.Entry("vail", 5, null, format: 3)));
            var two = new PackFormats(1, 2);
            Assert.That(cat.Find("vail", two).pack.version, Is.EqualTo(4), "the newest format the game reads");
            Assert.That(cat.Find("vail", new PackFormats(1, 1)).pack.version, Is.EqualTo(3));
            Assert.That(cat.Find("vail", new PackFormats(4, 4)).pack.version, Is.EqualTo(3),
                "none readable: the first, which FormatProblem explains");
            Assert.That(cat.resorts.Select(e => Catalog.FormatProblem(e, two)), Is.EqualTo(new[]
            {
                null, null, "the published vail pack is format 3, newer than this game's 1 to 2: update the game",
            }));
            var local = new System.Collections.Generic.Dictionary<string, LocalPack>
            {
                ["breck"] = new LocalPack { slug = "breck", name = "Breckenridge", formatVersion = 2 },
            };
            Assert.That(ResortRows.Rows("", local, null, two).Single().act, Is.EqualTo(RowAct.load));
            Assert.That(ResortRows.Rows("", local, null, new PackFormats(1, 1)).Single().note, Is.EqualTo("needs a newer game"));
        }

        [Test]
        public async Task CorruptZipLeavesTheOldPack()
        {
            Publish(("vail", 1, FakePack.Zip("vail")));
            await Get("vail");
            // bytes that match the catalog's sha256 but are no zip
            var junk = new byte[4000];
            new Random(1).NextBytes(junk);
            Publish(("vail", 2, junk));
            var j = await Get("vail");
            Assert.That(j.phase, Is.EqualTo("error"));
            StringAssert.StartsWith("not a readable zip", j.error);
            Assert.That(File.ReadAllText(Path.Combine(install, "vail", "tiles", "fine", "0_0.bin")), Is.EqualTo("v1"));
            Assert.That(Directory.GetFileSystemEntries(install).Select(Path.GetFileName), Is.EquivalentTo(new[] { "vail" }));

            // a truncated download: the sha256 does not match
            var zip = FakePack.Zip("vail", tile: "v3");
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 3, zip)));
            http.Bytes($"{FakePack.URL}vail/v3.zip", zip.Take(zip.Length / 2).ToArray());
            j = await Get("vail");
            StringAssert.StartsWith("download: sha256", j.error);
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(1));
        }

        [Test]
        public async Task WrongFormatInTheZip()
        {
            Publish(("vail", 1, FakePack.Zip("vail", format: 2)));
            var j = await Get("vail");
            Assert.That(j.error, Is.EqualTo("the zip's meta.json is format 2, this game reads 1"));
            Assert.That(Directory.Exists(Path.Combine(install, "vail")), Is.False);
            Publish(("vail", 1, FakePack.Zip("breck")));
            Assert.That((await Get("vail")).error, Is.EqualTo("the zip is the breck pack, not vail"));
        }

        [Test]
        public async Task APackBuiltHereIsReplacedOnlyWhenAsked()
        {
            FakePack.Built(install, "vail", 1);
            Publish(("vail", 1, FakePack.Zip("vail")));
            var j = await Get("vail");
            Assert.That((j.phase, j.local), Is.EqualTo(("error", "built")));
            Assert.That(lib.Local()["vail"].version, Is.Null);
            j = await Get("vail", replace: true);
            Assert.That(j.phase, Is.EqualTo("done"), j.error);
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(1));
        }

        /// <summary>TS getpackcheck: a `--from` copy of a MapPacker build (.from.json) is the player's own; only Replace takes it</summary>
        [Test]
        public async Task ACopyIsReplacedOnlyWhenAsked()
        {
            FakePack.Built(install, "vail", 1);
            File.WriteAllText(Path.Combine(install, "vail", PackInstall.FROM_MARKER), "{\"from\":\"C:/MapPacker/packs/vail\"}");
            Publish(("vail", 1, FakePack.Zip("vail")));
            Assert.That(lib.Local()["vail"].copy, Is.True);
            var j = await Get("vail");
            Assert.That((j.phase, j.local), Is.EqualTo(("error", "copy")));
            Assert.That(File.Exists(Path.Combine(install, "vail", PackInstall.FROM_MARKER)), "the copy is left");
            j = await Get("vail", replace: true);
            Assert.That(j.phase, Is.EqualTo("done"), j.error);
            var now = lib.Local()["vail"];
            Assert.That((now.copy, now.version), Is.EqualTo((false, (int?)1)), "Replace swaps in the release");
        }

        /// <summary>BUG-106: an older-format pack built here is still the player's own (an older catalog pack updates instead)</summary>
        [Test]
        public async Task AnOlderLocalBuildIsRefused()
        {
            FakePack.Built(install, "vail", 0);
            Publish(("vail", 1, FakePack.Zip("vail")));
            var j = await Get("vail");
            Assert.That((j.phase, j.local), Is.EqualTo(("error", "built")));
            Assert.That(lib.Local()["vail"].formatVersion, Is.EqualTo(0), "the old build is left");
        }

        [Test]
        public async Task ADevPackIsShadowedNotTouched()
        {
            FakePack.Built(dev, "vail", 1);
            Publish(("vail", 1, FakePack.Zip("vail")));
            Assert.That(lib.Find("vail"), Is.EqualTo(dev));
            Assert.That((await Get("vail")).phase, Is.EqualTo("done"));
            Assert.That(lib.Find("vail"), Is.EqualTo(install));
            Assert.That(File.Exists(Path.Combine(dev, "vail", "meta.json")));
        }

        [Test]
        public async Task CancelLeavesTheOldPack()
        {
            Publish(("vail", 1, FakePack.Zip("vail")));
            await Get("vail");
            var zip = FakePack.Zip("vail", tile: new string('x', 300000));
            var slow = new SlowStream(zip, zip.Length / 2);
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 2, zip)));
            http.routes[$"{FakePack.URL}vail/v2.zip"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(slow) };
            var j = lib.Download("vail");
            Assert.That(await Task.WhenAny(slow.reached.Task, Task.Delay(5000)), Is.SameAs(slow.reached.Task), $"{j.phase} {j.error}");
            Assert.That(j.running);
            lib.Cancel("vail");
            await j.task;
            Assert.That(j.phase, Is.EqualTo("cancelled"));
            Assert.That(lib.Job("vail"), Is.Null);
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(1));
            Assert.That(Directory.GetFileSystemEntries(install).Select(Path.GetFileName), Is.EquivalentTo(new[] { "vail" }));
        }

        [Test]
        public async Task OnlyTheResortBeingRiddenWaits()
        {
            lib.riding = "vail";
            Publish(("breck", 1, FakePack.Zip("breck")));
            var j = lib.Download("breck");
            Assert.That(await Task.WhenAny(j.task, Task.Delay(5000)), Is.SameAs(j.task), j.phase);
            Assert.That(j.phase, Is.EqualTo("done"), j.error);
        }

        [Test]
        public async Task PickAgainAfterCancelWaitsForTheCancelledInstall()
        {
            Publish(("vail", 1, FakePack.Zip("vail")));
            await Get("vail");
            var zip = FakePack.Zip("vail", tile: new string('x', 300000));
            var slow = new SlowStream(zip, zip.Length / 2) { lingerMs = 500 };
            http.Text(CAT, FakePack.Catalog(FakePack.Entry("vail", 2, zip)));
            http.routes[$"{FakePack.URL}vail/v2.zip"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(slow) };
            var j = lib.Download("vail");
            Assert.That(await Task.WhenAny(slow.reached.Task, Task.Delay(5000)), Is.SameAs(slow.reached.Task), $"{j.phase} {j.error}");
            lib.Cancel("vail");
            http.Bytes($"{FakePack.URL}vail/v2.zip", zip);
            var again = lib.Download("vail");
            await again.task;
            Assert.That(j.task.IsCompleted, "the second install started after the first stopped");
            Assert.That(j.phase, Is.EqualTo("cancelled"));
            Assert.That(again.phase, Is.EqualTo("done"), again.error);
            Assert.That(lib.Local()["vail"].version, Is.EqualTo(2));
            Assert.That(Directory.GetFileSystemEntries(install).Select(Path.GetFileName), Is.EquivalentTo(new[] { "vail" }));
        }

        [Test]
        public async Task CatalogFallsBackToTheRawFile()
        {
            var direct = new PackLibrary(install, new string[0], new HttpClient(http), FakePack.Formats);
            http.Status(Catalog.API_URL, HttpStatusCode.Forbidden);
            http.Text(Catalog.RAW_URL, FakePack.Catalog(FakePack.Entry("vail", 4, null)));
            var c = await direct.ReadCatalog();
            Assert.That(c.resorts.Single().pack.version, Is.EqualTo(4));
            Assert.That(http.asked, Is.EqualTo(new[] { Catalog.API_URL, Catalog.RAW_URL }));
            http.Status(Catalog.RAW_URL, HttpStatusCode.InternalServerError);
            Assert.That(await direct.ReadCatalog(), Is.Null, "offline: no catalog, the packs on disk only");
        }

        [Test]
        public void StaleNoteAndFavorites()
        {
            var built = new LocalPack { slug = "vail", build = "20261117T212451Z" };
            var pub = Catalog.Parse(FakePack.Catalog(FakePack.Entry("vail", 9, null, build: "20261121T080000Z-abc"))).resorts[0];
            Assert.That(ResortRows.StaleNote(built, pub, FakePack.Formats, "Vail"),
                Is.EqualTo("Local Vail build from Nov 17; v9 from Nov 21 is published"));
            built.version = 3;
            Assert.That(ResortRows.StaleNote(built, pub, FakePack.Formats), Is.EqualTo(""), "a catalog download updates instead");

            var store = new MemorySaveStore();
            var rows = new[] { "a", "b", "c" }.Select(s => new Row { slug = s, name = s }).ToList();
            Assert.That(ResortRows.ToggleFavorite(store, "c"), Is.True);
            Assert.That(store.getItem(ResortRows.FAVORITES_KEY), Is.EqualTo("[\"c\"]"));
            Assert.That(ResortRows.FavoritesFirst(rows, ResortRows.Favorites(store)).Select(r => (r.slug, r.fav)), Is.EqualTo(new[] { ("c", true), ("a", false), ("b", false) }));
            Assert.That(ResortRows.ToggleFavorite(store, "c"), Is.False);
            Assert.That(ResortRows.Favorites(store), Is.Empty);
            store.setItem(ResortRows.FAVORITES_KEY, "not json");
            Assert.That(ResortRows.Favorites(store), Is.Empty);

            Assert.That(ResortRows.NameMatches("sol", "Sölden"));
            Assert.That(ResortRows.NameMatches("big sky", "Big Sky Resort"));
            Assert.That(ResortRows.NameMatches("vail", "Breckenridge"), Is.False);
            Assert.That(ResortRows.NameMatches("breck", "Breckenridge Ski", "breckenridge"));
        }
    }
}
