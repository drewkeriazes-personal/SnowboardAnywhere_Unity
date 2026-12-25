using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>The watcher and the labels: the watcher cases of TS tools/buildprogresscheck.mjs.</summary>
    public class BuildWatchTests
    {
        static string Info(string slug, long run, string state, string extra = "", string at = "2026-11-13T07:10:00Z") =>
            WatchRig.Info(slug, run, state, extra, at);

        [Test]
        public void AGuestAndAPlayerAskNothing()
        {
            foreach (var role in new Role?[] { null, Role.Player })
            {
                var rig = new WatchRig(role);
                rig.service.Builds();
                rig.watch.Start();
                Assert.That(rig.service.asked, Is.Empty);
                Assert.That(rig.watch.Active, Is.False);
                Assert.That(rig.timers, Is.Empty);
            }
        }

        [Test]
        public void AMaintainerAsksOnStartWithTheBearerTokenAndPollsWhileABuildIsOpen()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("brandywine", 1, "queued"));
            rig.watch.Start();
            var a = rig.service.asked.Single();
            Assert.That((a.Method, a.Url, a.Auth), Is.EqualTo(("GET", "http://buildit.test/api/resorts/builds", "Bearer tok")));
            Assert.That(rig.timers.Single().wait, Is.EqualTo(TimeSpan.FromSeconds(15)));
            Assert.That(rig.changes, Is.EqualTo(new[] { "brandywine:->queued" }));
            Assert.That(rig.watch.Builds.Single().State, Is.EqualTo(BuildState.Queued));
        }

        [Test]
        public void ChangesOnlyWhenAStateOrStageMovesAndItStopsWhenNothingIsOpen()
        {
            var rig = new WatchRig();
            string pr = ",\"prUrl\":\"https://github.com/x/pull/9\"";
            rig.service.Builds(Info("brandywine", 1, "queued"))
                .Builds(Info("brandywine", 1, "building", ",\"stage\":\"fetch\""))
                .Builds(Info("brandywine", 1, "building", ",\"stage\":\"fetch\""))
                .Builds(Info("brandywine", 1, "publishing", pr))
                .Builds(Info("brandywine", 1, "published", pr + ",\"doneAt\":\"2026-11-13T07:30:00Z\""));
            rig.watch.Start();
            for (int i = 0; i < 4; i++) rig.Tick();
            Assert.That(rig.changes, Is.EqualTo(new[]
            {
                "brandywine:->queued", "brandywine:queued>building:fetch", "brandywine:building>publishing",
                    "brandywine:publishing>published",
            }));
            Assert.That(rig.timers, Is.Empty, "no build open: it stops asking");
            Assert.That(rig.service.asked.Count, Is.EqualTo(5));
            Assert.That(rig.watch.Builds.Single().LinkHref, Is.EqualTo("https://github.com/x/pull/9"));

            rig.watch.Expect("snowy-peak");
            Assert.That(rig.service.asked.Count, Is.EqualTo(6), "Expect asks at once");
            Assert.That(rig.timers.Count, Is.EqualTo(1), "and keeps asking until the run shows up");
            rig.now += TimeSpan.FromMinutes(4);
            rig.Tick();
            Assert.That(rig.timers, Is.Empty, "a run that never shows up is given up after 3 minutes");
        }

        [Test]
        public void AnExpectedBuildStopsThePollOnceItsRunIsListed()
        {
            var rig = new WatchRig();
            rig.service.Builds()
                .Builds()
                // GitHub's clock a minute behind this PC's: still the run of the Build it at 07:20
                .Builds(Info("snowy-peak", 3, "failed", ",\"doneAt\":\"2026-11-13T07:19:30Z\"", at: "2026-11-13T07:19:00Z"));
            rig.watch.Start();
            rig.watch.Expect("snowy-peak");
            Assert.That(rig.timers.Count, Is.EqualTo(1));
            rig.Tick();
            Assert.That(rig.timers, Is.Empty, "listed and finished: nothing left to ask for");
        }

        [Test]
        public void AnOlderRunOfTheSlugIsNotTheExpectedOne()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("snowy-peak", 2, "failed", ",\"doneAt\":\"2026-11-13T07:12:00Z\"", at: "2026-11-13T07:10:00Z"));
            rig.watch.Start();
            rig.watch.Expect("snowy-peak");
            Assert.That(rig.timers.Count, Is.EqualTo(1), "a run from 10 minutes before the Build it: keep asking");
        }

        [Test]
        public void ABuildAlreadyPublishedIsListedAndNothingPolls()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("vail", 2, "published",
                ",\"prUrl\":\"https://github.com/x/pull/2\",\"doneAt\":\"2026-11-13T07:15:00Z\""));
            rig.watch.Start();
            Assert.That(rig.changes, Is.EqualTo(new[] { "vail:->published" }));
            Assert.That(rig.timers, Is.Empty);
        }

        [Test]
        public void AnAddressWithoutTheRouteTurnsItOff()
        {
            var answers = new Action<FakeService>[]
            {
                s => s.Text("Not found", 404, "text/plain"),
                s => s.Text("", 405, "text/plain"),
                s => s.Json("{\"error\":\"not found\"}", 404),
            };
            foreach (var answer in answers)
            {
                var rig = new WatchRig();
                answer(rig.service);
                rig.watch.Start();
                rig.watch.Refresh();
                Assert.That(rig.service.asked.Count, Is.EqualTo(1));
                Assert.That(rig.watch.Active, Is.False);
                Assert.That(rig.timers, Is.Empty);
            }
        }

        [Test]
        public void AFailureIsAskedAgainInAMinute()
        {
            var rig = new WatchRig();
            rig.service.Json("{\"error\":\"gh: HTTP 502\"}", 502).Builds();
            rig.watch.Start();
            Assert.That(rig.watch.LastError, Is.EqualTo("gh: HTTP 502"));
            Assert.That(rig.Tick(), Is.EqualTo(TimeSpan.FromSeconds(60)));
            Assert.That(rig.watch.LastError, Is.EqualTo(""));
            Assert.That(rig.timers, Is.Empty, "and it settles once it works");

            var down = new WatchRig();
            down.service.Down();
            down.watch.Start();
            Assert.That(down.timers.Single().wait, Is.EqualTo(TimeSpan.FromSeconds(60)), "no service running: asked again in a minute");
            Assert.That(down.watch.LastError, Is.EqualTo("connection refused"));
            Assert.That(down.watch.Active, Is.True);
        }

        /// <summary>the first ask failed: the watch is still on, asks again in a minute and then shows the build</summary>
        static void AssertRecovers(WatchRig rig, string error)
        {
            Assert.That(rig.watch.LastError, Does.Contain(error));
            Assert.That(rig.watch.Active, Is.True);
            Assert.That(rig.Tick(), Is.EqualTo(BuildWatch.Retry));
            Assert.That(rig.watch.Builds.Single().Slug, Is.EqualTo("vail"));
            Assert.That(rig.watch.LastError, Is.EqualTo(""));
            Assert.That(rig.timers.Single().wait, Is.EqualTo(BuildWatch.Poll));
        }

        [TestCase(502)]
        [TestCase(503)]
        [TestCase(200)]
        public void APageInPlaceOfTheAnswerIsAskedAgain(int status)
        {
            var rig = new WatchRig();
            rig.service.Text("<!doctype html><html></html>", status, "text/html").Builds(Info("vail", 1, "queued"));
            rig.watch.Start();
            AssertRecovers(rig, $"HTTP {status}");
            Assert.That(rig.logged, Is.Empty);
        }

        [Test]
        public void AThrowFromTheClientIsLoggedAndAskedAgain()
        {
            var rig = new WatchRig();
            rig.service.Throws().Builds(Info("vail", 1, "queued"));
            rig.watch.Start();
            Assert.That(rig.logged.Single(), Is.TypeOf<ObjectDisposedException>());
            AssertRecovers(rig, "HttpClient");
        }

        [Test]
        public void ATokenThatThrowsOrIsMissingIsAskedForAgain()
        {
            var threw = new WatchRig();
            threw.service.Builds(Info("vail", 1, "queued"));
            threw.account.TokenGate = new TaskCompletionSource<bool>();
            threw.account.TokenGate.SetException(new InvalidOperationException("no store"));
            threw.watch.Start();
            Assert.That(threw.logged.Single().Message, Is.EqualTo("no store"));
            threw.account.TokenGate = null;
            AssertRecovers(threw, "no store");

            var offline = new WatchRig();
            offline.service.Builds(Info("vail", 1, "queued"));
            offline.account.NoToken = true;
            offline.watch.Start();
            Assert.That(offline.service.asked, Is.Empty);
            offline.account.NoToken = false;
            AssertRecovers(offline, "no ID token");
            Assert.That(offline.logged, Is.Empty);
        }

        [Test]
        public void AListenerThatThrowsStopsNeitherTheOthersNorThePoll()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("vail", 1, "queued"));
            rig.watch.Changed += (_, __) => throw new InvalidOperationException("bad listener");
            int heard = 0;
            rig.watch.Changed += (_, __) => heard++;
            rig.watch.Start();
            Assert.That(heard, Is.EqualTo(1));
            Assert.That(rig.logged.Single().Message, Is.EqualTo("bad listener"));
            Assert.That(rig.timers.Single().wait, Is.EqualTo(BuildWatch.Poll));
            Assert.That(rig.watch.LastError, Is.EqualTo(""));
            Assert.That(() => rig.account.Set(null), Throws.Nothing, "signing out tells the listeners outside a request");
            Assert.That(heard, Is.EqualTo(2));
        }

        [Test]
        public void ALateThrowForTheOldAccountLeavesTheNewOnesPollAlone()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("vail", 1, "queued"));
            var old = rig.account.TokenGate = new TaskCompletionSource<bool>();
            rig.watch.Start();
            rig.account.TokenGate = null;
            rig.account.Set(Role.Maintainer);
            old.SetException(new InvalidOperationException("late"));
            Assert.That(rig.logged.Single().Message, Is.EqualTo("late"));
            Assert.That(rig.timers.Single().wait, Is.EqualTo(BuildWatch.Poll));
            Assert.That(rig.watch.LastError, Is.EqualTo(""));
        }

        [Test]
        public void ABuildItAsksAgainWhenTheRequestAlreadyOutThrows()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("vail", 1, "queued"));
            var first = rig.account.TokenGate = new TaskCompletionSource<bool>();
            rig.watch.Start();
            rig.watch.Expect("vail");
            rig.account.TokenGate = null;
            first.SetException(new InvalidOperationException("no store"));
            Assert.That(rig.service.asked.Count, Is.EqualTo(1), "asked at once, not after the retry");
            Assert.That(rig.watch.Builds.Single().Slug, Is.EqualTo("vail"));
        }

        [Test]
        public void ARefusedSessionWaitsForTheAccount()
        {
            var rig = new WatchRig();
            rig.service.Json("{\"error\":\"only a maintainer can do this\"}", 403).Text("<html></html>", 403, "text/html");
            rig.watch.Start();
            Assert.That(rig.watch.LastError, Is.EqualTo("only a maintainer can do this"));
            Assert.That(rig.timers, Is.Empty);
            rig.watch.Refresh();
            Assert.That(rig.watch.LastError, Is.EqualTo("HTTP 403"), "a page says it as well as the service's JSON");
            Assert.That(rig.timers, Is.Empty);
        }

        [Test]
        public void SigningOutForgetsTheBuildsAndSigningBackInAsksAgain()
        {
            var rig = new WatchRig();
            rig.service.Builds(Info("brandywine", 1, "building", ",\"stage\":\"fetch\""));
            IReadOnlyList<BuildInfo> last = null;
            rig.watch.Changed += (all, _) => last = all;
            rig.watch.Start();
            rig.account.Set(null);
            Assert.That(rig.timers, Is.Empty);
            Assert.That(last, Is.Empty);
            Assert.That(rig.watch.Builds, Is.Empty);
            rig.account.Set(Role.Maintainer);
            Assert.That(rig.service.asked.Count, Is.EqualTo(2));
            Assert.That(rig.timers.Count, Is.EqualTo(1));
            rig.watch.Stop();
            Assert.That(rig.timers, Is.Empty, "Stop clears its timer");
            rig.account.Set(Role.Maintainer);
            Assert.That(rig.service.asked.Count, Is.EqualTo(2), "and it no longer follows the account");
        }

        [Test]
        public void AnAccountThatOpensLaterStartsTheWatch()
        {
            var rig = new WatchRig(null);
            rig.service.Builds();
            rig.watch.Start();
            rig.account.Set(Role.Maintainer);
            Assert.That(rig.service.asked.Count, Is.EqualTo(1));
        }

        [Test]
        public void EntriesTheGameCannotReadAreLeftOut()
        {
            var rig = new WatchRig();
            rig.service.Builds(
                Info("vail", 1, "queued"),
                Info("vail", 2, "exploded"),
                "{\"slug\":\"vail\",\"state\":\"queued\",\"url\":\"https://github.com/x/runs/3\",\"at\":\"2026-11-13T07:10:00Z\"}",
                "{\"slug\":\"vail\",\"runId\":4,\"state\":\"queued\",\"url\":\"file:///C:/Windows/System32/calc.exe\"," +
                "\"at\":\"2026-11-13T07:10:00Z\"}",
                Info("vail", 5, "publishing", ",\"prUrl\":\"calc.exe\""),
                "7");
            rig.watch.Start();
            Assert.That(rig.watch.Builds.Select(b => b.RunId), Is.EqualTo(new long[] { 1 }));
            Assert.That(rig.watch.Builds[0].At, Is.EqualTo("2026-11-13T07:10:00Z"), "a time stays the text the service sent");
        }

        static string Label(string state, string extra = "") =>
            Rest.Parse<BuildsAnswer>("{\"builds\":[" + Info("x", 1, state, extra) + "]}").Builds().Single().Label;

        [Test]
        public void Labels()
        {
            Assert.That(Label("queued"), Is.EqualTo("Queued"));
            Assert.That(Label("probe"), Is.EqualTo("Checking data hosts"));
            Assert.That(Label("building", ",\"stage\":\"fetch\""), Is.EqualTo("Building: fetch"));
            Assert.That(Label("building"), Is.EqualTo("Building: resolve"));
            Assert.That(Label("publishing"), Is.EqualTo("Publishing"));
            Assert.That(Label("published"), Is.EqualTo("Published"));
            Assert.That(Label("no-change"), Is.EqualTo("No change"));
            Assert.That(Label("failed", ",\"stage\":\"fetch\",\"why\":\"failure\""), Is.EqualTo("Failed at fetch"));
            Assert.That(Label("failed", ",\"stage\":\"queue\",\"why\":\"cancelled\""), Is.EqualTo("Cancelled while queued"));
            Assert.That(Label("failed", ",\"stage\":\"build\",\"why\":\"cancelled\""), Is.EqualTo("Cancelled"));
            Assert.That(Label("failed", ",\"why\":\"pr-closed\""), Is.EqualTo("Failed: publish PR closed"));
            Assert.That(Label("failed", ",\"stage\":\"probe\",\"why\":\"failure\""), Is.EqualTo("Failed checking data hosts"));
            Assert.That(Label("failed", ",\"stage\":\"queue\",\"why\":\"failure\""), Is.EqualTo("Failed while queued"));
            Assert.That(Label("failed"), Is.EqualTo("Failed"));
        }
    }
}
