using System;
using System.Globalization;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>Where a build-pack run is, in order. Failed covers a failed or cancelled run and a publish PR closed unmerged.</summary>
    [JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
    public enum BuildState
    {
        Queued,
        Probe,
        Building,
        Publishing,
        Published,
        [EnumMember(Value = "no-change")] NoChange,
        Failed,
    }

    /// <summary>The build-pack workflow's jobs before the build (queue, probe) and the build job's stage steps.</summary>
    [JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
    public enum BuildStage { Queue, Probe, Resolve, Fetch, Build, Report, Publish }

    /// <summary>
    /// One build-pack run, as the Build it service's builds route sends it. Port of BuildInfo in
    /// game/src/ui/BuildWatch.ts. At and DoneAt are the ISO times GitHub gave; Why is a failed run's conclusion
    /// (failure, cancelled, timed_out ...) or "pr-closed".
    /// </summary>
    public sealed class BuildInfo
    {
        public const string PrClosed = "pr-closed";

        [JsonProperty("slug", Required = Required.Always)] public string Slug { get; set; }
        [JsonProperty("runId", Required = Required.Always)] public long RunId { get; set; }
        [JsonProperty("url", Required = Required.Always)] public string Url { get; set; }
        [JsonProperty("state", Required = Required.Always)] public BuildState State { get; set; }
        [JsonProperty("stage")] public BuildStage? Stage { get; set; }
        [JsonProperty("why")] public string Why { get; set; }
        [JsonProperty("prUrl")] public string PrUrl { get; set; }
        [JsonProperty("at", Required = Required.Always)] public string At { get; set; }
        [JsonProperty("doneAt")] public string DoneAt { get; set; }

        /// <summary>Still going: queued, checking data hosts, building or publishing.</summary>
        [JsonIgnore] public bool IsOpen => State < BuildState.Published;
        [JsonIgnore] public bool IsDone => !IsOpen;
        [JsonIgnore] public DateTimeOffset? Started => Time(At);
        [JsonIgnore] public DateTimeOffset? Ended => Time(DoneAt);

        /// <summary>What the picker and the toasts say: "Queued", "Building: fetch", "Failed at fetch" ...</summary>
        [JsonIgnore]
        public string Label
        {
            get
            {
                switch (State)
                {
                    case BuildState.Queued: return "Queued";
                    case BuildState.Probe: return "Checking data hosts";
                    case BuildState.Building: return $"Building: {Name(Stage ?? BuildStage.Resolve)}";
                    case BuildState.Publishing: return "Publishing";
                    case BuildState.Published: return "Published";
                    case BuildState.NoChange: return "No change";
                }
                if (Why == PrClosed) return "Failed: publish PR closed";
                if (Why == "cancelled") return Stage == BuildStage.Queue ? "Cancelled while queued" : "Cancelled";
                if (Stage == BuildStage.Queue) return "Failed while queued";
                if (Stage == BuildStage.Probe) return "Failed checking data hosts";
                return Stage is BuildStage stage ? $"Failed at {Name(stage)}" : "Failed";
            }
        }

        /// <summary>The page a build links to: its publish PR once there is one, else its run.</summary>
        [JsonIgnore] public string LinkHref => PrUrl ?? Url;
        [JsonIgnore] public string LinkText => PrUrl != null ? "The publish PR on GitHub" : "The run on GitHub";

        /// <summary>The links are opened in the browser, so each must be a web address, never a local path.</summary>
        [JsonIgnore] public bool HasWebLinks => IsWeb(Url) && (PrUrl == null || IsWeb(PrUrl));

        /// <summary>Whether anything the player is shown differs.</summary>
        public bool SameAs(BuildInfo other) => State == other.State && Stage == other.Stage && Why == other.Why && PrUrl == other.PrUrl;

        /// <summary>The step's name in the workflow, which is also what the label shows.</summary>
        public static string Name(BuildStage stage) => stage.ToString().ToLowerInvariant();

        public static DateTimeOffset? Time(string iso) =>
            DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
                ? t : (DateTimeOffset?)null;

        static bool IsWeb(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
    }

    /// <summary>A build seen for the first time (Prev null), or one whose state, stage, why or PR changed.</summary>
    public sealed class BuildChange
    {
        public BuildInfo Build { get; }
        public BuildInfo Prev { get; }

        public BuildChange(BuildInfo build, BuildInfo prev)
        {
            Build = build;
            Prev = prev;
        }
    }
}
