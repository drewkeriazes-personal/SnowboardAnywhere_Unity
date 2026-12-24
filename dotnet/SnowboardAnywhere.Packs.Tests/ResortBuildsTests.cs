using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>The maintainer's search, Build it and rows: the row cases of TS tools/resortsearchcheck.mjs and
    /// buildprogresscheck.mjs.</summary>
    public class ResortBuildsTests
    {
        static readonly List<Row> Base = new List<Row>
        {
            new Row { slug = "vail", name = "Vail", note = "here now", act = RowAct.load, on = true },
            new Row { slug = "boston-mills", name = "Boston Mills", note = "Download (80 MB)", act = RowAct.get },
            new Row { slug = "solden", name = "Sölden", note = "", act = RowAct.load },
        };

        static string Match(string slug, string name) =>
            $"{{\"openskidata_id\":\"{slug}\",\"osm_id\":\"way/1\",\"name\":\"{name}\",\"region\":\"Ohio\",\"country\":\"US\"," +
            $"\"runs\":9,\"lifts\":9,\"status\":\"operating\",\"slug\":\"{slug}\",\"configured\":false,\"sold_with\":null}}";

        static string Found(params string[] matches) => "{\"query\":\"q\",\"matches\":[" + string.Join(",", matches) + "]}";

        static string Info(string slug, long run, string state, string extra = "", string at = "2026-11-13T07:10:00Z") =>
            WatchRig.Info(slug, run, state, extra, at);

        const string Unbuildable = "found that can't be built yet (no runs or lifts mapped, or no OpenStreetMap or Skimap.org id).";

        WatchRig rig;
        ResortBuilds builds;

        [SetUp]
        public void SetUp()
        {
            rig = new WatchRig();
            builds = new ResortBuilds(rig.account, rig.client, rig.watch, () => rig.now, rig.logged.Add);
        }

        static IEnumerable<string> Listed() => Base.Select(r => r.slug);

        string Show(string q) => string.Join(" | ", builds.Shown(Base, q).Select(r =>
            $"{r.slug}:{r.act}:{r.note}{(r.build == null ? "" : $"[{r.build.Label}|{r.build.Href}]")}"));

        /// <summary>the watcher's next answer</summary>
        void Progress(params string[] infos)
        {
            rig.service.Builds(infos);
            rig.watch.Start();
            rig.watch.Refresh();
        }

        [Test]
        public void TheFilterAloneForAnyQuery()
        {
            Assert.That(Show(""), Is.EqualTo("vail:load:here now | boston-mills:get:Download (80 MB) | solden:load:"));
            Assert.That(Show("bost"), Is.EqualTo("boston-mills:get:Download (80 MB)"));
            Assert.That(Show("SOLDEN"), Is.EqualTo("solden:load:"));
            Assert.That(Show("mills boston"), Is.EqualTo("boston-mills:get:Download (80 MB)"));
        }

        [Test]
        public async Task ANewMatchGetsBuildItAndAListedOneKeepsItsRow()
        {
            rig.service.Json(Found(Match("boston-mills", "Boston Mills Ski Resort"), Match("brandywine", "Brandywine Ski Resort")));
            int redraws = 0;
            builds.Changed += () => redraws++;
            Assert.That(builds.QueryChanged("boston"), Is.True);
            await builds.Search(" boston ", Listed);
            var a = rig.service.asked.Single();
            Assert.That((a.Method, a.Url, a.Auth), Is.EqualTo(("GET", "http://buildit.test/api/resorts/search?q=boston", "Bearer tok")));
            Assert.That(Show("boston"), Is.EqualTo("boston-mills:get:Download (80 MB) | brandywine:build:Build it"));
            var row = builds.Shown(Base, "boston").Last();
            Assert.That((row.name, row.detail), Is.EqualTo(("Brandywine Ski Resort", "Ohio, US, 9 runs, 9 lifts")));
            Assert.That(builds.Note, Is.EqualTo(""));
            Assert.That(redraws, Is.EqualTo(2), "Searching..., then the matches");
            Assert.That(Show("bosto"), Is.EqualTo("boston-mills:get:Download (80 MB)"), "the matches are for the query they answered");
        }

        [Test]
        public async Task TheNoteSaysWhatTheSearchFound()
        {
            rig.service.Json(Found(Match("vail", "Vail")))
                .Json("{\"matches\":[],\"closest\":[\"Vail\",\"Veil\"]}")
                .Json("{\"matches\":[],\"skipped\":2}")
                .Json("{\"matches\":[" + Match("brandywine", "Brandywine") + "],\"skipped\":1}")
                .Json("{\"error\":\"resort search needs the MapPacker clone: set SBA_MAPPACKER\"}", 503)
                .Json("{\"error\":\"only a maintainer can do this\"}", 403)
                .Down();
            await builds.Search("vail", Listed);
            Assert.That(builds.Note, Is.EqualTo("Every match is in the list already."));
            Assert.That(Show("vail"), Is.EqualTo("vail:load:here now"), "a match for a pack on disk is not offered to build");
            await builds.Search("vale", Listed);
            Assert.That(builds.Note, Is.EqualTo("No ski area by that name. Closest: Vail, Veil"));
            await builds.Search("zzz", Listed);
            Assert.That(builds.Note, Is.EqualTo(""));
            Assert.That(builds.SkippedLine("zzz"), Is.EqualTo($"2 ski areas {Unbuildable}"));
            await builds.Search("brandy", Listed);
            Assert.That(builds.SkippedLine("brandy"), Is.EqualTo($"1 more ski area {Unbuildable}"));
            Assert.That(builds.SkippedLine("other"), Is.EqualTo(""));
            await builds.Search("brandy", Listed);
            Assert.That(builds.Note, Is.EqualTo("Search is unavailable: resort search needs the MapPacker clone: set SBA_MAPPACKER"));
            await builds.Search("brandy", Listed);
            Assert.That(builds.Note, Is.EqualTo(""), "a refused session: the filtered list only");
            await builds.Search("brandy", Listed);
            Assert.That(builds.Note, Is.EqualTo(""), "no service: the filtered list only");
        }

        [Test]
        public async Task AGuestOrAPlayerNeverSearches()
        {
            rig.account.Set(Role.Player);
            Assert.That(builds.QueryChanged("boston"), Is.False);
            await builds.Search("boston", Listed);
            rig.account.Set(null);
            Assert.That(builds.QueryChanged("boston"), Is.False);
            await builds.Search("boston", Listed);
            Assert.That(rig.service.asked, Is.Empty);
            rig.account.Set(Role.Maintainer);
            Assert.That(builds.QueryChanged("bo"), Is.False, "3 characters at least");
            Assert.That(builds.QueryChanged(" bos "), Is.True);
        }

        [Test]
        public async Task AnAnswerForAnOlderQueryIsDropped()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine")));
            rig.account.TokenGate = new TaskCompletionSource<bool>();
            var search = builds.Search("brandy", Listed);
            // the field changed while the search was on its way
            builds.QueryChanged("brandyw");
            rig.account.TokenGate.SetResult(true);
            await search;
            Assert.That(rig.service.asked, Is.Empty);
            Assert.That(Show("brandy"), Is.EqualTo(""));
        }

        [Test]
        public async Task SigningOutDropsTheMatches()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine")));
            await builds.Search("brandy", Listed);
            rig.account.Set(null);
            builds.AccountChanged("brandy", Listed);
            Assert.That(Show("brandy"), Is.EqualTo(""));
            rig.account.Set(Role.Maintainer);
            builds.AccountChanged("brandy", Listed);
            Assert.That(Show("brandy"), Is.EqualTo("brandywine:build:Build it"), "signing back in searches again");
        }

        [Test]
        public async Task BuildItPostsTheMatchOnceAndTheRowFollowsTheRun()
        {
            rig.service.Builds()
                .Json(Found(Match("brandywine", "Brandywine Ski Resort")))
                .Json("{\"slug\":\"brandywine\"}", 202)
                .Builds()
                .Builds(Info("brandywine", 8, "queued", at: "2026-11-13T07:19:30Z"));
            rig.watch.Start();
            await builds.Search("brandy", Listed);
            await builds.Build("brandywine");
            var post = rig.service.asked.Single(a => a.Method == "POST");
            Assert.That((post.Url, post.Auth), Is.EqualTo(("http://buildit.test/api/resorts/build", "Bearer tok")));
            Assert.That(post.Body, Is.EqualTo("{\"slug\":\"brandywine\",\"name\":\"Brandywine Ski Resort\",\"osm_id\":\"way/1\"}"));
            Assert.That(Show("zzz"), Is.EqualTo("brandywine:none:Build started"),
                "it stays whatever the query, and can't be clicked again");
            Assert.That(rig.service.asked.Last().Url, Does.EndWith("/builds"), "the watcher was asked at once");
            rig.Tick();
            Assert.That(Show(""), Does.EndWith("brandywine:none:Queued[Queued|https://github.com/x/runs/8]"),
                "it gives way to its run once listed");
        }

        [Test]
        public async Task A409IsAStartedBuildAndAFailureCanBeTriedAgain()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine"), Match("snowy-peak", "Snowy Peak")))
                .Json("{\"error\":\"a build of brandywine was started 5 s ago\"}", 409)
                .Json("{\"error\":\"could not create workflow dispatch event: HTTP 422\"}", 502)
                .Json("{\"slug\":\"snowy-peak\"}", 202);
            await builds.Search("snow", Listed);
            await builds.Build("brandywine");
            Assert.That(Show(""), Does.Contain("brandywine:none:Build started"));
            await builds.Build("snowy-peak");
            Assert.That(Show(""), Does.EndWith("snowy-peak:build:Build failed"));
            Assert.That(builds.WhyFailed("snowy-peak"), Is.EqualTo("could not create workflow dispatch event: HTTP 422"));
            await builds.Build("snowy-peak");
            Assert.That(Show(""), Does.EndWith("snowy-peak:none:Build started"));
            Assert.That(builds.WhyFailed("snowy-peak"), Is.Null);
        }

        [Test]
        public async Task BuildItNeedsAMaintainerAndAService()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine"))).Down();
            await builds.Search("brandy", Listed);
            await builds.Build("brandywine");
            Assert.That(builds.WhyFailed("brandywine"), Is.EqualTo("connection refused"));
            rig.account.Set(Role.Player);
            await builds.Build("brandywine");
            Assert.That(builds.WhyFailed("brandywine"), Is.EqualTo("Sign in as a maintainer first."));
            Assert.That(rig.service.asked.Count, Is.EqualTo(2));
            await builds.Build("nowhere");
            Assert.That(Show(""), Does.Not.Contain("nowhere"));
        }

        [Test]
        public async Task AThrowFailsTheRowAndEndsTheSearchInsteadOfWaitingForGood()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine"))).Throws();
            await builds.Search("brandy", Listed);
            await builds.Build("brandywine");
            Assert.That(Show(""), Does.EndWith("brandywine:build:Build failed"), "and can be tried again");
            Assert.That(builds.WhyFailed("brandywine"), Does.Contain("HttpClient"));
            await builds.Search("brandy", Listed);
            Assert.That(builds.Note, Is.EqualTo(""), "not still Searching");
            Assert.That(rig.logged.Count, Is.EqualTo(2));

            rig.account.TokenGate = new TaskCompletionSource<bool>();
            rig.account.TokenGate.SetException(new InvalidOperationException("no store"));
            await builds.Build("brandywine");
            Assert.That(Show(""), Does.EndWith("brandywine:build:Build failed"));
            await builds.Search("brandy", Listed);
            Assert.That(builds.Note, Is.EqualTo(""));
            Assert.That(rig.logged.Count, Is.EqualTo(4));
        }

        [Test]
        public void ARebuiltResortKeepsItsRowAndShowsItsBuild()
        {
            Progress(Info("vail", 5, "building", ",\"stage\":\"report\""), Info("boston-mills", 9, "no-change",
                ",\"doneAt\":\"2026-11-13T07:15:00Z\""));
            Assert.That(Show(""), Is.EqualTo(
                "vail:load:here now[Building: report|https://github.com/x/runs/5] | " +
                "boston-mills:get:Download (80 MB)[No change|https://github.com/x/runs/9] | solden:load:"));
            Assert.That(builds.Shown(Base, "").Select(r => r.build?.Kind), Is.EqualTo(new BuildKind?[] { BuildKind.Open, BuildKind.Done,
                null }));
            Assert.That(Base[0].build, Is.Null, "the picker's own rows are not changed");
        }

        [Test]
        public void ABuildStartedBeforeTheGameOpenedShowsAgainNamedFromItsSlug()
        {
            Progress(Info("heavenly", 6, "queued"), Info("crystal-mountain", 7, "failed", ",\"why\":\"cancelled\",\"stage\":\"queue\""));
            var rows = builds.Shown(Base, "zzz");
            Assert.That(rows.Select(r => $"{r.slug}:{r.name}:{r.act}:{r.note}:{r.detail}:{r.build.Kind}"), Is.EqualTo(new[]
            {
                "heavenly:Heavenly:none:Queued::Open",
                // nothing to build from, so a failed one can't be clicked
                "crystal-mountain:Crystal Mountain:none:Cancelled while queued::Failed",
            }));
        }

        [Test]
        public async Task ASearchMatchBeingBuiltShowsItsStateAndAFailedOneCanBeBuiltAgain()
        {
            rig.service.Json(Found(Match("brandywine", "Brandywine"), Match("copper", "Copper")));
            await builds.Search("bbb", Listed);
            Progress(
                Info("brandywine", 7, "publishing", ",\"prUrl\":\"https://github.com/x/pull/9\""),
                Info("copper", 6, "failed", ",\"stage\":\"fetch\",\"why\":\"failure\""),
                // an older run of the same resort never wins
                Info("copper", 5, "queued", at: "2026-11-13T06:00:00Z"));
            Assert.That(Show("bbb"), Is.EqualTo(
                "brandywine:none:Publishing[Publishing|https://github.com/x/pull/9] | " +
                "copper:build:Failed at fetch. Build it again[Failed at fetch|https://github.com/x/runs/6]"));
        }

        [Test]
        public async Task BuildStartedWinsOverAnOlderRunOfTheResort()
        {
            rig.service.Builds()
                .Json(Found(Match("brandywine", "Brandywine")))
                .Json("{}", 202)
                // the run that failed 20 minutes before this Build it
                .Builds(Info("brandywine", 7, "failed", ",\"stage\":\"fetch\",\"why\":\"failure\""));
            rig.watch.Start();
            await builds.Search("brandy", Listed);
            rig.now = DateTimeOffset.Parse("2026-11-13T07:30:00Z");
            await builds.Build("brandywine");
            Assert.That(rig.watch.Builds.Count, Is.EqualTo(1));
            Assert.That(Show(""), Does.EndWith("brandywine:none:Build started"));
        }

        [Test]
        public void SkippedNoteAndSlugName()
        {
            Assert.That(ResortBuilds.SkippedNote(0, true), Is.EqualTo(""));
            Assert.That(ResortBuilds.SkippedNote(-1, false), Is.EqualTo(""));
            Assert.That(ResortBuilds.SkippedNote(1, true), Is.EqualTo($"1 more ski area {Unbuildable}"));
            Assert.That(ResortBuilds.SkippedNote(3, true), Is.EqualTo($"3 more ski areas {Unbuildable}"));
            Assert.That(ResortBuilds.SkippedNote(1, false), Is.EqualTo($"1 ski area {Unbuildable}"));
            Assert.That(ResortBuilds.SkippedNote(3, false), Is.EqualTo($"3 ski areas {Unbuildable}"));
            Assert.That(ResortBuilds.SlugName("boston-mills"), Is.EqualTo("Boston Mills"));
        }
    }
}
