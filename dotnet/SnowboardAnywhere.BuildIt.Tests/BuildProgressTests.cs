using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt.Tests
{
    /// <summary>The build states over gh's recorded JSON, as TS tools/buildprogresscheck.mjs checks them.</summary>
    public class BuildProgressTests
    {
        static readonly JObject Fixture = Fixtures.BuildProgress();
        static readonly string[] Keys = { "slug", "runId", "state", "stage", "why", "prUrl", "doneAt" };

        static IEnumerable<TestCaseData> Cases() =>
            Fixture["cases"].Select(c => new TestCaseData(c).SetArgDisplayNames((string)c["name"]));

        static List<BuildInfo> Builds(JToken c)
        {
            // a case's own publish PRs, else the recorded list plus the case's extra ones
            var prs = c["prs"] ?? new JArray(Fixture["prs"].Concat(c["extraPrs"] ?? new JArray()));
            var jobs = ((JObject)c["jobs"]).Properties()
                .Where(p => p.Value.Type == JTokenType.Array)
                .ToDictionary(p => long.Parse(p.Name), p => p.Value.ToObject<List<GhJob>>());
            return BuildProgress.Builds(c["runs"].ToObject<List<GhRun>>(), jobs, prs.ToObject<List<GhPr>>(),
                BuildInfo.Time((string)c["now"]).Value);
        }

        /// <summary>the fields that matter, as the service writes them</summary>
        static string Picked(JToken build) => string.Join(" ", Keys.Where(k => build[k] != null).Select(k => $"{k}={build[k]}"));

        [TestCaseSource(nameof(Cases))]
        public void StatesMatchTs(JToken c)
        {
            var got = Builds(c);
            var written = Rest.Parse<JArray>(Rest.Write(got));
            Assert.That(written.Select(Picked), Is.EqualTo(c["expect"].Select(Picked)));
            foreach (var b in got)
            {
                var run = c["runs"].Single(r => (long)r["databaseId"] == b.RunId);
                Assert.That((b.Url, b.At), Is.EqualTo(((string)run["url"], (string)run["createdAt"])),
                    "a build carries its run's url and start");
            }
        }

        [Test]
        public void TheFixturesCoverEveryState()
        {
            var seen = new HashSet<string>();
            foreach (var b in Fixture["cases"].SelectMany(Builds))
            {
                seen.Add(b.State.ToString());
                if (b.State == BuildState.Failed) seen.Add(b.Why == "cancelled" && b.Stage == BuildStage.Queue ? "cancelled while queued"
                    : b.Why);
            }
            Assert.That(seen, Is.SupersetOf(new[]
            {
                "Queued", "Probe", "Building", "Publishing", "Published", "NoChange", "Failed", "cancelled while queued", "pr-closed",
                    "failure",
            }));
        }

        [Test]
        public void ARunThatSucceededWaitsOnItsPublishPr() =>
            Assert.That(BuildProgress.RunState(new GhRun { Status = "completed", Conclusion = "success" }, null), Is.Null);

        /// <summary>The names the states are read from, against gh's recording of MapPacker's build-pack workflow: if
        /// the workflow renames a job, a stage step or its run-name, the recording is re-recorded and this fails.</summary>
        [Test]
        public void TheWorkflowsJobStepAndRunNamesAreTheOnesRead()
        {
            var recorded = Fixture["cases"].First(c => ((string)c["name"]).StartsWith("recorded"));
            var jobs = recorded["jobs"]["43381144237"];
            Assert.That(jobs.Select(j => (string)j["name"]), Is.EqualTo(new[] { BuildProgress.QueueJob, BuildProgress.ProbeJob,
                BuildProgress.BuildJob }));
            Assert.That(new[] { BuildProgress.QueueJob, BuildProgress.ProbeJob, BuildProgress.BuildJob }, Is.EqualTo(new[] { "queue",
                "probe", "build" }));
            var steps = jobs.Single(j => (string)j["name"] == "build")["steps"].Select(s => (string)s["name"]).ToList();
            var stages = BuildProgress.Stages.Select(BuildInfo.Name).ToList();
            Assert.That(stages, Is.EqualTo(new[] { "resolve", "fetch", "build", "report", "publish" }));
            Assert.That(steps.Where(stages.Contains), Is.EqualTo(stages), "the stage steps, in the workflow's order");
            var run = recorded["runs"].Single(r => (long)r["databaseId"] == 43381144237).ToObject<GhRun>();
            Assert.That(run.DisplayTitle, Is.EqualTo("Build pack copper-mountain"));
            Assert.That(BuildProgress.RunSlug(run), Is.EqualTo("copper-mountain"));
            Assert.That(BuildProgress.RunSlug(new GhRun { DisplayTitle = "Build pack Copper Mountain" }), Is.Null);
            Assert.That(BuildProgress.RunSlug(new GhRun { DisplayTitle = "Build pack copper-mountain\n" }), Is.Null);
        }

        [Test]
        public void GhsZeroTimeIsNoTime()
        {
            Assert.That(BuildProgress.Ms("0001-01-01T00:00:00Z"), Is.Null);
            Assert.That(BuildProgress.Ms("not a time"), Is.Null);
            Assert.That(BuildProgress.Ms(null), Is.Null);
            Assert.That(BuildProgress.Iso(BuildProgress.Ms("2026-11-13T07:23:23Z").Value), Is.EqualTo("2026-11-13T07:23:23.000Z"));
        }
    }
}
