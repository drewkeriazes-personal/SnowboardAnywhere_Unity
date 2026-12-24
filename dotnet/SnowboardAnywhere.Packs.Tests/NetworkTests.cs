using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>
    /// One real download of the published synth pack into a temp folder; skipped offline or when GitHub refuses the
    /// request, failed by anything else. The other tests run the same check on fake answers.
    /// </summary>
    public class NetworkTests
    {
        const string ZIP_URL = FakePack.URL + "synth/v1.zip";

        /// <summary>anchored: a bare 403 can also turn up in the hex of a sha256 mismatch</summary>
        static readonly Regex Refused = new Regex("^(download|catalog: catalog): HTTP (403|429) from ");

        [Test]
        public Task DownloadsSynthFromTheReleasesRepo() => DownloadSynth(new HttpClient());

        static async Task DownloadSynth(HttpClient http)
        {
            string dir = FakePack.TempDir();
            try
            {
                var lib = new PackLibrary(dir, new string[0], http, FakePack.Formats);
                Catalog cat = null;
                // not lib.ReadCatalog, which also hides a catalog that does not parse
                try { cat = await Catalog.Read(http); }
                catch (Exception x) when (x is HttpRequestException || x is OperationCanceledException)
                {
                    Assert.Ignore($"no network: the catalog could not be read ({x.Message})");
                }
                var e = cat.Find("synth", lib.formats);
                var j = lib.Download("synth");
                await j.task;
                if (j.error != null && Refused.IsMatch(j.error)) Assert.Ignore($"refused by the server: {j.error}");
                // thrown, not asserted: NUnit records a failed Assert.That even when Fails catches it
                if (j.error != null) throw new AssertionException(j.error);
                Assert.That(j.phase, Is.EqualTo("done"));
                var p = lib.Local()["synth"];
                Assert.That(p.version, Is.EqualTo(e.pack.version));
                Assert.That(lib.formats.Reads(p.formatVersion), p.formatVersion.ToString());
                Assert.That(File.Exists(Path.Combine(dir, "synth", "meta.json")));
                TestContext.Progress.WriteLine($"synth v{p.version} ({ResortRows.Mb(e.pack.bytes)}) into {dir}");
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }

        /// <summary>GitHub with synth v1 published: `listed` is what the catalog describes, `served` what the release answers</summary>
        static FakeHttp Published(byte[] listed, byte[] served = null)
        {
            var http = new FakeHttp();
            http.Text(Catalog.API_URL, FakePack.Catalog(FakePack.Entry("synth", 1, listed)));
            http.Bytes(ZIP_URL, served ?? listed);
            return http;
        }

        /// <summary>the first catalog read (the check's own) works, the second (the job's) gets `second` from both URLs</summary>
        static FakeHttp SecondRead(Action<FakeHttp, string> second)
        {
            var http = Published(FakePack.Zip("synth"));
            var first = http.routes[Catalog.API_URL];
            http.routes[Catalog.API_URL] = () =>
            {
                second(http, Catalog.API_URL);
                second(http, Catalog.RAW_URL);
                return first();
            };
            return http;
        }

        static void Skips(FakeHttp http, string why) =>
            Assert.That(Assert.CatchAsync(() => DownloadSynth(new HttpClient(http))),
                Is.TypeOf<IgnoreException>().With.Message.Contains(why));

        static void Fails(FakeHttp http, string why) =>
            Assert.That(Assert.CatchAsync(() => DownloadSynth(new HttpClient(http))),
                Is.Not.TypeOf<IgnoreException>().And.Message.Contains(why));

        [Test]
        public Task AGoodDownloadPasses() => DownloadSynth(new HttpClient(Published(FakePack.Zip("synth"))));

        [TestCase(HttpStatusCode.Forbidden)]
        [TestCase(HttpStatusCode.TooManyRequests)]
        public void ARefusalSkips(HttpStatusCode status)
        {
            var http = Published(FakePack.Zip("synth"));
            http.Status(ZIP_URL, status);
            Skips(http, $"download: HTTP {(int)status} from {ZIP_URL}");
            Skips(SecondRead((h, url) => h.Status(url, status)), $"catalog: HTTP {(int)status} from {Catalog.RAW_URL}");
        }

        [Test]
        public void NoNetworkSkips()
        {
            foreach (var x in new Exception[] { new HttpRequestException("no such host"), new TaskCanceledException("timed out") })
            {
                var http = new FakeHttp();
                http.routes[Catalog.API_URL] = http.routes[Catalog.RAW_URL] = () => throw x;
                Skips(http, x.Message);
            }
        }

        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.InternalServerError)]
        public void AnyOtherStatusFails(HttpStatusCode status)
        {
            var http = Published(FakePack.Zip("synth"));
            http.Status(ZIP_URL, status);
            Fails(http, $"download: HTTP {(int)status}");
        }

        [Test]
        public void ACatalogThatDoesNotParseFails()
        {
            var http = new FakeHttp();
            http.Text(Catalog.API_URL, "{}");
            http.Text(Catalog.RAW_URL, "{}");
            Fails(http, "catalog: no resorts list");
            Fails(SecondRead((h, url) => h.Text(url, "{}")), "catalog: no resorts list");
        }

        [Test]
        public void AWrongFileFails()
        {
            var zip = FakePack.Zip("synth");
            var http = Published(zip);
            string sha = "403429" + FakePack.Sha(zip).Substring(6);
            http.Text(Catalog.API_URL, FakePack.Catalog(FakePack.Entry("synth", 1, zip)).Replace(FakePack.Sha(zip), sha));
            Fails(http, $"does not match the expected {sha}");

            Fails(Published(new byte[4000]), "not a readable zip");
            Fails(Published(FakePack.Zip("synth", format: 2)), "the zip's meta.json is format 2");
            Fails(Published(FakePack.Zip("vail")), "the zip is the vail pack");
        }
    }
}
