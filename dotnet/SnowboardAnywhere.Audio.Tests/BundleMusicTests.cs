using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Music;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The music bundle's source (music/ at the repo root), and which folder plays: the player's own when it has music,
    /// else the installed bundle, else none (the jukebox). CI checks out LFS pointers, which is enough here: only names
    /// and text are read.
    /// </summary>
    public class BundleMusicTests
    {
        static string Bundle
        {
            get
            {
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "music");
                    if (File.Exists(Path.Combine(f, "playlist.json"))) return f;
                }
                throw new DirectoryNotFoundException("music/ at the repo root");
            }
        }

        string own;

        [SetUp]
        public void MakeOwn() => own = Path.Combine(Path.GetTempPath(), "sba-own-music-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void DropOwn() { if (Directory.Exists(own)) Directory.Delete(own, true); }

        [Test]
        public void PicksBundleWhenOwnIsMissing()
        {
            Assert.That(Playlists.Pick(own, Bundle), Is.EqualTo(Bundle));
            Assert.That(Playlists.Pick(null, Bundle), Is.EqualTo(Bundle));
        }

        [Test]
        public void PicksBundleWhenOwnIsEmpty()
        {
            Directory.CreateDirectory(Path.Combine(own, "hiphop"));
            File.WriteAllText(Path.Combine(own, "hiphop", "notes.txt"), "not audio");
            Assert.That(Playlists.Pick(own, Bundle), Is.EqualTo(Bundle));
        }

        [Test]
        public void PicksOwnWhenItHasMusic()
        {
            Directory.CreateDirectory(Path.Combine(own, "hiphop"));
            File.WriteAllBytes(Path.Combine(own, "hiphop", "mine.ogg"), new byte[16]);
            Assert.That(Playlists.Pick(own, Bundle), Is.EqualTo(own), "a subfolder of audio");
            Directory.Delete(Path.Combine(own, "hiphop"), true);
            File.WriteAllText(Path.Combine(own, "playlist.json"), "{ \"playlists\": { \"Mine\": [\"a.ogg\"] } }");
            Assert.That(Playlists.Pick(own, Bundle), Is.EqualTo(own), "a playlist.json");
        }

        [Test]
        public void PicksBundleWhenOwnPlaylistIsBroken()
        {
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "playlist.json"), "{ \"playlists\": ");
            Assert.That(Playlists.Pick(own, Bundle), Is.EqualTo(Bundle));
        }

        [Test]
        public void PicksBundleWhenNeitherHasMusic()
        {
            var none = own + "-shipped";
            Assert.That(Playlists.Pick(own, none), Is.EqualTo(none));
            Assert.That(Playlists.FromFolder(none), Is.Empty, "the jukebox plays");
            // the bundle not installed: MusicPlayer passes null, and no playlists load
            Assert.That(Playlists.FromFolder(Playlists.Pick(own, null)), Is.Empty, "no bundle: the jukebox");
        }

        /// <summary>every listed file is there and credited in playlist.json and CREDITS.md; every audio file is listed</summary>
        [Test]
        public void BundleMusicIsCredited()
        {
            var lists = Playlists.FromFolder(Bundle);
            Assert.That(lists.Select(l => l.name), Is.EquivalentTo(Playlists.STATIONS.Select(s => s.name)));
            var credits = File.ReadAllText(Path.Combine(Bundle, "CREDITS.md"));
            foreach (var (name, tracks) in lists)
                foreach (var t in tracks)
                {
                    Assert.That(File.Exists(Path.Combine(Bundle, t.file)), Is.True, t.file);
                    foreach (var (field, v) in new[] { ("title", t.title), ("artist", t.artist), ("license", t.license), ("url", t.url) })
                        Assert.That(v, Is.Not.Null.And.Not.Empty, $"{name}: {t.file} {field}");
                    Assert.That(credits, Does.Contain($"| {t.file} | {t.title} | {t.artist} | {t.license} | {t.url} |"), t.file);
                }
            var listed = lists.SelectMany(l => l.tracks.Select(t => t.file)).ToHashSet();
            var onDisk = Directory.GetFiles(Bundle, "*.ogg", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(Bundle, f).Replace('\\', '/')).Where(f => !f.StartsWith("jingles/"));
            Assert.That(onDisk.Where(f => !listed.Contains(f)), Is.Empty, "audio in no playlist");
            var hiphop = lists.Single(l => l.name == "Lofi hip-hop").tracks;
            Assert.That(hiphop.Count, Is.EqualTo(29));
            Assert.That(hiphop.Skip(17).Select(t => t.file), Has.All.StartWith("hiphop/").And.All.Matches<string>(f => f.EndsWith(".ogg")));
        }
    }
}
