using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Packs.SelfUpdate;

namespace SnowboardAnywhere.Packs.Tests.SelfUpdate
{
    /// <summary>One launch's update over a pretend GitHub: what gets through, and that anything else opens the installed game.</summary>
    public class UpdateRunTests
    {
        const string Repo = "drewkeriazes-personal/SnowboardAnywhere_Unity";
        const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
        const string Files = "https://github.com/" + Repo + "/releases/download/0.4.5/";
        const string Assets = "https://release-assets.githubusercontent.com/";
        static readonly string ZipName = FakeGame.Top(FakeGame.NewVersion) + ".zip";

        FakeGame _game;
        FakeHttp _http;
        byte[] _zip;
        UpdateRun _run;

        [SetUp]
        public void Make()
        {
            _game = new FakeGame();
            _http = new FakeHttp();
            _zip = FakeGame.Zip();
            _http.Text(Latest, Answer("0.4.5"));
            _http.Text(Files + "SHA256SUMS.txt", $"{FakePack.Sha(_zip)}  {ZipName}\n"
                + $"{new string('1', 64)}  SnowboardAnywhere-Unity-0.4.5-mac.zip\n");
            Redirect(Files + ZipName, Assets + "zip?sig=1");
            _http.Bytes(Assets + "zip?sig=1", _zip);
        }

        [TearDown]
        public void Drop()
        {
            _run?.Dispose(); // lets go of the update folder, as the game's exit does
            _run = null;
            _game.Dispose();
        }

        static string Answer(string tag) => $"{{\"tag_name\":\"{tag}\",\"assets\":["
            + $"{{\"name\":\"SnowboardAnywhere-Unity-{tag}-win.zip\",\"size\":1000,"
            + "\"browser_download_url\":\"https://example.test/never.zip\"}]}";

        void Redirect(string from, string to) => _http.routes[from] = () =>
        {
            var answer = new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("") };
            answer.Headers.Location = new Uri(to);
            return answer;
        };

        UpdateRun Run(string installed = FakeGame.OldVersion) =>
            _run = new UpdateRun(WindowsInstall.Find(_game.Install),
                ReleaseFeed.GitHub("win", _http), installed);

        async Task<UpdateRun> Ran(string installed = FakeGame.OldVersion)
        {
            var run = Run(installed);
            await run.Start();
            return run;
        }

