using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Music;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The music that ships in unity/Assets/StreamingAssets/music, and which folder plays: the player's own when it has
    /// music, else the shipped one. CI checks out LFS pointers, which is enough here: only names and text are read.
    /// </summary>
    public class ShippedMusicTests
    {
        static string Shipped
        {
            get
            {
                for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                {
                    var f = Path.Combine(d.FullName, "unity", "Assets", "StreamingAssets", "music");
                    if (Directory.Exists(f)) return f;
                }
                throw new DirectoryNotFoundException("unity/Assets/StreamingAssets/music");
            }
        }

        string own;

        [SetUp]
        public void MakeOwn() => own = Path.Combine(Path.GetTempPath(), "sba-own-music-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void DropOwn() { if (Directory.Exists(own)) Directory.Delete(own, true); }

        [Test]
        public void PicksShippedWhenOwnIsMissing()
        {
            Assert.That(Playlists.Pick(own, Shipped), Is.EqualTo(Shipped));
            Assert.That(Playlists.Pick(null, Shipped), Is.EqualTo(Shipped));
        }

        [Test]
        public void PicksShippedWhenOwnIsEmpty()
        {
            Directory.CreateDirectory(Path.Combine(own, "hiphop"));
            File.WriteAllText(Path.Combine(own, "hiphop", "notes.txt"), "not audio");
            Assert.That(Playlists.Pick(own, Shipped), Is.EqualTo(Shipped));
        }

        [Test]
        public void PicksOwnWhenItHasMusic()
        {
            Directory.CreateDirectory(Path.Combine(own, "hiphop"));
            File.WriteAllBytes(Path.Combine(own, "hiphop", "mine.ogg"), new byte[16]);
            Assert.That(Playlists.Pick(own, Shipped), Is.EqualTo(own), "a subfolder of audio");
            Directory.Delete(Path.Combine(own, "hiphop"), true);
            File.WriteAllText(Path.Combine(own, "playlist.json"), "{ \"playlists\": { \"Mine\": [\"a.ogg\"] } }");
            Assert.That(Playlists.Pick(own, Shipped), Is.EqualTo(own), "a playlist.json");
        }

        [Test]
        public void PicksShippedWhenOwnPlaylistIsBroken()
        {
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "playlist.json"), "{ \"playlists\": ");
            Assert.That(Playlists.Pick(own, Shipped), Is.EqualTo(Shipped));
        }

        [Test]
        public void PicksShippedWhenNeitherHasMusic()
        {
            var none = own + "-shipped";
            Assert.That(Playlists.Pick(own, none), Is.EqualTo(none));
            Assert.That(Playlists.FromFolder(none), Is.Empty, "the jukebox plays");
        }

        /// <summary>every listed file is there and credited in playlist.json and CREDITS.md; every audio file is listed</summary>
        [Test]
        public void ShippedMusicIsCredited()
        {
            var lists = Playlists.FromFolder(Shipped);
            Assert.That(lists.Select(l => l.name), Is.EquivalentTo(Playlists.STATIONS.Select(s => s.name)));
            var credits = File.ReadAllText(Path.Combine(Shipped, "CREDITS.md"));
            foreach (var (name, tracks) in lists)
                foreach (var t in tracks)
                {
                    Assert.That(File.Exists(Path.Combine(Shipped, t.file)), Is.True, t.file);
                    foreach (var (field, v) in new[] { ("title", t.title), ("artist", t.artist), ("license", t.license), ("url", t.url) })
                        Assert.That(v, Is.Not.Null.And.Not.Empty, $"{name}: {t.file} {field}");
                    Assert.That(credits, Does.Contain($"| {t.file} | {t.title} | {t.artist} | {t.license} | {t.url} |"), t.file);
                }
            var listed = lists.SelectMany(l => l.tracks.Select(t => t.file)).ToHashSet();
            var onDisk = Directory.GetFiles(Shipped, "*.ogg", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(Shipped, f).Replace('\\', '/')).Where(f => !f.StartsWith("jingles/"));
            Assert.That(onDisk.Where(f => !listed.Contains(f)), Is.Empty, "audio in no playlist");
            var hiphop = lists.Single(l => l.name == "Lofi hip-hop").tracks;
            Assert.That(hiphop.Count, Is.EqualTo(29));
            Assert.That(hiphop.Skip(17).Select(t => t.file), Has.All.StartWith("hiphop/").And.All.Matches<string>(f => f.EndsWith(".ogg")));
        }
    }
}
