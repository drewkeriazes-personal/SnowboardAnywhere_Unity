using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>FEAT-457 (U-74): one real download of the published synth pack into a temp folder; skipped offline</summary>
    public class NetworkTests
    {
        [Test]
        public async Task DownloadsSynthFromTheReleasesRepo()
        {
            string dir = FakePack.TempDir();
            try
            {
                var lib = new PackLibrary(dir, new string[0], new HttpClient(), FakePack.Formats);
                var cat = await lib.ReadCatalog();
                if (cat == null) Assert.Ignore("no network: the catalog could not be read");
                var e = cat.Find("synth", lib.formats);
                var j = lib.Download("synth");
                await j.task;
                Assert.That(j.phase, Is.EqualTo("done"), j.error);
                var p = lib.Local()["synth"];
                Assert.That(p.version, Is.EqualTo(e.pack.version));
                Assert.That(lib.formats.Reads(p.formatVersion), p.formatVersion.ToString());
                Assert.That(File.Exists(Path.Combine(dir, "synth", "meta.json")));
                TestContext.Progress.WriteLine($"synth v{p.version} ({ResortRows.Mb(e.pack.bytes)}) into {dir}");
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
    }
}