        async Task PlaysTheOldOne(string why)
        {
            var run = await Ran();
            Assert.That(run.Step, Is.EqualTo(UpdateStep.Playing));
            Assert.That(run.Failure, Does.Contain(why));
            Assert.That(Directory.Exists(_game.Folder.New), Is.False, "nothing was unpacked");
            Assert.That(Directory.GetFiles(_game.Folder.Dir, "*.zip*"), Is.Empty, "no part of a download is left");
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public async Task ANewerReleaseIsReadyToGoIn()
        {
            var run = await Ran();
            Assert.That((run.Step, run.Failure, run.Release.Version), Is.EqualTo((UpdateStep.Ready, (string)null, "0.4.5")));
            _game.AssertWhole(FakeGame.OldVersion, "until the restart");
            Assert.That(_game.Folder.TryLock(), Is.Null, "a second copy of the game leaves the folder alone");
            Assert.That(_http.asked, Has.None.Contains("example.test"));
            Assert.That(new InstallSwap(_game.Folder).Run(), Is.Null);
            _game.AssertWhole(FakeGame.NewVersion);
        }

        [TestCase("0.4.4")]
        [TestCase("0.4.3")]
        [TestCase("0.3.50")]
        [TestCase("v0.4.5")]
        [TestCase("0.4.5/../../evil")]
        [TestCase("0.4.5\\n")]
        [TestCase("")]
        public async Task AnythingButANewerVersionIsNoUpdate(string tag)
        {
            _http.Text(Latest, Answer(tag));
            var run = await Ran();
            Assert.That((run.Step, run.Failure, run.Release), Is.EqualTo((UpdateStep.Playing, (string)null, (NewRelease)null)));
            Assert.That(_http.asked, Is.EqualTo(new[] { Latest }));
            Assert.That(Directory.Exists(_game.Folder.Dir), Is.False);
        }

        [Test]
        public void VersionsCompareByNumber()
        {
            Assert.That(ReleaseFeed.IsNewer("0.4.10", "0.4.9"), Is.True);
            Assert.That(ReleaseFeed.IsNewer("0.10.0", "0.9.99"), Is.True);
            Assert.That(ReleaseFeed.IsNewer("0.4.5", "dev"), Is.False);
        }

        [Test]
        public async Task OfflineOpensTheGameQuietly()
        {
            _http.routes[Latest] = () => throw new HttpRequestException("No such host is known.");
            var run = await Ran();
            Assert.That((run.Step, run.Failure), Is.EqualTo((UpdateStep.Playing, (string)null)));
        }

        [TestCase("<html>", HttpStatusCode.OK)]
        [TestCase("", HttpStatusCode.Forbidden)]
        public async Task AnAnswerThatIsNoReleaseOpensTheGame(string body, HttpStatusCode code)
        {
            _http.routes[Latest] = () => new HttpResponseMessage(code) { Content = new StringContent(body) };
            var run = await Ran();
            Assert.That((run.Step, run.Failure), Is.EqualTo((UpdateStep.Playing, (string)null)));
        }

        [Test]
        public async Task AReleaseInAFailedAnswerIsNotTaken()
        {
            _http.routes[Latest] = () => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent(Answer("0.4.5")) };
            var run = await Ran();
            Assert.That((run.Step, run.Release), Is.EqualTo((UpdateStep.Playing, (NewRelease)null)));
        }

        [Test, Timeout(20000)]
        public async Task ASilentServerHoldsTheGameForTheCapOnly()
        {
            using var never = new ManualResetEventSlim();
            _http.routes[Latest] = () => { never.Wait(); return new HttpResponseMessage(HttpStatusCode.OK); };
            var run = Run();
            await run.Start(capMs: 100);
            never.Set();
            Assert.That((run.Step, run.Failure), Is.EqualTo((UpdateStep.Playing, (string)null)));
        }

        [Test]
        public Task AWrongHashIsNeverUnpacked()
        {
            _http.Bytes(Assets + "zip?sig=1", FakeGame.Zip(null, null, FakeGame.Top(FakeGame.NewVersion) + "/evil.dll"));
            return PlaysTheOldOne("sha256");
        }

        [Test]
        public Task HalfADownloadIsNeverUnpacked()
        {
            _http.Bytes(Assets + "zip?sig=1", _zip.AsSpan(0, _zip.Length / 2).ToArray());
            return PlaysTheOldOne("sha256");
        }

        [Test]
        public Task NoSumForTheZipIsRefused()
        {
            _http.Text(Files + "SHA256SUMS.txt", $"{FakePack.Sha(_zip)}  another.zip\n");
            return PlaysTheOldOne("no line for");
        }

        [TestCase("http://release-assets.githubusercontent.com/zip")]
        [TestCase("https://example.test/zip")]
        [TestCase("https://githubusercontent.com.example.test/zip")]
        public async Task ARedirectAwayFromGitHubIsNotFollowed(string to)
        {
            Redirect(Files + ZipName, to);
            _http.Bytes(to, _zip);
            await PlaysTheOldOne("not a release address");
            Assert.That(_http.asked, Has.None.EqualTo(to));
        }

        [Test]
        public Task ARedirectInCirclesEnds()
        {
            Redirect(Files + ZipName, Files + ZipName);
            return PlaysTheOldOne("redirects");
        }

