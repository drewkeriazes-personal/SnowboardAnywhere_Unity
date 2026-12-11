using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt.Tests
{
    /// <summary>
    /// The card's done-when with gh faked: a maintainer finds a resort in the game's picker rows, starts its build
    /// through the game's client and the running service, and the row goes from Queued to Published as the run does.
    /// </summary>
    public class EndToEndTests
    {
        sealed class Maintainer : IAccount
        {
            public AccountState State { get; } = AccountState.SignedIn(new Player { Uid = "u-drew", DisplayName = "Drew",
                Role = Role.Maintainer, Providers = new string[0] });
#pragma warning disable CS0067 // the account never changes in this test
            public event Action<AccountState> Changed;
#pragma warning restore CS0067
            public Task<string> IdToken() => Task.FromResult(FakeVerifier.Drew);
        }

        const string Search = "{\"query\":\"brandy\",\"matches\":[{\"openskidata_id\":\"bw\",\"osm_id\":\"way/391698033\"," +
            "\"name\":\"Brandywine Ski Resort\",\"region\":\"Ohio\",\"country\":\"US\",\"runs\":9,\"lifts\":5," +
            "\"status\":\"operating\",\"slug\":\"brandywine\",\"configured\":false}],\"skipped\":0}";
        const string RunUrl = "https://github.com/x/actions/runs/77", PrUrl = "https://github.com/x/pull/9";

        static string Job(string name, string status, string conclusion = "", params (string step, string status)[] steps) =>
            $"{{\"name\":\"{name}\",\"status\":\"{status}\",\"conclusion\":\"{conclusion}\",\"steps\":[" +
            string.Join(",", steps.Select(s =>
                $"{{\"name\":\"{s.step}\",\"status\":\"{s.status}\",\"conclusion\":\"{(s.status == "completed" ? "success" : "")}\"}}"))
                    + "]}";

        [Test]
        public async Task AMaintainerStartsABuildAndSeesQueuedToPublished()
        {
            await using var rig = await ServiceRig.Start();
            rig.Now = DateTimeOffset.Parse("2026-12-10T10:00:00Z");
            // GitHub, as gh would report it: no run until Build it, then whatever the test sets
            string run = null, jobs = "[]", prs = "[]";
            rig.Runner.Other = () => FakeRunner.Ok(Search);
            rig.Runner.On("run list", _ => FakeRunner.Ok(run == null ? "[]" : $"[{run}]"));
            rig.Runner.On("run view", _ => FakeRunner.Ok($"{{\"jobs\":{jobs}}}"));
            rig.Runner.On("pr list", _ => FakeRunner.Ok(prs));
            rig.Runner.On("workflow run", args =>
            {
                run = Run("in_progress");
                return FakeRunner.Ok("");
            });
            string Run(string status, string conclusion = "") =>
                $"{{\"databaseId\":77,\"displayTitle\":\"Build pack brandywine\",\"status\":\"{status}\",\"conclusion\":\"{conclusion}\"," +
                $"\"createdAt\":\"2026-12-10T10:00:05Z\",\"updatedAt\":\"2026-12-10T10:20:00Z\",\"url\":\"{RunUrl}\"}}";

            // the game's side, as App wires it: the account, the client, the watcher and the picker's rows
            var account = new Maintainer();
            var client = new BuildItClient(new HttpClient(), rig.Url);
            var timers = new List<Action>();
            var watch = new BuildWatch(account, client, () => rig.Now, (wait, then) =>
            {
                timers.Add(then);
                return () => timers.Remove(then);
            });
            var builds = new ResortBuilds(account, client, watch, () => rig.Now);
            var rows = new List<Row> { new Row { slug = "vail", name = "Vail", note = "here now", act = RowAct.load, on = true } };
            var finished = new List<BuildChange>();
            watch.Changed += (all, changes) => finished.AddRange(changes.Where(c => c.Build.IsDone));
            watch.Start();

            Row Brandywine() => builds.Shown(rows, "brandy").Single();
            // the watcher's next poll, 15 s on, past the service's 10 s cache
            async Task<Row> Poll()
            {
                rig.Now += BuildWatch.Poll;
                Assert.That(timers.Count, Is.EqualTo(1), "the watcher keeps asking while the build is open");
                var next = timers[0];
                timers.Clear();
                next();
                await watch.Refresh();
                return Brandywine();
            }

            await watch.Refresh();
            Assert.That(builds.QueryChanged("brandy"), Is.True);
            await builds.Search("brandy", () => rows.Select(r => r.slug));
            var row = Brandywine();
            Assert.That((row.name, row.detail, row.note, row.act), Is.EqualTo(("Brandywine Ski Resort", "Ohio, US, 9 runs, 5 lifts",
                "Build it", RowAct.build)));

            await builds.Build("brandywine");
            var start = rig.Runner.Snapshot().Single(c => c.Kind == "workflow run");
            Assert.That(start.Args.Skip(5), Is.EqualTo(new[]
            {
                "-f", "slug=brandywine", "-f", "name=Brandywine Ski Resort", "-f", "osm_id=way/391698033", "-f", "requested_by=u-drew",
            }));
            await watch.Refresh();
            var seen = new List<string> { Brandywine().note };

            jobs = $"[{Job("queue", "completed", "success")},{Job("probe", "in_progress")}]";
            seen.Add((await Poll()).note);
            jobs = $"[{Job("queue", "completed", "success")},{Job("probe", "completed", "success")}," +
                Job("build", "in_progress", "", ("resolve", "completed"), ("fetch", "in_progress")) + "]";
            seen.Add((await Poll()).note);
            run = Run("completed", "success");
            prs = $"[{{\"url\":\"{PrUrl}\",\"state\":\"OPEN\",\"headRefName\":\"publish/brandywine-v1\"," +
                "\"createdAt\":\"2026-12-10T10:19:00Z\",\"mergedAt\":null,\"closedAt\":null}]";
            row = await Poll();
            seen.Add(row.note);
            Assert.That((row.build.Href, row.build.Link), Is.EqualTo((PrUrl, "The publish PR on GitHub")));
            prs = prs.Replace("\"OPEN\"", "\"MERGED\"").Replace("\"mergedAt\":null", "\"mergedAt\":\"2026-12-10T10:21:00Z\"");
            seen.Add((await Poll()).note);

            Assert.That(seen, Is.EqualTo(new[] { "Queued", "Checking data hosts", "Building: fetch", "Publishing", "Published" }));
            Assert.That(timers, Is.Empty, "Published: nothing left to ask for");
            var done = finished.Single();
            Assert.That((done.Build.Slug, done.Build.State, done.Prev.State), Is.EqualTo(("brandywine", BuildState.Published,
                BuildState.Publishing)),
                "the change the release toasts download from");
        }
    }
}
