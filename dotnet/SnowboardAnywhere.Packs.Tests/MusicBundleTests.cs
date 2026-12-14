using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>The music bundle: a local zip installed end to end, the sha256 refused, versions replaced, leftovers cleared.</summary>
    public class MusicBundleTests
    {
        string tmp, root;
        static readonly HttpClient Http = new HttpClient();

        [SetUp]
        public void Make()
        {
            tmp = Path.Combine(Path.GetTempPath(), "sba-music-bundle-" + Guid.NewGuid().ToString("N"));
            root = Path.Combine(tmp, "user", "music-bundle");
            Directory.CreateDirectory(tmp);
        }

        [TearDown]
        public void Drop() { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }

        /// <summary>a bundle zip: music/playlist.json and one track, or what `entries` names</summary>
        string Zip(string name, params (string path, string text)[] entries)
        {
            if (entries.Length == 0) entries = new[] { ("music/playlist.json", "{ \"playlists\": { \"Lofi hip-hop\": [\"hiphop/a.ogg\"] } }"), ("music/hiphop/a.ogg", "OggS...") };
            string file = Path.Combine(tmp, name);
            using (var z = ZipFile.Open(file, ZipArchiveMode.Create))
                foreach (var (path, text) in entries)
                    using (var w = new StreamWriter(z.CreateEntry(path).Open())) w.Write(text);
            return file;
        }

        static MusicManifest Pin(string zip, int version = 1)
        {
            using var sha = SHA256.Create();
            var bytes = File.ReadAllBytes(zip);
            return new MusicManifest { Version = version, Url = "https://example.test/never-asked.zip", Sha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(), Bytes = bytes.Length };
        }

        static Task<string> Install(MusicManifest m, string root, string src) => MusicBundle.Install(m, root, src, Http, (p, r, t) => { }, CancellationToken.None);

        [Test]
        public async Task ALocalZipInstalls()
        {
            var zip = Zip("bundle.zip");
            var m = Pin(zip);
            Assert.That(MusicBundle.Installed(root, m), Is.Null, "nothing before");
            var music = await Install(m, root, zip);
            Assert.That(music, Is.EqualTo(Path.Combine(root, "1", "music")));
            Assert.That(MusicBundle.Installed(root, m), Is.EqualTo(music));
            Assert.That(File.ReadAllText(Path.Combine(music, "hiphop", "a.ogg")), Is.EqualTo("OggS..."));
            Assert.That(Directory.GetFileSystemEntries(root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "1" }), "no download or temp folder left");
            // a second ask finds it: no download (the source is gone)
            File.Delete(zip);
            Assert.That(await Install(m, root, zip), Is.EqualTo(music));
        }

        [Test]
        public void ABadShaIsRefused()
        {
            var zip = Zip("bundle.zip");
            var m = Pin(zip);
            m.Sha256 = new string('0', 64);
            var e = Assert.ThrowsAsync<InvalidDataException>(() => Install(m, root, zip));
            StringAssert.Contains("sha256", e.Message);
            Assert.That(MusicBundle.Installed(root, m), Is.Null);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty, "nothing installed and nothing left over");
        }

        [Test]
        public async Task ANewVersionRemovesTheOld()
        {
            var one = Pin(Zip("one.zip"));
            await Install(one, root, Path.Combine(tmp, "one.zip"));
            Directory.CreateDirectory(Path.Combine(root, ".2.incoming", "music")); // a killed install's leftover
            var two = Pin(Zip("two.zip", ("music/playlist.json", "{}"), ("music/hiphop/b.ogg", "OggS b")), 2);
            var music = await Install(two, root, Path.Combine(tmp, "two.zip"));
            Assert.That(music, Is.EqualTo(Path.Combine(root, "2", "music")));
            Assert.That(Directory.GetFileSystemEntries(root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "2" }));
            Assert.That(MusicBundle.Installed(root, one), Is.Null);
        }

        [Test]
        public async Task AFolderWithoutItsMarkerIsNotInstalled()
        {
            var zip = Zip("bundle.zip");
            var m = Pin(zip);
            var music = await Install(m, root, zip);
            File.Delete(Path.Combine(root, "1", MusicBundle.MARKER));
            Assert.That(MusicBundle.Installed(root, m), Is.Null, "no marker: a half-made folder");
            Assert.That(await Install(m, root, zip), Is.EqualTo(music), "installed again over it");
            Assert.That(MusicBundle.Installed(root, m), Is.EqualTo(music));
            File.Delete(Path.Combine(music, "playlist.json"));
            Assert.That(MusicBundle.Installed(root, m), Is.Null, "a marker but no playlist.json");
        }

        [Test]
        public void AZipWithoutAPlaylistIsRefused()
        {
            var zip = Zip("bundle.zip", ("hiphop/a.ogg", "OggS"));
            var e = Assert.ThrowsAsync<InvalidDataException>(() => Install(Pin(zip), root, zip));
            StringAssert.Contains("music/playlist.json", e.Message);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty);
        }

        [Test]
        public void AnUnsafePathIsRefused()
        {
            var zip = Zip("bundle.zip", ("music/playlist.json", "{}"), ("../escape.txt", "x"));
            var e = Assert.ThrowsAsync<InvalidDataException>(() => Install(Pin(zip), root, zip));
            StringAssert.StartsWith("unsafe path", e.Message);
            Assert.That(File.Exists(Path.Combine(tmp, "user", "escape.txt")), Is.False);
        }

        [Test]
        public void TheManifestReads()
        {
            var f = Path.Combine(tmp, "music-bundle.json");
            File.WriteAllText(f, "{ \"version\": 3, \"url\": \"https://x.test/m.zip\", \"sha256\": \"ab\", \"bytes\": 173416133 }");
            var m = MusicManifest.Read(f);
            Assert.That((m.Version, m.Url, m.Sha256, m.Bytes), Is.EqualTo((3, "https://x.test/m.zip", "ab", 173416133L)));
            Assert.That(MusicManifest.Read(Path.Combine(tmp, "none.json")), Is.Null);
        }

        /// <summary>the job the menu and Settings poll: done, or error with the reason</summary>
        [Test]
        public async Task TheJobSaysHowItWent()
        {
            var zip = Zip("bundle.zip");
            var ok = MusicBundle.Download(Pin(zip), root, zip, Http);
            await ok.task;
            Assert.That((ok.phase, ok.error), Is.EqualTo(("done", (string)null)));
            var bad = Pin(zip, 2);
            bad.Sha256 = new string('1', 64);
            var j = MusicBundle.Download(bad, root, zip, Http);
            await j.task;
            Assert.That(j.phase, Is.EqualTo("error"));
            StringAssert.Contains("sha256", j.error);
            Assert.That(MusicBundle.Installed(root, Pin(zip)), Is.Not.Null, "a failed new version leaves the old one");
        }
    }
}
