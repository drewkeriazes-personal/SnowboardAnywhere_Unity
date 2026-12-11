using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.BuildIt.Tests
{
    /// <summary>
    /// The search and Build it routes over a fake verifier and a fake runner standing in for Python and gh, so no test
    /// starts a real build-pack run. The cases of TS tools/resortsearchcheck.mjs.
    /// </summary>
    public class SearchAndBuildTests
    {
        const string SearchPath = "/api/resorts/search?q=boston", BuildPath = "/api/resorts/build";
        const string Brandywine = "{\"slug\":\"brandywine\",\"name\":\"Brandywine Ski Resort\",\"osm_id\":\"way/391698033\"}";
        const string Found = "{\"query\":\"boston\",\"matches\":[{\"openskidata_id\":\"bm\",\"osm_id\":\"way/452323654\"," +
            "\"name\":\"Boston Mills Ski Resort\",\"region\":\"Ohio\",\"country\":\"US\",\"lat\":41.26,\"lon\":-81.56," +
            "\"runs\":7,\"lifts\":7," +
            "\"status\":\"operating\",\"slug\":\"boston-mills\",\"configured\":true,\"sold_with\":null}],\"skipped\":1,\"closest\":[]}";

        ServiceRig rig;

        [SetUp]
        public async Task SetUp()
        {
            rig = await ServiceRig.Start();
            rig.Runner.Other = () => FakeRunner.Ok(Found + "\n");
            rig.Runner.On("workflow run", _ => FakeRunner.Ok(""));
        }

        [TearDown]
        public async Task TearDown() => await rig.DisposeAsync();

        static string Body(string slug = "brandywine", string name = "Brandywine Ski Resort", string osm = "way/391698033") =>
            new JObject { ["slug"] = slug, ["name"] = name, ["osm_id"] = osm }.ToString(Newtonsoft.Json.Formatting.None);

        [Test]
        public async Task TheGateTurnsAwayEveryoneButASignedInMaintainerOnThisService()
        {
            Assert.That((await rig.Get(SearchPath, token: null)).Status, Is.EqualTo(401), "search as a guest");
            var guest = await rig.Post(BuildPath, Brandywine, token: null);
            Assert.That((guest.Status, guest.Error), Is.EqualTo((401, "sign in first")), "build as a guest");
            Assert.That((await rig.Post(BuildPath, Brandywine, token: null, cookie: "token=tok-drew; session=tok-drew")).Status,
                Is.EqualTo(401),
                "a cookie is not a credential");
            Assert.That((await rig.Get(SearchPath, FakeVerifier.Player)).Status, Is.EqualTo(403), "search as a player");
            var player = await rig.Post(BuildPath, Brandywine, FakeVerifier.Player);
            Assert.That((player.Status, player.Error), Is.EqualTo((403, "only a maintainer can do this")), "build as a player");
            var unknown = await rig.Get(SearchPath, "tok-nope");
            Assert.That((unknown.Status, unknown.Error), Is.EqualTo((401, "sign in again: the session was not accepted")),
                "an unknown token");
            var foreign = await rig.Post(BuildPath, Brandywine, origin: "https://evil.example");
            Assert.That((foreign.Status, foreign.Text), Is.EqualTo((403, "same-origin only")),
                "a foreign Origin with a maintainer's token");
            Assert.That((await rig.Get(SearchPath, origin: "http://rebind.example:5173")).Status, Is.EqualTo(403), "a rebound Origin");
            Assert.That((await rig.Get(SearchPath, origin: "null")).Status, Is.EqualTo(403), "an opaque Origin");
            Assert.That(foreign.CacheControl, Is.EqualTo("no-store"), "the Origin refusal is no-store too");
            Assert.That(rig.Runner.Calls, Is.Empty, "nothing ran for a refused request");

            Assert.That((await rig.Get(SearchPath, origin: rig.Url)).Status, Is.EqualTo(200), "the service's own origin passes");
        }

        [Test]
        public async Task WithNoAdminKeyEveryRouteAnswers503AndNeverNamesThePath()
        {
            rig.Verifier.Configured = false;
            var r = await rig.Get(SearchPath);
            Assert.That(r.Status, Is.EqualTo(503));
            Assert.That(r.Text, Does.Not.Contain("secret"));
            Assert.That((await rig.Get(SearchPath, token: null)).Status, Is.EqualTo(401), "no token is still 401");
            Assert.That(rig.Runner.Calls, Is.Empty);
        }

        [Test]
        public async Task SearchRunsPythonInTheMapPackerCloneAndPassesItsJsonThrough()
        {
            string query = "boston \"mills\"; rm -rf / && echo $HOME";
            var r = await rig.Get("/api/resorts/search?q=" + Uri.EscapeDataString(query));
            Assert.That(r.Status, Is.EqualTo(200));
            Assert.That(r.Text, Is.EqualTo(Found), "resort.py's JSON as it printed it, skipped with it");
            Assert.That((r.ContentType, r.CacheControl), Is.EqualTo(("application/json", "no-store")));
            var call = rig.Runner.Calls.Single();
            Assert.That((call.Command, call.Cwd), Is.EqualTo(("python", rig.MapPacker)));
            Assert.That(call.Timeout, Is.EqualTo(TimeSpan.FromSeconds(90)));
            Assert.That(call.Args, Is.EqualTo(new[] { Path.Combine("pipeline", "resort.py"), "search", "--json", "--", query }),
                "the query reaches Python as one argument, after --");
            rig.Runner.Clear();
            await rig.Get("/api/resorts/search?q=-rf");
            Assert.That(rig.Runner.Calls.Single().Args.Last(), Is.EqualTo("-rf"),
                "a query that looks like a flag is still the one argument after --");
        }

        [TestCase("")]
        [TestCase("bo")]
        [TestCase("%20%20b%20%20")]
        [TestCase("bos%00ton")]
        public async Task SearchRefusesABadQueryBeforeAnyRun(string q)
        {
            Assert.That((await rig.Get("/api/resorts/search?q=" + q)).Status, Is.EqualTo(400));
            Assert.That((await rig.Get("/api/resorts/search?q=" + new string('x', 101))).Status, Is.EqualTo(400));
            Assert.That((await rig.Get("/api/resorts/search")).Status, Is.EqualTo(400));
            Assert.That(rig.Runner.Calls, Is.Empty);
        }

        [Test]
        public async Task SearchSaysWhyItFailedInOneLine()
        {
            rig.Runner.Other = () => FakeRunner.Fail("Traceback...\nsearch: cannot read the OpenSkiData ski areas index: offline\n");
            var r = await rig.Get(SearchPath);
            Assert.That((r.Status, r.Error), Is.EqualTo((502, "search: cannot read the OpenSkiData ski areas index: offline")));

            rig.Runner.Other = () => FakeRunner.Fail("usage: resort.py [-h] {resolve,plan,compare,add} ...\n" +
                "resort.py: error: argument cmd: invalid choice: 'search' (choose from resolve, plan, compare, add)\n", 2);
            r = await rig.Get(SearchPath);
            Assert.That((r.Status, r.Error), Is.EqualTo((502,
                $"The MapPacker clone at {rig.MapPacker} has no resort search yet: pull its main.")));

            rig.Runner.Other = () => FakeRunner.Ok("usage: resort.py [-h] {resolve,plan,compare,add} ...");
            r = await rig.Get(SearchPath);
            Assert.That(r.Status, Is.EqualTo(502));
            Assert.That(r.Error, Does.Contain("out of date"));

            rig.Runner.Other = () => FakeRunner.Ok("[1, 2]");
            Assert.That((await rig.Get(SearchPath)).Status, Is.EqualTo(502), "JSON that is not the search's answer");

            rig.Runner.Other = () => FakeRunner.Missing("python");
            r = await rig.Get(SearchPath);
            Assert.That(r.Status, Is.EqualTo(503));
            Assert.That(r.Error, Does.Contain("Python"));

            rig.Runner.Other = () => new CommandResult { TimedOut = true };
            Assert.That((await rig.Get(SearchPath)).Status, Is.EqualTo(504));
        }

        [Test]
        public async Task WithNoMapPackerCloneSearchNamesTheSettingNotThePath()
        {
            await using var noClone = await ServiceRig.Start(Path.Combine(rig.Temp, "nowhere"));
            var r = await noClone.Get(SearchPath);
            Assert.That(r.Status, Is.EqualTo(503));
            Assert.That(r.Error, Does.Contain("SBA_MAPPACKER"));
            Assert.That(r.Error, Does.Not.Contain("nowhere"));
            Assert.That(noClone.Runner.Calls, Is.Empty);
        }

        [Test]
        public async Task BuildItStartsTheWorkflowWithTheVerifiedAccount()
        {
            var r = await rig.Post(BuildPath,
                "{\"slug\":\" brandywine \",\"name\":\"Brandywine Ski Resort\",\"osm_id\":\"way/391698033\"," +
                "\"requested_by\":\"someone-else\",\"ref\":\"evil\"}");
            Assert.That((r.Status, (string)r.Json["slug"]), Is.EqualTo((202, "brandywine")));
            var gh = rig.Runner.Calls.Single();
            Assert.That(gh.Command, Is.EqualTo("gh"));
            Assert.That(gh.Args, Is.EqualTo(new[]
            {
                "workflow", "run", "build-pack.yml", "-R", "drewkeriazes-personal/MapPacker-SnowboardAnywhere",
                "-f", "slug=brandywine", "-f", "name=Brandywine Ski Resort", "-f", "osm_id=way/391698033", "-f", "requested_by=u-drew",
            }), "the inputs as one array; requested_by is the verified uid, not the body's");
            Assert.That(gh.Timeout, Is.EqualTo(TimeSpan.FromSeconds(60)));

            rig.Runner.Clear();
            var again = await rig.Post(BuildPath, Brandywine);
            Assert.That((again.Status, again.Error), Is.EqualTo((409, "a build of brandywine was started 0 s ago")));
            Assert.That(rig.Runner.Calls, Is.Empty, "a second Build it at once: no second run");
            rig.Now += TimeSpan.FromMinutes(11);
            Assert.That((await rig.Post(BuildPath, Brandywine)).Status, Is.EqualTo(202), "the same slug again after the gap");
        }

        static readonly object[] BadBodies =
        {
            new object[] { Body(slug: "Brandywine"), "an upper-case slug" },
            new object[] { Body(slug: "brandy--wine"), "a double hyphen" },
            new object[] { Body(slug: new string('a', 61)), "a slug over 60" },
            new object[] { Body(slug: "../vail"), "a path" },
            new object[] { Body(osm: "node/1"), "a node id" },
            new object[] { Body(osm: "way/0"), "way/0" },
            new object[] { Body(osm: "1; gh repo delete"), "an osm id with a command" },
            new object[] { Body(osm: "skimap.org/497"), "skimap.org/497" },
            new object[] { Body(osm: "skimap/0"), "skimap/0" },
            new object[] { Body(osm: ""), "no osm id" },
            new object[] { Body(name: "--help"), "a name that starts with -" },
            new object[] { Body(name: "a\nb"), "a name with a newline" },
            new object[] { Body(name: new string('x', 101)), "a name over 100" },
            new object[] { Body(name: " "), "a blank name" },
            new object[] { "{\"slug\":5,\"name\":\"B\",\"osm_id\":\"1\"}", "a number for the slug" },
            new object[] { "{\"slug\":\"brandywine\"}", "no name or osm id" },
            new object[] { "[" + Brandywine + "]", "an array" },
            new object[] { "not json", "a body that is not JSON" },
            new object[] { "", "no body" },
        };

        [TestCaseSource(nameof(BadBodies))]
        public async Task BuildItRefusesABadInputBeforeAnyRun(string body, string what)
        {
            Assert.That((await rig.Post(BuildPath, body)).Status, Is.EqualTo(400), what);
            Assert.That(rig.Runner.Calls, Is.Empty);
        }

        [Test]
        public async Task BuildItsOtherRefusalsAndFailures()
        {
            Assert.That((await rig.Post(BuildPath, Body(name: new string('x', 5000)))).Status, Is.EqualTo(413), "a body over 4 KB");
            Assert.That((await rig.Post(BuildPath, Body(slug: "odd"), FakeVerifier.Odd)).Status, Is.EqualTo(500),
                "an account id build-pack would refuse");
            Assert.That(rig.Runner.Calls, Is.Empty);

            rig.Runner.On("workflow run", _ =>
                FakeRunner.Fail("could not create workflow dispatch event: HTTP 422: Unexpected inputs provided\n"));
            var r = await rig.Post(BuildPath, Body(slug: "snowy-peak"));
            Assert.That(r.Status, Is.EqualTo(502));
            Assert.That(r.Error, Does.Contain("HTTP 422"));
            rig.Runner.On("workflow run", _ => FakeRunner.Ok(""));
            Assert.That((await rig.Post(BuildPath, Body(slug: "snowy-peak"))).Status, Is.EqualTo(202),
                "after a failed start the same slug can be tried again at once");

            rig.Runner.On("workflow run", _ => FakeRunner.Missing("gh"));
            r = await rig.Post(BuildPath, Body(slug: "no-gh"));
            Assert.That(r.Status, Is.EqualTo(503));
            Assert.That(r.Error, Does.Contain("gh"));

            rig.Runner.Gh["workflow run"] = _ => throw new InvalidOperationException("the process could not be started");
            Assert.That((await rig.Post(BuildPath, Body(slug: "thrown"))).Status, Is.EqualTo(500));
            rig.Runner.On("workflow run", _ => FakeRunner.Ok(""));
            Assert.That((await rig.Post(BuildPath, Body(slug: "thrown"))).Status, Is.EqualTo(202),
                "a start that threw leaves the slug free too");
        }

        [Test]
        public async Task TheWrongMethodIs405AndAnyOtherUrl404()
        {
            Assert.That((await rig.Get(BuildPath)).Status, Is.EqualTo(405));
            Assert.That((await rig.Post("/api/resorts/search?q=boston", "{}")).Status, Is.EqualTo(405));
            var other = await rig.Get("/api/other");
            Assert.That((other.Status, other.Error), Is.EqualTo((404, "not found")));
            Assert.That((await rig.Send(HttpMethod.Get, "/")).Status, Is.EqualTo(404));
        }

        [Test]
        public void ThePureInputChecks()
        {
            var padded = JToken.Parse("{\"slug\":\" brandywine \",\"name\":\" Brandywine \",\"osm_id\":\" 391698033 \"}");
            Assert.That(ResortService.BuildInputError(padded), Is.Null);
            Assert.That(ResortService.BuildInputError(JToken.Parse(Body(osm: "relation/22"))), Is.Null);
            Assert.That(ResortService.BuildInputError(JToken.Parse(Body(osm: "skimap/497"))), Is.Null);
            Assert.That(ResortService.QueryError("bos"), Is.Null);
            Assert.That(ResortService.QueryError("bo"), Is.Not.Null);
            Assert.That(ResortService.QueryError(null), Is.Not.Null);
            Assert.That(ResortService.BearerToken("bearer  abc "), Is.EqualTo("abc"));
            Assert.That(ResortService.BearerToken("Basic abc"), Is.Null);
            Assert.That(ResortService.BearerToken("Bearer a b"), Is.Null);
        }

        [Test]
        public async Task TheRealRunnerUsesNoShellAndKeepsATimeLimit()
        {
            var runner = new ProcessRunner();
            string odd = "a b; echo \"c\" && d | e";
            // git prints its argument back, quoted for a shell: one argument, as it was
            var echo = await runner.Run("git", new[] { "rev-parse", "--sq-quote", odd }, rig.Temp, TimeSpan.FromSeconds(60));
            Assert.That((echo.ExitCode, echo.Stdout.Trim()), Is.EqualTo((0, $"'{odd}'")),
                "an argument with shell characters arrives as is");
            bool windows = OperatingSystem.IsWindows();
            var slow = windows ? ("ping", new[] { "-n", "30", "127.0.0.1" }) : ("sleep", new[] { "30" });
            var killed = await runner.Run(slow.Item1, slow.Item2, null, TimeSpan.FromMilliseconds(300));
            Assert.That((killed.TimedOut, killed.ExitCode), Is.EqualTo((true, (int?)null)), "the time limit kills the command");
            var missing = await runner.Run(Path.Combine(rig.Temp, "no-such-program"), new string[0], null, TimeSpan.FromSeconds(5));
            Assert.That((missing.NotFound, missing.ExitCode), Is.EqualTo((true, (int?)null)), "a missing program is NotFound, not a throw");
        }

        [Test]
        public void TheMapPackerCloneIsBesideTheMainCheckout()
        {
            string main = Path.Combine(rig.Temp, "git", "SnowboardAnywhere_Unity"), wt = Path.Combine(rig.Temp, "git", "wt59");
            Directory.CreateDirectory(Path.Combine(main, ".git", "worktrees", "wt59"));
            Directory.CreateDirectory(Path.Combine(wt, "dotnet"));
            File.WriteAllText(Path.Combine(wt, ".git"), $"gitdir: {Path.Combine(main, ".git", "worktrees", "wt59")}\n");
            Assert.That(ResortService.MainCheckout(Path.Combine(wt, "dotnet")), Is.EqualTo(main),
                "a worktree's main checkout, from a folder inside it");
            Assert.That(ResortService.MainCheckout(main), Is.EqualTo(main));
            string beside = Path.Combine(rig.Temp, "git", "MapPacker-SnowboardAnywhere");
            Assert.That(ResortService.MapPackerDirFor(_ => null, wt), Is.EqualTo(beside));
            Assert.That(ResortService.MapPackerDirFor(_ => "  ", wt), Is.EqualTo(beside), "a blank SBA_MAPPACKER does not count");
            Assert.That(ResortService.MapPackerDirFor(_ => rig.MapPacker, wt), Is.EqualTo(rig.MapPacker), "SBA_MAPPACKER wins");
        }
    }
}
