using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt
{
    /// <summary>One row of <c>gh run list --json</c>.</summary>
    public sealed class GhRun
    {
        [JsonProperty("databaseId")] public long? DatabaseId { get; set; }
        [JsonProperty("displayTitle")] public string DisplayTitle { get; set; }
        [JsonProperty("status")] public string Status { get; set; }
        [JsonProperty("conclusion")] public string Conclusion { get; set; }
        [JsonProperty("createdAt")] public string CreatedAt { get; set; }
        [JsonProperty("updatedAt")] public string UpdatedAt { get; set; }
        [JsonProperty("url")] public string Url { get; set; }
    }

    /// <summary>A job of <c>gh run view --json jobs</c>, or one of its steps.</summary>
    public sealed class GhJob
    {
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("status")] public string Status { get; set; }
        [JsonProperty("conclusion")] public string Conclusion { get; set; }
        [JsonProperty("steps")] public List<GhJob> Steps { get; set; }
    }

    /// <summary>One row of <c>gh pr list --json</c>.</summary>
    public sealed class GhPr
    {
        [JsonProperty("url")] public string Url { get; set; }
        [JsonProperty("state")] public string State { get; set; }
        [JsonProperty("headRefName")] public string HeadRefName { get; set; }
        [JsonProperty("createdAt")] public string CreatedAt { get; set; }
        [JsonProperty("mergedAt")] public string MergedAt { get; set; }
        [JsonProperty("closedAt")] public string ClosedAt { get; set; }
    }

    /// <summary>
    /// What each build-pack run is doing, from the JSON gh prints. Port of game/tools/build_progress.mjs. MapPacker's
    /// build-pack workflow has three jobs: queue (waits for the builds started before it), probe (one request to
    /// every data host) and build, whose steps named resolve, fetch, build, report and publish are the stages. A
    /// build ends in a publish PR, head <c>publish/&lt;slug&gt;-v&lt;N&gt;</c>, that is released and then merged; a run whose
    /// pack equals the published one opens no PR.
    /// </summary>
    public static class BuildProgress
    {
        public const string QueueJob = "queue", ProbeJob = "probe", BuildJob = "build";
        public static readonly IReadOnlyList<BuildStage> Stages =
            new[] { BuildStage.Resolve, BuildStage.Fetch, BuildStage.Build, BuildStage.Report, BuildStage.Publish };
        /// <summary>A run started this long ago that has not finished is still listed.</summary>
        public static readonly TimeSpan OpenWindow = TimeSpan.FromDays(2);
        /// <summary>A finished build stays listed this long after it ended.</summary>
        public static readonly TimeSpan DoneWindow = TimeSpan.FromHours(1);

        const string Slug = "[a-z0-9]+(?:-[a-z0-9]+)*";
        /// <summary>The workflow's run-name.</summary>
        static readonly Regex RunTitle = new Regex($@"^Build pack ({Slug})\z");
        /// <summary>A publish PR's head branch.</summary>
        static readonly Regex PublishHead = new Regex($@"^publish/({Slug})-v(\d+)\z");

        /// <summary>A gh time in ms, or null for gh's zero time (0001-01-01: not yet) and anything unreadable.</summary>
        public static long? Ms(string time) =>
            BuildInfo.Time(time)?.ToUnixTimeMilliseconds() is long ms && ms > 0 ? ms : (long?)null;

        public static string Iso(long ms) =>
            DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

        static bool Done(GhJob job) => job.Status == "completed";
        static bool Passed(GhJob job) => job.Conclusion == "success" || job.Conclusion == "skipped";
        static GhJob Named(IEnumerable<GhJob> jobs, string name) => jobs?.FirstOrDefault(j => j.Name == name);

        /// <summary>The slug a run builds, from its run-name; null for a run that is not a build of one slug.</summary>
        public static string RunSlug(GhRun run)
        {
            var m = RunTitle.Match(run.DisplayTitle ?? "");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>The build job's stage: its first stage step that has not finished (publish once all have).</summary>
        static BuildStage RunningStage(GhJob build)
        {
            foreach (var stage in Stages)
            {
                var step = Named(build.Steps, BuildInfo.Name(stage));
                if (step == null || !Done(step)) return stage;
            }
            return BuildStage.Publish;
        }

        /// <summary>Where a finished run that did not succeed stopped: the first job that did not pass, and in the
        /// build job the stage step that did not.</summary>
        static BuildStage FailedStage(List<GhJob> jobs)
        {
            GhJob queue = Named(jobs, QueueJob), probe = Named(jobs, ProbeJob), build = Named(jobs, BuildJob);
            if (queue == null || !Passed(queue)) return BuildStage.Queue;
            if (probe == null || !Passed(probe) || build == null) return BuildStage.Probe;
            foreach (var stage in Stages)
            {
                var step = Named(build.Steps, BuildInfo.Name(stage));
                if (step == null || !Done(step) || !Passed(step)) return stage;
            }
            return BuildStage.Publish;
        }

        /// <summary>
        /// A run's state from its jobs (null when they are not known: a run still going then reads queued). Null for
        /// a run that succeeded: what it became depends on its publish PR.
        /// </summary>
        public static BuildInfo RunState(GhRun run, List<GhJob> jobs)
        {
            jobs ??= new List<GhJob>();
            var info = new BuildInfo { RunId = run.DatabaseId ?? 0, Url = run.Url, At = run.CreatedAt };
            if (run.Status != "completed")
            {
                GhJob queue = Named(jobs, QueueJob), probe = Named(jobs, ProbeJob), build = Named(jobs, BuildJob);
                if (queue == null || !Done(queue)) info.State = BuildState.Queued;
                else if (probe == null || !Done(probe)) info.State = BuildState.Probe;
                else
                {
                    // probe finished: the build job starts (queued for a runner, then in progress)
                    info.State = BuildState.Building;
                    info.Stage = build != null ? RunningStage(build) : BuildStage.Resolve;
                }
                return info;
            }
            if (run.Conclusion == "success") return null;
            info.State = BuildState.Failed;
            info.Stage = FailedStage(jobs);
            info.Why = string.IsNullOrEmpty(run.Conclusion) ? "failure" : run.Conclusion;
            return info;
        }

        /// <summary>
        /// Every build worth showing, newest first: the runs started in the last 2 days that have not finished, and
        /// those that finished in the last hour (a publish PR still open keeps its run listed; one merged or closed
        /// counts from then). <paramref name="jobs"/> holds each run's jobs by run id, where they are known.
        /// </summary>
        public static List<BuildInfo> Builds(IEnumerable<GhRun> runs, IReadOnlyDictionary<long, List<GhJob>> jobs,
            IEnumerable<GhPr> prs, DateTimeOffset now)
        {
            long nowMs = now.ToUnixTimeMilliseconds();
            var bySlug = runs
                .Where(r => RunSlug(r) != null && Ms(r.CreatedAt) != null && r.DatabaseId != null)
                .GroupBy(RunSlug);
            var prsBySlug = prs
                .Select(p => (pr: p, head: PublishHead.Match(p.HeadRefName ?? "")))
                .Where(x => x.head.Success && Ms(x.pr.CreatedAt) != null)
                .ToLookup(x => x.head.Groups[1].Value, x => x.pr);
            var builds = new List<BuildInfo>();
            foreach (var group in bySlug)
            {
                var oldestFirst = group.OrderBy(r => Ms(r.CreatedAt)).ToList();
                for (int i = 0; i < oldestFirst.Count; i++)
                {
                    var run = oldestFirst[i];
                    long start = Ms(run.CreatedAt).Value;
                    if (nowMs - start > OpenWindow.TotalMilliseconds) continue;
                    long next = i + 1 < oldestFirst.Count ? Ms(oldestFirst[i + 1].CreatedAt).Value : long.MaxValue;
                    jobs.TryGetValue(run.DatabaseId.Value, out var runJobs);
                    var build = RunState(run, runJobs);
                    string end = build?.State == BuildState.Failed ? run.UpdatedAt : null;
                    if (build == null)
                    {
                        build = new BuildInfo { RunId = run.DatabaseId.Value, Url = run.Url, At = run.CreatedAt };
                        // its publish PR: opened after this run started and before the slug's next run did (the latest such)
                        var pr = prsBySlug[group.Key]
                            .Where(p => Ms(p.CreatedAt) >= start && Ms(p.CreatedAt) < next)
                            .OrderByDescending(p => Ms(p.CreatedAt)).FirstOrDefault();
                        end = Succeeded(build, run, pr);
                    }
                    build.Slug = group.Key;
                    if (build.IsDone)
                    {
                        // listed for an hour after it ended (a missing end time counts as the run's start)
                        long ended = Ms(end) ?? start;
                        if (nowMs - ended > DoneWindow.TotalMilliseconds) continue;
                        build.DoneAt = Iso(ended);
                    }
                    builds.Add(build);
                }
            }
            return builds.OrderByDescending(b => Ms(b.At)).ThenByDescending(b => b.RunId).ToList();
        }

        /// <summary>What a run that succeeded became, from its publish PR (null: it opened none). Returns when it ended.</summary>
        static string Succeeded(BuildInfo build, GhRun run, GhPr pr)
        {
            if (pr == null)
            {
                build.State = BuildState.NoChange;
                return run.UpdatedAt;
            }
            build.PrUrl = pr.Url;
            if (pr.State == "MERGED" || Ms(pr.MergedAt) != null)
            {
                build.State = BuildState.Published;
                return pr.MergedAt;
            }
            if (pr.State == "CLOSED")
            {
                build.State = BuildState.Failed;
                build.Why = BuildInfo.PrClosed;
                return pr.ClosedAt;
            }
            build.State = BuildState.Publishing;
            return null;
        }
    }
}