        [Test, Timeout(20000)]
        public async Task PlayNowDropsTheDownload()
        {
            var slow = new SlowStream(_zip, 10);
            _http.routes[Assets + "zip?sig=1"] = () =>
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(slow) };
            var run = Run();
            var done = run.Start();
            await slow.reached.Task;
            Assert.That(run.Step, Is.EqualTo(UpdateStep.Downloading));
            run.PlayNow();
            await done;
            Assert.That((run.Step, run.Failure), Is.EqualTo((UpdateStep.Playing, (string)null)),
                "the player's choice is no failure to tell");
            _game.AssertWhole(FakeGame.OldVersion);
            using var free = _game.Folder.TryLock();
            Assert.That(free, Is.Not.Null);
        }

        [Test]
        public async Task AFailedUnpackGivesTheSpaceBack()
        {
            var files = FakeGame.Release(FakeGame.NewVersion);
            files.Remove("UnityPlayer.dll");
            byte[] zip = FakeGame.Zip(files);
            _http.Text(Files + "SHA256SUMS.txt", $"{FakePack.Sha(zip)}  {ZipName}\n");
            _http.Bytes(Assets + "zip?sig=1", zip);
            var run = await Ran();
            Assert.That(run.Failure, Does.Contain("not whole"));
            Assert.That(Directory.Exists(_game.Folder.New), Is.False);
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public async Task ASecondCopyLeavesTheFirstOnesUpdateAlone()
        {
            _game.Stage();
            using var first = _game.Folder.TryLock();
            var run = await Ran();
            Assert.That(run.Failure, Does.Contain("another copy"));
            Assert.That(File.Exists(_game.Folder.NewExe), Is.True);
        }

        [Test]
        public async Task AFailedSwapsZipIsNotDownloadedAgain()
        {
            Directory.CreateDirectory(_game.Folder.Dir);
            File.WriteAllBytes(Path.Combine(_game.Folder.Dir, ZipName), _zip);
            _game.Stage();
            UpdateRun.Tidy(_game.Folder, keepZip: true, tries: 1);
            Assert.That(Directory.Exists(_game.Folder.New), Is.False);
            Assert.That((await Ran()).Step, Is.EqualTo(UpdateStep.Ready));
            Assert.That(_http.asked, Has.None.EqualTo(Files + ZipName));
        }

        [Test]
        public async Task AKeptZipThatIsNotTheReleasesIsDownloaded()
        {
            Directory.CreateDirectory(_game.Folder.Dir);
            File.WriteAllText(Path.Combine(_game.Folder.Dir, ZipName), "half a zip");
            Assert.That((await Ran()).Step, Is.EqualTo(UpdateStep.Ready));
            Assert.That(_http.asked, Does.Contain(Files + ZipName));
        }

        [Test]
        public async Task AFolderThatCannotBeWrittenPlaysOn()
        {
            File.WriteAllText(_game.Folder.Dir, "a file where the folder goes: it can't be made");
            var run = await Ran();
            Assert.That(run.Step, Is.EqualTo(UpdateStep.Playing));
            Assert.That(run.Failure, Is.Not.Null);
            Assert.That(_http.asked, Has.None.EqualTo(Files + ZipName), "found out before the download");
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public async Task ARestartThatCannotStartPlaysOn()
        {
            var run = await Ran();
            File.Delete(_game.Folder.Helper);
            Assert.That(run.Restart(Array.Empty<string>()), Is.False);
            Assert.That(run.Step, Is.EqualTo(UpdateStep.Playing));
            Assert.That(run.Failure, Is.Not.Null);
            _game.AssertWhole(FakeGame.OldVersion);
        }

        [Test]
        public void TidyLeavesNothingBehindAndTouchesNothingElse()
        {
            _game.Stage();
            Assert.That(new InstallSwap(_game.Folder).Run(), Is.Null);
            UpdateRun.Tidy(_game.Folder, tries: 1);
            Assert.That(Directory.Exists(_game.Folder.Dir), Is.False);
            _game.AssertWhole(FakeGame.NewVersion);
        }
    }
}
