using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt.Tests
{
    /// <summary>The builds route over a fake gh answering with the recorded JSON: the route cases of TS
    /// tools/buildprogresscheck.mjs.</summary>
    public class BuildsRouteTests
    {
        const string BuildsPath = "/api/resorts/builds", BuildPath = "/api/resorts/build";
        const string Repo = "drewkeriazes-personal/MapPacker-SnowboardAnywhere";
        const string Brandywine = "{\"slug\":\"brandywine\",\"name\":\"Brandywine Ski Resort\",\"osm_id\":\"way/391698033\"}";
        static readonly JObject Fixture = Fixtures.BuildProgress();
        /// <summary>recorded 2026-11-13T07:19Z: two runs queued, one building, one failed checking data hosts</summary>
        static readonly JToken Recorded = Fixture["cases"][0];
        static readonly TimeSpan Cache = ResortService.BuildsCache;

        ServiceRig rig;

        [SetUp]
        public async Task SetUp()
        {
            rig = await ServiceRig.Start();
            rig.Now = BuildInfo.Time((string)Recorded["now"]).Value;
            Defaults();
        }

        [TearDown]
        public async Task TearDown() => await rig.DisposeAsync();

        void Defaults()
        {
            rig.Runner.On("run list", _ => FakeRunner.Ok(Rest.Write(Recorded["runs"])));
            rig.Runner.On("run view", args =>
                FakeRunner.Ok(Rest.Write(new JObject { ["jobs"] = Recorded["jobs"][args[2]] ?? new JArray() })));
            rig.Runner.On("pr list", _ => FakeRunner.Ok(Rest.Write(Fixture["prs"])));
            rig.Runner.On("workflow run", _ => FakeRunner.Ok(""));
        }

        /// <summary>a request once the cache has run out</summary>
        async Task<Answer> Fresh()
        {
            rig.Now += Cache;
            rig.Runner.Clear();
            return await rig.Get(BuildsPath);
        }

        static string Picked(JToken build) =>
            string.Join(" ", new[] { "slug", "runId", "state", "stage", "why", "prUrl", "doneAt" }.Where(k =>
                build[k] != null).Select(k => $"{k}={build[k]}"));

        [Test]
        public async Task TheGate()
        {
            Assert.That((await rig.Get(BuildsPath, token: null)).Status, Is.EqualTo(401));
            Assert.That((await rig.Get(BuildsPath, FakeVerifier.Player)).Status, Is.EqualTo(403));
            Assert.That((await rig.Get(BuildsPath, origin: "https://evil.example")).Status, Is.EqualTo(403));
            Assert.That(rig.Runner.Calls, Is.Empty, "nothing ran for a refused request");
        }

        [Test]
        public async Task TheMaintainerGetsTheRecordedRunsStatesFromGh()
        {
            var r = await rig.Get(BuildsPath);
            Assert.That(r.Status, Is.EqualTo(200));
            Assert.That(r.Json["builds"].Select(Picked), Is.EqualTo(Recorded["expect"].Select(Picked)));
            Assert.That((string)r.Json["checkedAt"], Is.EqualTo("2026-11-13T07:19:02.000Z"));
            Assert.That((r.ContentType, r.CacheControl), Is.EqualTo(("application/json", "no-store")));
            var calls = rig.Runner.Snapshot();
            Assert.That(calls.Single(c => c.Kind == "run list").Args, Is.EqualTo(new[]
            {
                "run", "list", "--workflow", "build-pack.yml", "-R", Repo, "--created", ">=2026-11-11", "-L", "50",
                "--json", "databaseId,displayTitle,status,conclusion,createdAt,updatedAt,url",
            }), "build-pack.yml in MapPacker, created in the last 2 days");
            var views = calls.Where(c => c.Kind == "run view").ToList();
            Assert.That(views.Select(c => c.Args[2]).OrderBy(id => id), Is.EqualTo(new[] { "43377668210", "43380711559", "43381144237",
                "43383442356" }),
                "the jobs of the runs not finished and of the failed one");
            Assert.That(views.Select(c => string.Join(" ", c.Args.Skip(3))).Distinct(), Is.EqualTo(new[] { $"-R {Repo} --json jobs" }));
            Assert.That(calls.Single(c => c.Kind == "pr list").Args, Is.EqualTo(new[]
            {
                "pr", "list", "-R", Repo, "--label", "publish", "--state", "all", "-L", "50",
                "--json", "number,url,state,headRefName,createdAt,mergedAt,closedAt",
            }));
            Assert.That(calls.All(c => c.Command == "gh" && c.Timeout == TimeSpan.FromSeconds(60)), "every gh call has a time limit");

            // what the game reads from it: the same states
            var client = new BuildItClient(new HttpClient(), rig.Url);
            var builds = (await client.Builds(FakeVerifier.Drew)).Body.Builds();
            Assert.That(builds.Select(b => b.Label), Is.EqualTo(new[] { "Queued", "Building: build", "Failed checking data hosts",
                "Queued" }));
        }

        [Test]
        public async Task OneAnswerServesEveryRequestForTenSeconds()
        {
            await rig.Get(BuildsPath);
            rig.Runner.Clear();
            await Task.WhenAll(rig.Get(BuildsPath), rig.Get(BuildsPath), rig.Get(BuildsPath));
            Assert.That(rig.Runner.Calls, Is.Empty, "three requests inside 10 s cost no gh call");
            await Fresh();
            Assert.That(rig.Runner.Kinds.Count(k => k == "run view"), Is.EqualTo(3),
                "the failed run's jobs are not asked twice: a finished run never changes");
            Assert.That(rig.Runner.Kinds, Does.Contain("run list").And.Contain("pr list"));
        }

        [Test]
        public async Task RequestsWhileGhIsAnsweringShareOneSetOfCalls()
        {
            var release = new TaskCompletionSource<bool>();
            string runs = Rest.Write(Recorded["runs"]);
            rig.Runner.Gh["run list"] = async _ => { await release.Task; return FakeRunner.Ok(runs); };
            var both = Task.WhenAll(rig.Get(BuildsPath), rig.Get(BuildsPath));
            while (rig.Runner.Kinds.Count(k => k == "run list") == 0) await Task.Yield();
            Assert.That(both.IsCompleted, Is.False);
            release.SetResult(true);
            var answers = await both;
            Assert.That(answers.Select(a => a.Status), Is.EqualTo(new[] { 200, 200 }));
            Assert.That(rig.Runner.Kinds.Count(k => k == "run list"), Is.EqualTo(1));
        }

        [Test]
        public async Task AViewThatFailsKeepsTheRunsLastJobs()
        {
            await rig.Get(BuildsPath);
            rig.Runner.On("run view", _ => FakeRunner.Fail("HTTP 502"));
            var r = await Fresh();
            Assert.That(r.Status, Is.EqualTo(200));
            Assert.That((string)r.Json["builds"].Single(b => (long)b["runId"] == 43381144237)["stage"], Is.EqualTo("build"));
        }

        [Test]
        public async Task GhFailuresSayWhy()
        {
            rig.Runner.On("run list", _ => FakeRunner.Missing("gh"));
            var r = await Fresh();
            Assert.That(r.Status, Is.EqualTo(503));
            Assert.That(r.Error, Does.Contain("gh"));

            rig.Runner.On("run list", _ => FakeRunner.Fail("gh: To get started with GitHub CLI, please run:  gh auth login\n"));
            r = await Fresh();
            Assert.That(r.Status, Is.EqualTo(502));
            Assert.That(r.Error, Does.Contain("gh auth login"));

            rig.Runner.On("run list", _ => FakeRunner.Ok("not json"));
            r = await Fresh();
            Assert.That(r.Status, Is.EqualTo(502));
            Assert.That(rig.Runner.Kinds, Is.EqualTo(new[] { "run list" }), "nothing more asked");

            Defaults();
            rig.Runner.On("pr list", _ => FakeRunner.Fail("HTTP 403: rate limit\n"));
            r = await Fresh();
            Assert.That(r.Status, Is.EqualTo(502));
            Assert.That(r.Error, Does.Contain("rate limit"));

            Defaults();
            Assert.That((await Fresh()).Status, Is.EqualTo(200), "it works again once gh does");
        }

        [Test]
        public async Task BuildItDropsTheCacheAndABuildThatEndedCanBeStartedAgain()
        {
            await rig.Get(BuildsPath);
            Assert.That((await rig.Post(BuildPath, Brandywine)).Status, Is.EqualTo(202));
            Assert.That((await rig.Post(BuildPath, Brandywine)).Status, Is.EqualTo(409), "again at once, the run still going");
            var started = rig.Now;
            var failedRun = new JObject
            {
                ["conclusion"] = "failure", ["createdAt"] = BuildProgress.Iso(started.ToUnixTimeMilliseconds() + 5_000),
                    ["databaseId"] = 9999,
                ["displayTitle"] = "Build pack brandywine", ["status"] = "completed",
                ["updatedAt"] = BuildProgress.Iso(started.ToUnixTimeMilliseconds() + 60_000), ["url"] = "https://github.com/x/runs/9999",
            };
            string runs = Rest.Write(new JArray(new[] { failedRun }.Concat(Recorded["runs"])));
            string failedJobs = "{\"jobs\":[{\"name\":\"queue\",\"status\":\"completed\",\"conclusion\":\"success\",\"steps\":[]}," +
                "{\"name\":\"probe\",\"status\":\"completed\",\"conclusion\":\"failure\",\"steps\":[]}]}";
            rig.Runner.On("run list", _ => FakeRunner.Ok(runs));
            rig.Runner.On("run view", args => FakeRunner.Ok(args[2] == "9999" ? failedJobs
                : Rest.Write(new JObject { ["jobs"] = Recorded["jobs"][args[2]] ?? new JArray() })));
            rig.Runner.Clear();
            // inside the 10 s cache of the first answer, had the start not dropped it
            rig.Now += TimeSpan.FromSeconds(5);
            var r = await rig.Get(BuildsPath);
            Assert.That(rig.Runner.Kinds, Does.Contain("run list"), "the start dropped the cache: gh is asked at once");
            rig.Now += TimeSpan.FromSeconds(85);
            r = await Fresh();
            var first = r.Json["builds"][0];
            Assert.That(((string)first["slug"], (string)first["state"], (string)first["stage"]), Is.EqualTo(("brandywine", "failed",
                "probe")));
            Assert.That((await rig.Post(BuildPath, Brandywine)).Status, Is.EqualTo(202),
                "Build it again after that build failed, inside 10 minutes");
        }
    }

    /// <summary>The claim rules the real verifier applies to a verified token (TS tools/accounts/verifier.mjs).</summary>
    public class TokenClaimsTests
    {
        static VerifiedAccount Account(string claims) => TokenClaims.Account("u1", JObject.Parse(claims));

        [Test]
        public void MaintainerOnlyForThatExactStringAndANumberOnlyForAnIntegerZeroOrMore()
        {
            Assert.That(Account("{\"role\":\"maintainer\",\"player\":1}").Role, Is.EqualTo(Role.Maintainer));
            Assert.That(Account("{\"role\":\"Maintainer\"}").Role, Is.EqualTo(Role.Player));
            Assert.That(Account("{\"role\":true}").Role, Is.EqualTo(Role.Player));
            Assert.That(Account("{}").Role, Is.EqualTo(Role.Player));
            Assert.That(Account("{\"player\":0}").Player, Is.EqualTo(0));
            Assert.That(Account("{\"player\":7.0}").Player, Is.EqualTo(7));
            Assert.That(Account("{\"player\":1.5}").Player, Is.Null);
            Assert.That(Account("{\"player\":-1}").Player, Is.Null);
            Assert.That(Account("{\"player\":\"2\"}").Player, Is.Null);
            Assert.That(Account("{}").Player, Is.Null);
            Assert.That(Account("{}").Uid, Is.EqualTo("u1"));
        }

        [Test]
        public void AnUnverifiedPasswordOnlyAccountIsHeld()
        {
            static bool Held(string claims) => TokenClaims.HeldForVerification(JObject.Parse(claims));
            Assert.That(Held("{\"email_verified\":false,\"firebase\":{\"identities\":{\"email\":[\"a@b.test\"]}}}"), Is.True);
            Assert.That(Held("{\"firebase\":{\"identities\":{\"email\":[\"a@b.test\"]}}}"), Is.True);
            Assert.That(Held("{\"email_verified\":true,\"firebase\":{\"identities\":{\"email\":[\"a@b.test\"]}}}"), Is.False);
            Assert.That(Held("{\"email_verified\":false,\"firebase\":{\"identities\":{\"email\":[\"a@b.test\"],\"github.com\":[\"1\"]}}}"),
                Is.False);
            Assert.That(Held("{\"email_verified\":false,\"firebase\":{\"identities\":{}}}"), Is.False);
            Assert.That(Held("{\"email_verified\":false}"), Is.False);
        }

        [Test]
        public void TheRealVerifierRefusesWithoutAKeyAndNamesItsFile()
        {
            Assert.That(FirebaseVerifier.DefaultKeyPath(_ => "D:/keys/k.json"), Is.EqualTo("D:/keys/k.json"));
            Assert.That(FirebaseVerifier.DefaultKeyPath(_ => " "),
                Does.EndWith("firebase-admin-key.json").And.Contain(".snowboardanywhere"));
            var verifier = new FirebaseVerifier(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sba-no-such-key.json"));
            Assert.That(verifier.Configured, Is.False);
            Assert.ThrowsAsync<InvalidOperationException>(() => verifier.Verify("some-token"));
            Assert.ThrowsAsync<ArgumentException>(() => verifier.Verify(""));
        }
    }
}
