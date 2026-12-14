using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App.Tests
{
    /// <summary>
    /// The music bundle end to end from a local zip (SBA_MUSIC_BUNDLE): with no music installed and an empty own folder
    /// (SBA_MUSIC), the menu offers the download; pressing it installs the zip into the user folder's music-bundle/1/, the
    /// stations reload onto its tracks and a toast says so, and the next start makes no offer. A zip that does not match the
    /// pinned sha256 shows the failed toast and installs nothing. Play mode; needs the synth pack (SBA_PACKS).
    /// </summary>
    public sealed class MusicBundleRideTests
    {
        const string Offer = "Music isn't installed";
        string tmp;
        readonly Dictionary<string, string> env = new Dictionary<string, string>();

        [SetUp]
        public void SetUp()
        {
            if (!File.Exists(Path.Combine(PackStream.DefaultPacksDir(), "synth", "meta.json"))) Assert.Ignore("no synth pack (set SBA_PACKS)");
            tmp = Path.Combine(Path.GetTempPath(), "sba-musicbundle-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(tmp, "own"));
            string zip = Path.Combine(tmp, "bundle.zip");
            foreach (var (k, v) in new[] { ("SBA_USER_DIR", Path.Combine(tmp, "user")), ("SBA_MUSIC", Path.Combine(tmp, "own")), ("SBA_MUSIC_BUNDLE", zip) })
            {
                env[k] = Environment.GetEnvironmentVariable(k);
                Environment.SetEnvironmentVariable(k, v);
            }
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(z.CreateEntry("music/playlist.json").Open()))
                    w.Write("{ \"playlists\": { \"Lofi hip-hop\": [ { \"file\": \"hiphop/tone.wav\", \"title\": \"Test Tone\", \"artist\": \"Nobody\" } ] } }");
                // real audio: the stations reload onto it and play it
                string tone = Path.Combine(tmp, "tone.wav");
                Audio.Tests.MusicPlayerTests.Tone(tone, 440, 2);
                z.CreateEntryFromFile(tone, "music/hiphop/tone.wav");
            }
            using var sha = SHA256.Create();
            var bytes = File.ReadAllBytes(zip);
            Audio.MusicPlayer.Pin = new MusicManifest
            {
                Version = 1, Url = "https://example.test/never-asked.zip", Bytes = bytes.Length,
                Sha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(),
            };
            App.TestProfile = true;
            App.NextPack = null;
            GameOptions.Current = GameOptions.Parse(new[] { "-pack", "synth" });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var kv in env) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            env.Clear();
            Audio.MusicPlayer.Pin = null;
            App.TestProfile = false;
            App.NextPack = null;
            GameOptions.Current = null;
            if (tmp != null) try { Directory.Delete(tmp, true); } catch (IOException) { }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheOfferInstallsTheBundle()
        {
            App app = null;
            yield return Boot(a => app = a);
            var toasts = Toasts();
            Assert.That(app.Scene.Music.queue.credits, Is.Empty, "no music installed: the jukebox");
            var offer = Toast(toasts, Offer);
            Assert.NotNull(offer, "the menu offers the music");
            var go = offer.Q<Button>(className: "rt-go");
            StringAssert.StartsWith("DOWNLOAD MUSIC (", go.text);
            Submit(go);
            yield return Until(() => Toast(toasts, "Music installed") != null, "the install's toast", 60);
            Assert.That(app.Scene.Music.queue.credits.Select(c => c.track.title), Is.EqualTo(new[] { "Test Tone" }), "the stations reload onto the bundle");
            Assert.That(File.Exists(Path.Combine(tmp, "user", "music-bundle", "1", "music", "playlist.json")), Is.True);
            StringAssert.StartsWith(Path.Combine(tmp, "user", "music-bundle"), app.Scene.Music.folder);

            yield return Boot(a => app = a); // the next start: installed, so no offer and the bundle plays at once
            Assert.Null(Toast(Toasts(), Offer));
            Assert.That(app.Scene.Music.queue.credits.Count(), Is.EqualTo(1));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ABadZipShowsTheFailure()
        {
            Audio.MusicPlayer.Pin.Sha256 = new string('0', 64);
            App app = null;
            yield return Boot(a => app = a);
            var toasts = Toasts();
            Submit(Toast(toasts, Offer).Q<Button>(className: "rt-go"));
            yield return Until(() => Toast(toasts, "The music download failed") != null, "the failed toast", 60);
            StringAssert.Contains("sha256", Toast(toasts, "The music download failed").Q<Label>(className: "rt-detail").text);
            Assert.That(Directory.Exists(Path.Combine(tmp, "user", "music-bundle", "1")), Is.False, "nothing installed");
            Assert.That(app.Scene.Music.queue.credits, Is.Empty);

            yield return Boot(a => app = a); // no answer yet: the offer comes back
            Assert.NotNull(Toast(Toasts(), Offer));
        }

        static VisualElement Toasts() => Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
            .Select(d => d.rootVisualElement?.Q("release-toasts")).First(t => t != null);

        static VisualElement Toast(VisualElement toasts, string title) =>
            toasts.Query(className: "rt").Where(t => t.Q<Label>(className: "rt-title")?.text == title).First();

        static IEnumerator Boot(Action<App> got)
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            var app = Object.FindAnyObjectByType<App>();
            Assert.NotNull(app, "Main.unity has an App");
            yield return Until(() => app.Menu != null && app.Menu.ready, "the menu goes live");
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

        static void Submit(Button b) { using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); } }
    }
}
