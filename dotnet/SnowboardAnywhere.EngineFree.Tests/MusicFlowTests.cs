using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The music bundle's offer, download and toasts over a local zip (SBA_MUSIC_BUNDLE), with a fake host for the music
    /// and a view that records every toast put. The play mode MusicBundleRideTests keeps one boot for the wiring.
    /// </summary>
    public sealed class MusicFlowTests
    {
        const string Source = "SBA_MUSIC_BUNDLE";
        const int SettleMs = 30000;

        sealed class View : IToastView
        {
            public readonly List<ToastModel> Puts = new List<ToastModel>();
            public void Put(ToastModel m) => Puts.Add(m);
            public void Drop(string id) { }
            public ToastModel Last => Puts.LastOrDefault();
        }

        sealed class Host : IMusicHost
        {
            public MusicManifest Pin { get; set; }
            public string BundleRoot { get; set; }
            public int OwnPlaylists { get; set; }
            public int Reloads;
            public void Reload() => Reloads++;
        }

        /// <summary>serves `Body` for every request once the test opens the Gate, so a download stays running until then</summary>
        sealed class HeldHttp : HttpMessageHandler
        {
            public readonly TaskCompletionSource<bool> Gate =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public byte[] Body;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                await Gate.Task.ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Body) };
            }
        }

        static readonly HttpClient NoHttp = new HttpClient();
        string tmp, zip, sourceBefore;
        Host host;
        View view;
        MemorySaveStore saves;

        [SetUp]
        public void SetUp()
        {
            tmp = Path.Combine(Path.GetTempPath(), "sba-musicflow-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            zip = Path.Combine(tmp, "bundle.zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(z.CreateEntry("music/playlist.json").Open()))
                    w.Write("{ \"playlists\": { \"Lofi hip-hop\": [\"hiphop/a.ogg\"] } }");
                using (var w = new StreamWriter(z.CreateEntry("music/hiphop/a.ogg").Open())) w.Write("OggS...");
            }
            sourceBefore = Environment.GetEnvironmentVariable(Source);
            Environment.SetEnvironmentVariable(Source, zip);
            host = new Host { Pin = PinOf(zip), BundleRoot = Path.Combine(tmp, "user", MusicBundle.Folder) };
            view = new View();
            saves = new MemorySaveStore();
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(Source, sourceBefore);
            try { Directory.Delete(tmp, true); } catch (IOException) { }
        }

        static MusicManifest PinOf(string file)
        {
            using var sha = SHA256.Create();
            var bytes = File.ReadAllBytes(file);
            return new MusicManifest
            {
                Version = 1, Url = "https://example.test/music.zip", Bytes = bytes.Length,
                Sha256 = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(),
            };
        }

        MusicFlow Flow(HttpClient http = null) => new MusicFlow(saves, view, host, http ?? NoHttp);

        /// <summary>frames of no time until the job ends and its toast (ready or failed) is up; a frame of 0 s Puts no progress</summary>
        void Settle(MusicFlow flow)
        {
            bool ended = SpinWait.SpinUntil(() =>
            {
                flow.Frame(0);
                return view.Last?.kind == ToastKind.ready || view.Last?.kind == ToastKind.failed;
            }, SettleMs);
            Assert.True(ended, "the download ends");
        }

        string Size => $"{Math.Round(host.Pin.Bytes / 1048576.0)} MB";

        [Test]
        public void NoOfferWhenAnyGuardHolds()
        {
            host.OwnPlaylists = 1;
            Flow().Offer();
            Assert.That(view.Puts, Is.Empty, "the player's own folder has music");
            host.OwnPlaylists = 0;

            saves.setItem(MusicFlow.OfferSave, "declined");
            Flow().Offer();
            Assert.That(view.Puts, Is.Empty, "declined before");
            saves.removeItem(MusicFlow.OfferSave);

            var pin = host.Pin;
            host.Pin = null;
            var none = Flow();
            none.Offer();
            none.Download();
            none.Frame(1);
            Assert.That(view.Puts, Is.Empty, "no bundle in this build: no offer and no download");
            Assert.That(none.Status(), Is.EqualTo("No music bundle in this build"));
            host.Pin = pin;

            var flow = Flow();
            flow.Download();
            Settle(flow);
            view.Puts.Clear();
            Flow().Offer();
            Assert.That(view.Puts, Is.Empty, "installed");
            var again = Flow();
            again.Download();
            again.Frame(1);
            Assert.That(view.Puts, Is.Empty, "installed: Download starts nothing");
        }

        [Test]
        public void OfferAndDeclined()
        {
            Flow().Offer();
            var offer = view.Last;
            Assert.That(offer.id, Is.EqualTo(MusicFlow.ToastId));
            Assert.That(offer.kind, Is.EqualTo(ToastKind.update));
            Assert.That(offer.title, Is.EqualTo("Music isn't installed"));
            Assert.That(offer.actionLabel, Is.EqualTo($"Download music ({Size})"));
            Assert.That(offer.altLabel, Is.EqualTo("Not now"));

            offer.alt();
            Assert.That(saves.getItem(MusicFlow.OfferSave), Is.EqualTo("declined"));
            view.Puts.Clear();
            Flow().Offer();
            Assert.That(view.Puts, Is.Empty, "the next start: no offer");
        }

        [Test]
        public void TheOfferInstalls()
        {
            var flow = Flow();
            flow.Offer();
            view.Last.action();
            Settle(flow);
            var done = view.Last;
            Assert.That((done.id, done.kind, done.title), Is.EqualTo((MusicFlow.ToastId, ToastKind.ready, "Music installed")));
            Assert.That(done.action, Is.Null);
            Assert.That(host.Reloads, Is.EqualTo(1), "the music Reloads onto the bundle");
            Assert.That(saves.getItem(MusicFlow.OfferSave), Is.EqualTo("installed"));
            Assert.That(flow.Installed, Is.True);
            Assert.That(flow.Status(), Is.EqualTo("Installed (version 1)"));
            Assert.That(File.Exists(Path.Combine(host.BundleRoot, "1", "music", "playlist.json")), Is.True);

            int Puts = view.Puts.Count;
            flow.Frame(1);
            Assert.That(view.Puts.Count, Is.EqualTo(Puts), "the job is gone: Frame Puts nothing");
            Assert.That(host.Reloads, Is.EqualTo(1));
            Flow().Offer();
            Assert.That(view.Puts.Count, Is.EqualTo(Puts), "the next start: no offer");
        }

        [Test]
        public void AFailedOfferReturns()
        {
            host.Pin.Sha256 = new string('0', 64);
            var flow = Flow();
            flow.Offer();
            view.Last.action();
            Settle(flow);
            var failed = view.Last;
            Assert.That((failed.kind, failed.title), Is.EqualTo((ToastKind.failed, "The music download failed")));
            StringAssert.Contains("sha256", failed.detail);
            Assert.That(failed.actionLabel, Is.EqualTo("Try again"));
            Assert.That(flow.Status(), Is.EqualTo("Failed: " + failed.detail));
            Assert.That(host.Reloads, Is.Zero);
            Assert.That(saves.getItem(MusicFlow.OfferSave), Is.Null, "no answer yet");
            Assert.That(Directory.Exists(Path.Combine(host.BundleRoot, "1")), Is.False, "nothing installed");

            view.Puts.Clear();
            Flow().Offer();
            Assert.That(view.Last?.title, Is.EqualTo("Music isn't installed"), "the next start offers it again");

            view.Puts.Clear();
            failed.action();
            Assert.That(flow.Status(), Does.Not.StartWith("Failed"), "Try again clears the failure");
            Settle(flow);
            Assert.That(view.Last.kind, Is.EqualTo(ToastKind.failed), "and runs the download again");
        }

        [Test]
        public void TheStatusLine()
        {
            var flow = Flow();
            Assert.That(flow.Status(), Is.EqualTo($"Not installed ({Size})"));
            Assert.That(flow.DownloadAndStatus(),
                Does.StartWith("Downloading").Or.EqualTo("Unpacking...").Or.EqualTo("Installed (version 1)"),
                "Settings' Download starts it and shows its line");
            Settle(flow);
            Assert.That(flow.Status(), Is.EqualTo("Installed (version 1)"));
        }

        [Test]
        public void ProgressToastEveryQuarterSecond()
        {
            Environment.SetEnvironmentVariable(Source, null); // the pin's URL, held until the Gate opens
            var held = new HeldHttp { Body = File.ReadAllBytes(zip) };
            using var http = new HttpClient(held);
            var flow = Flow(http);
            flow.Download();
            Assert.That(flow.Status(), Is.EqualTo("Downloading..."));

            flow.Frame(0);
            Assert.That(view.Puts.Select(p => (p.kind, p.title, p.detail)),
                Is.EqualTo(new[] { (ToastKind.downloading, "Downloading music", "Downloading...") }),
                "the first frame shows the progress at once");
            flow.Frame(0.125f);
            Assert.That(view.Puts.Count, Is.EqualTo(1), "an eighth of a second: no refresh");
            flow.Download();
            flow.Frame(0);
            Assert.That(view.Puts.Count, Is.EqualTo(1), "a second Download while it runs starts nothing");
            flow.Frame(0.125f);
            Assert.That(view.Puts.Count, Is.EqualTo(2), "a quarter of a second: the refresh");
            Assert.That(view.Last.kind, Is.EqualTo(ToastKind.downloading));

            held.Gate.SetResult(true);
            Settle(flow);
            Assert.That(view.Puts.Select(p => p.kind), Is.EqualTo(new[] { ToastKind.downloading, ToastKind.downloading, ToastKind.ready }));
            Assert.That(host.Reloads, Is.EqualTo(1));
        }
    }
}
