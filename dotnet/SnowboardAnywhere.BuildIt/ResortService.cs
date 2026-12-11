using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.BuildIt
{
    public sealed class ServiceRequest
    {
        public string Method { get; set; }
        public string Path { get; set; }
        /// <summary>The <c>q</c> query parameter, decoded; null when there is none.</summary>
        public string Query { get; set; }
        public string Origin { get; set; }
        public string Host { get; set; }
        public string Authorization { get; set; }
        public Stream Body { get; set; }
    }

    public sealed class ServiceReply
    {
        public int Status { get; }
        public string Body { get; }
        public string ContentType { get; }

        public ServiceReply(int status, string body, string contentType = "application/json")
        {
            Status = status;
            Body = body;
            ContentType = contentType;
        }

        public static ServiceReply Json(int status, object body) => new ServiceReply(status, Rest.Write(body));
        public static ServiceReply Error(int status, string error) => Json(status, new { error });
    }

    public sealed class ServiceOptions
    {
        public ITokenVerifier Verifier { get; set; }
        public ICommandRunner Runner { get; set; } = new ProcessRunner();
        /// <summary>Read at each request (SBA_MAPPACKER, SBA_PYTHON).</summary>
        public Func<string, string> Env { get; set; } = Environment.GetEnvironmentVariable;
        /// <summary>A folder in this repo's checkout; the MapPacker clone is looked for beside its main checkout.</summary>
        public string Repo { get; set; } = Directory.GetCurrentDirectory();
        public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// The resort picker's Find a resort and Build it, for a signed-in maintainer on this PC. Port of
    /// game/tools/resort_build_routes.mjs and accounts/gate.mjs (the TS dev server's routes). Every route is gated: a
    /// foreign Origin 403, no Bearer token 401, a player 403. Only the Bearer token counts, so a web page that reaches
    /// this port gets nothing.
    ///   GET  /api/resorts/search?q=   runs MapPacker's <c>resort.py search --json</c> and passes its JSON through
    ///   POST /api/resorts/build       {slug, name, osm_id}: starts MapPacker's build-pack workflow with gh
    ///   GET  /api/resorts/builds      the build-pack runs worth showing, as {builds, checkedAt}
    /// A run started from Drew's gh is a trusted publish that merges itself, which is why the gate matters.
    /// </summary>
    public sealed class ResortService
    {
        public const string MapPackerRepo = "drewkeriazes-personal/MapPacker-SnowboardAnywhere";
        public const string BuildWorkflow = "build-pack.yml";
        public const string RunFields = "databaseId,displayTitle,status,conclusion,createdAt,updatedAt,url";
        public const string PrFields = "number,url,state,headRefName,createdAt,mergedAt,closedAt";
        public const int MaxSlug = 60, MaxName = 100, MinQuery = 3, MaxQuery = 100, MaxBodyBytes = 4096;
        /// <summary>The first search downloads OpenSkiData's ski areas index (about 21 MB) when the cache has none.</summary>
        public static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(90);
        public static readonly TimeSpan GhTimeout = TimeSpan.FromSeconds(60);
        /// <summary>A second Build it for the same slug this soon is refused: a double click must not queue two builds.</summary>
        public static readonly TimeSpan RebuildGap = TimeSpan.FromMinutes(10);
        /// <summary>One answer of the builds route serves every request for this long.</summary>
        public static readonly TimeSpan BuildsCache = TimeSpan.FromSeconds(10);

        // the shapes MapPacker's tools/ci/build_pack_ci.py accepts; the workflow checks again
        static readonly Regex SlugShape = new Regex(@"^[a-z0-9]+(-[a-z0-9]+)*\z");
        /// <summary>An OSM way or relation, or <c>skimap/n</c> for a ski area OpenSkiData knows only from Skimap.org.</summary>
        static readonly Regex OsmShape = new Regex(@"^((way|relation|skimap)/)?[1-9][0-9]{0,15}\z");
        static readonly Regex RequestedByShape = new Regex(@"^[A-Za-z0-9][A-Za-z0-9_.:@-]{0,127}\z");
        static readonly Regex Control = new Regex(@"[\u0000-\u001f\u007f]");
        static readonly Regex BearerShape = new Regex(@"^Bearer[ \t]+(\S+)[ \t]*\z", RegexOptions.IgnoreCase);
        static readonly Regex WorktreeGitDir = new Regex(@"^(.*)[\\/]\.git[\\/]worktrees[\\/][^\\/]+\z");

        sealed class Cached
        {
            public DateTimeOffset At;
            public Task<ServiceReply> Answer;
        }

        sealed class SeenJobs
        {
            public List<GhJob> Jobs;
            /// <summary>The run has finished: its jobs never change again.</summary>
            public bool Final;
        }

        readonly ServiceOptions _o;
        readonly object _gate = new object();
        readonly Dictionary<string, Func<ServiceRequest, VerifiedAccount, Task<ServiceReply>>> _routes;
        /// <summary>slug to when its build was started from this service</summary>
        readonly Dictionary<string, DateTimeOffset> _started = new Dictionary<string, DateTimeOffset>();
        /// <summary>run id to its jobs: the last good answer for a run still going, and once for a finished one</summary>
        readonly ConcurrentDictionary<long, SeenJobs> _jobsSeen = new ConcurrentDictionary<long, SeenJobs>();
        Cached _cached;
        volatile List<BuildInfo> _lastBuilds = new List<BuildInfo>();
        bool _toldNoKey;

        public ResortService(ServiceOptions options)
        {
            _o = options;
            _routes = new Dictionary<string, Func<ServiceRequest, VerifiedAccount, Task<ServiceReply>>>
            {
                ["GET /api/resorts/search"] = Search,
                ["POST /api/resorts/build"] = Build,
                ["GET /api/resorts/builds"] = (request, account) => SharedBuilds(),
            };
        }

        /// <summary>The MapPacker clone: SBA_MAPPACKER, else MapPacker-SnowboardAnywhere beside the main checkout.</summary>
        public string MapPackerDir => MapPackerDirFor(_o.Env, _o.Repo);

        string Python => _o.Env("SBA_PYTHON") is string p && p.Trim() != "" ? p.Trim() : "python";

        public async Task<ServiceReply> Handle(ServiceRequest request)
        {
            if (!_routes.TryGetValue($"{request.Method} {request.Path}", out var handler))
            {
                bool known = _routes.Keys.Any(k => k.EndsWith(" " + request.Path, StringComparison.Ordinal));
                return known ? ServiceReply.Error(405, $"{request.Method} is not allowed here") : ServiceReply.Error(404, "not found");
            }
            if (!IsSameOrigin(request)) return new ServiceReply(403, "same-origin only", "text/plain");
            string token = BearerToken(request.Authorization);
            if (token == null) return ServiceReply.Error(401, "sign in first");
            if (!_o.Verifier.Configured)
            {
                TellNoKey();
                return ServiceReply.Error(503, "accounts are not set up on this PC's Build it service");
            }
            VerifiedAccount account;
            try { account = await _o.Verifier.Verify(token); }
            catch (Exception) { return ServiceReply.Error(401, "sign in again: the session was not accepted"); }
            if (account.Role != Role.Maintainer) return ServiceReply.Error(403, "only a maintainer can do this");
            try { return await handler(request, account); }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[resorts] {request.Path}: {e.Message}");
                return ServiceReply.Error(500, "the server failed on this request");
            }
        }

        /// <summary>
        /// A browser puts the page's Origin on a cross-site request, so one whose Origin is present and is not this
        /// service's own host is refused. No Origin (the game, curl) passes on to the token check.
        /// </summary>
        static bool IsSameOrigin(ServiceRequest request)
        {
            if (string.IsNullOrEmpty(request.Origin)) return true;
            if (!Uri.TryCreate(request.Origin, UriKind.Absolute, out var origin)) return false;
            string host = origin.IsDefaultPort ? origin.Host : $"{origin.Host}:{origin.Port}";
            return string.Equals(host, request.Host, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The token of <c>Authorization: Bearer</c> (the scheme in any case); null when there is none.</summary>
        public static string BearerToken(string authorization)
        {
            var m = BearerShape.Match(authorization ?? "");
            return m.Success ? m.Groups[1].Value : null;
        }

        void TellNoKey()
        {
            lock (_gate)
            {
                if (_toldNoKey) return;
                _toldNoKey = true;
            }
            // the console only: the path never goes in a reply
            Console.Error.WriteLine($"[accounts] no Firebase Admin key at {_o.Verifier.KeyPath}: every route answers 503 " +
                "(set SBA_FIREBASE_ADMIN_KEY, or put the key there)");
        }

        // ---------------------------------------------------------------- search

        /// <summary>Null when a search query can go to Python, else why not.</summary>
        public static string QueryError(string query)
        {
            string q = (query ?? "").Trim();
            if (q.Length < MinQuery) return $"type at least {MinQuery} characters";
            if (q.Length > MaxQuery) return $"at most {MaxQuery} characters";
            return Control.IsMatch(q) ? "the query has control characters" : null;
        }

        async Task<ServiceReply> Search(ServiceRequest request, VerifiedAccount account)
        {
            string bad = QueryError(request.Query);
            if (bad != null) return ServiceReply.Error(400, bad);
            string dir = MapPackerDir;
            string script = Path.Combine("pipeline", "resort.py");
            if (!File.Exists(Path.Combine(dir, script)))
            {
                Console.Error.WriteLine($"[resorts] no MapPacker clone at {dir} (set SBA_MAPPACKER)");
                return ServiceReply.Error(503, "resort search needs the MapPacker clone: set SBA_MAPPACKER to its folder");
            }
            // the query is one argument, after --, so it is never read as a flag
            var r = await _o.Runner.Run(Python, new[] { script, "search", "--json", "--", request.Query.Trim() }, dir, SearchTimeout);
            if (r.NotFound) return ServiceReply.Error(503, $"resort search needs Python: {Python} was not found (set SBA_PYTHON)");
            if (r.TimedOut) return ServiceReply.Error(504, $"resort search took more than {SearchTimeout.TotalSeconds:0} s");
            if (r.ExitCode != 0)
            {
                // a clone from before the search command: argparse says so in its own words
                if (r.Stderr.Contains("invalid choice: 'search'"))
                    return ServiceReply.Error(502, $"The MapPacker clone at {dir} has no resort search yet: pull its main.");
                return ServiceReply.Error(502, r.LastErrorLine != "" ? r.LastErrorLine : $"resort.py search exited {r.ExitCode}");
            }
            if (!(ParseJson(r.Stdout) is JObject answer && answer["matches"] is JArray))
                return ServiceReply.Error(502, "resort.py search did not answer JSON (is the MapPacker clone out of date? pull its main)");
            return new ServiceReply(200, r.Stdout.Trim());
        }

        static JToken ParseJson(string text)
        {
            try { return JsonConvert.DeserializeObject<JToken>(text, Rest.Settings); }
            catch (JsonException) { return null; }
        }

        // ---------------------------------------------------------------- build

        /// <summary>Null when a Build it body is one build-pack accepts, else why not. Only strings, trimmed as the
        /// workflow trims them.</summary>
        public static string BuildInputError(JToken body)
        {
            if (!(body is JObject o)) return "the body is not a JSON object";
            if (!(Text(o, "slug") is string slug && Text(o, "name") is string name && Text(o, "osm_id") is string osm))
                return "slug, name and osm_id are strings";
            if (!SlugShape.IsMatch(slug) || slug.Length > MaxSlug)
                return $"slug is not lower-case letters, digits and single hyphens (at most {MaxSlug})";
            if (name == "" || name.Length > MaxName || Control.IsMatch(name) || name.StartsWith("-", StringComparison.Ordinal))
                return $"name is empty, longer than {MaxName} characters, has control characters or starts with -";
            return OsmShape.IsMatch(osm) ? null : "osm_id is not an OSM or Skimap.org id (123, way/123, relation/123 or skimap/123)";
        }

        static string Text(JObject o, string key) => o[key]?.Type == JTokenType.String ? ((string)o[key]).Trim() : null;

        async Task<ServiceReply> Build(ServiceRequest request, VerifiedAccount account)
        {
            string text = await ReadBody(request.Body, MaxBodyBytes);
            if (text == null) return ServiceReply.Error(413, "the body is over 4 KB");
            var body = ParseJson(text);
            if (body == null) return ServiceReply.Error(400, "the body is not JSON");
            string bad = BuildInputError(body);
            if (bad != null) return ServiceReply.Error(400, bad);
            // requested_by is always the verified account, never the body
            if (!RequestedByShape.IsMatch(account.Uid)) return ServiceReply.Error(500, "this account id is not one build-pack accepts");
            var o = (JObject)body;
            string slug = Text(o, "slug"), name = Text(o, "name"), osm = Text(o, "osm_id");
            var now = _o.Now();
            lock (_gate)
            {
                if (_started.TryGetValue(slug, out var at) && now - at < RebuildGap && !EndedSince(slug, at))
                    return ServiceReply.Error(409, $"a build of {slug} was started {Math.Round((now - at).TotalSeconds)} s ago");
                _started[slug] = now;
            }
            CommandResult r;
            try
            {
                r = await Gh("workflow", "run", BuildWorkflow, "-R", MapPackerRepo,
                    "-f", $"slug={slug}", "-f", $"name={name}", "-f", $"osm_id={osm}", "-f", $"requested_by={account.Uid}");
            }
            catch
            {
                // nothing was started, so the slug is not held for the gap
                lock (_gate) _started.Remove(slug);
                throw;
            }
            if (r.ExitCode == 0)
            {
                Console.WriteLine($"[resorts] build-pack started for {slug} ({osm}), requested by {account.Uid}");
                // the next builds request asks gh again
                lock (_gate) _cached = null;
                return ServiceReply.Json(202, new { slug });
            }
            lock (_gate) _started.Remove(slug);
            if (r.NotFound) return ServiceReply.Error(503, "Build it needs the GitHub CLI (gh) on this PC, signed in");
            return ServiceReply.Error(502, FirstSet(r.LastErrorLine, r.Message, $"gh exited {r.ExitCode}"));
        }

        /// <summary>The build of the slug this service started at <paramref name="at"/> has ended (failed, or published
        /// nothing), so it can be tried again inside the gap. The run's start is GitHub's clock, so a 2 minute slack.</summary>
        bool EndedSince(string slug, DateTimeOffset at) =>
            _lastBuilds.Any(b => b.Slug == slug && b.Started >= at - BuildWatch.ClockSlack && b.IsDone);

        /// <summary>The body as text, or null when it is over the limit.</summary>
        static async Task<string> ReadBody(Stream body, int limit)
        {
            var buffer = new byte[limit + 1];
            int size = 0;
            while (size <= limit)
            {
                int read = await body.ReadAsync(buffer, size, buffer.Length - size);
                if (read == 0) return Encoding.UTF8.GetString(buffer, 0, size);
                size += read;
            }
            return null;
        }

        Task<CommandResult> Gh(params string[] args) => _o.Runner.Run("gh", args, null, GhTimeout);

        static string FirstSet(params string[] values) => values.First(v => !string.IsNullOrEmpty(v));

        // ---------------------------------------------------------------- the builds and how they are going

        /// <summary>The shared answer, at most BuildsCache old; a request while gh is still answering waits for the same one.</summary>
        Task<ServiceReply> SharedBuilds()
        {
            lock (_gate)
            {
                if (_cached != null && _o.Now() - _cached.At < BuildsCache) return _cached.Answer;
                var cached = new Cached { At = _o.Now() };
                cached.Answer = Answer(cached);
                return (_cached = cached).Answer;
            }
        }

        async Task<ServiceReply> Answer(Cached cached)
        {
            // off the caller's stack, so the cache holds this answer before gh is asked
            await Task.Yield();
            ServiceReply reply;
            try { reply = await LoadBuilds(); }
            catch (Exception e) { reply = ServiceReply.Error(500, e.Message); }
            // the time counts from the answer, so a slow gh does not make the next request ask again at once
            cached.At = _o.Now();
            return reply;
        }

        async Task<ServiceReply> LoadBuilds()
        {
            var now = _o.Now();
            long nowMs = now.ToUnixTimeMilliseconds();
            string since = BuildProgress.Iso(nowMs - (long)BuildProgress.OpenWindow.TotalMilliseconds).Substring(0, 10);
            var listed = await Gh("run", "list", "--workflow", BuildWorkflow, "-R", MapPackerRepo,
                "--created", $">={since}", "-L", "50", "--json", RunFields);
            if (listed.ExitCode != 0) return Failed(listed, "gh run list");
            var runs = Rest.Parse<List<GhRun>>(listed.Stdout);
            if (runs == null) return ServiceReply.Error(502, "gh run list did not answer a JSON list");
            // the PRs are asked with the jobs, after the runs, so a run that finished since then already has its PR
            var views = runs.Where(r => WantsJobs(r, nowMs)).Select(View).ToList();
            var prList = Gh("pr", "list", "-R", MapPackerRepo, "--label", "publish", "--state", "all", "-L", "50", "--json", PrFields);
            await Task.WhenAll(views);
            var pl = await prList;
            if (pl.ExitCode != 0) return Failed(pl, "gh pr list");
            var prs = Rest.Parse<List<GhPr>>(pl.Stdout);
            if (prs == null) return ServiceReply.Error(502, "gh pr list did not answer a JSON list");
            // forget the jobs of runs gh no longer lists
            var ids = new HashSet<long>(runs.Where(r => r.DatabaseId != null).Select(r => r.DatabaseId.Value));
            foreach (long id in _jobsSeen.Keys.Where(id => !ids.Contains(id)).ToList()) _jobsSeen.TryRemove(id, out _);
            var builds = BuildProgress.Builds(runs, _jobsSeen.ToDictionary(j => j.Key, j => j.Value.Jobs), prs, now);
            _lastBuilds = builds;
            return ServiceReply.Json(200, new { builds, checkedAt = BuildProgress.Iso(nowMs) });
        }

        /// <summary>The jobs are asked for every run not finished, and once for a finished run that did not succeed
        /// (where it stopped).</summary>
        bool WantsJobs(GhRun run, long nowMs)
        {
            if (BuildProgress.RunSlug(run) == null || run.DatabaseId == null) return false;
            if (!(nowMs - BuildProgress.Ms(run.CreatedAt) <= BuildProgress.OpenWindow.TotalMilliseconds)) return false;
            if (run.Status != "completed") return true;
            bool final = _jobsSeen.TryGetValue(run.DatabaseId.Value, out var seen) && seen.Final;
            return run.Conclusion != "success" && !final
                && nowMs - BuildProgress.Ms(run.UpdatedAt ?? run.CreatedAt) <= BuildProgress.DoneWindow.TotalMilliseconds;
        }

        sealed class JobsAnswer
        {
            [JsonProperty("jobs")] public List<GhJob> Jobs { get; set; }
        }

        /// <summary>A view that fails keeps the run's last good jobs (or none: a running run then reads queued).</summary>
        async Task View(GhRun run)
        {
            long id = run.DatabaseId.Value;
            var r = await Gh("run", "view", id.ToString(), "-R", MapPackerRepo, "--json", "jobs");
            var jobs = r.ExitCode == 0 ? Rest.Parse<JobsAnswer>(r.Stdout)?.Jobs : null;
            if (jobs != null) _jobsSeen[id] = new SeenJobs { Jobs = jobs, Final = run.Status == "completed" };
        }

        static ServiceReply Failed(CommandResult r, string what) => r.NotFound
            ? ServiceReply.Error(503, "build progress needs the GitHub CLI (gh) on this PC, signed in")
            : ServiceReply.Error(502, FirstSet(r.LastErrorLine, r.Message, $"{what} exited {r.ExitCode}"));

        // ---------------------------------------------------------------- where MapPacker is

        /// <summary>The main checkout of the repo holding <paramref name="dir"/>: the folder with the shared .git (a
        /// worktree's .git is a file naming &lt;main&gt;/.git/worktrees/&lt;name&gt;). Null outside a checkout.</summary>
        public static string MainCheckout(string dir)
        {
            for (var d = new DirectoryInfo(Path.GetFullPath(dir)); d != null; d = d.Parent)
            {
                string dotGit = Path.Combine(d.FullName, ".git");
                if (Directory.Exists(dotGit)) return d.FullName;
                if (!File.Exists(dotGit)) continue;
                var gitDir = Regex.Match(File.ReadAllText(dotGit), @"^gitdir:\s*(.+?)\s*$", RegexOptions.Multiline);
                var main = gitDir.Success ? WorktreeGitDir.Match(Path.GetFullPath(gitDir.Groups[1].Value, d.FullName)) : Match.Empty;
                return main.Success ? main.Groups[1].Value : d.FullName;
            }
            return null;
        }

        public static string MapPackerDirFor(Func<string, string> env, string repo)
        {
            string set = env("SBA_MAPPACKER");
            if (!string.IsNullOrWhiteSpace(set)) return Path.GetFullPath(set.Trim());
            string main = MainCheckout(repo) ?? Path.GetFullPath(repo);
            return Path.Combine(Path.GetDirectoryName(main) ?? main, "MapPacker-SnowboardAnywhere");
        }
    }
}
