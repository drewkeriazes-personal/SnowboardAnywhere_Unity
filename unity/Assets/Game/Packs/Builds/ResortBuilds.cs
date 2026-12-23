using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Game.Packs
{
    public enum BuildKind { Open, Done, Failed }

    /// <summary>A build's line on its row: what it is doing, and the run or publish PR it links to.</summary>
    public sealed class RowBuild
    {
        public string Label { get; }
        public string Href { get; }
        public string Link { get; }
        public BuildKind Kind { get; }

        public RowBuild(BuildInfo b)
        {
            Label = b.Label;
            Href = b.LinkHref;
            Link = b.LinkText;
            Kind = b.IsOpen ? BuildKind.Open : b.State == BuildState.Failed ? BuildKind.Failed : BuildKind.Done;
        }
    }

    /// <summary>
    /// The maintainer's side of the resort picker: the OpenSkiData search, Build it, and how each build is going on
    /// its row. Port of the search and build parts of game/src/ui/ResortPicker.ts. A guest or a player gets the
    /// picker's own rows back unchanged. The Build its started here are remembered until the game reloads, so a row
    /// keeps saying Build started when the picker reopens, until the watcher lists the run.
    /// </summary>
    public sealed class ResortBuilds
    {
        public const int SearchMin = 3;
        /// <summary>The pause after the last key before the search goes out.</summary>
        public const int SearchPauseMs = 300;

        enum StartState { Starting, Started, Failed }

        sealed class Start
        {
            public SearchMatch Match;
            public StartState State;
            public string Why;
            public DateTimeOffset At;
        }

        readonly IAccount _account;
        readonly BuildItClient _client;
        readonly BuildWatch _watch;
        readonly Func<DateTimeOffset> _now;
        readonly Action<Exception> _log;
        readonly List<Start> _starts = new List<Start>();
        List<SearchMatch> _found;
        string _foundFor = "";
        int _skipped;
        int _seq;

        /// <summary>The line under Find a resort: searching, nothing found, or why the search is unavailable.</summary>
        public string Note { get; private set; } = "";
        public bool CanSearch => _account.State.IsMaintainer;
        public BuildWatch Watch => _watch;
        public IAccount Account => _account;

        /// <summary>The rows or the note changed: draw again.</summary>
        public event Action Changed;

        public ResortBuilds(IAccount account, BuildItClient client, BuildWatch watch, Func<DateTimeOffset> now = null,
            Action<Exception> log = null)
        {
            _account = account;
            _client = client;
            _watch = watch;
            _now = now ?? (() => DateTimeOffset.UtcNow);
            _log = log;
        }

        /// <summary>The picker opened or closed: drop the search and any answer still on its way.</summary>
        public void Reset()
        {
            _seq++;
            _found = null;
            _foundFor = "";
            _skipped = 0;
            Note = "";
        }

        /// <summary>The field changed. True when a search of it should go out after the pause.</summary>
        public bool QueryChanged(string query)
        {
            string q = query.Trim();
            if (q != _foundFor)
            {
                _found = null;
                _foundFor = "";
                _skipped = 0;
            }
            _seq++;
            if (CanSearch && q.Length >= SearchMin) return true;
            Note = "";
            return false;
        }

        /// <summary>Signed in or out while the picker is open: the search results follow the account.</summary>
        public void AccountChanged(string query, Func<IEnumerable<string>> listed)
        {
            if (!CanSearch)
            {
                Reset();
                Changed?.Invoke();
            }
            else if (query.Trim().Length >= SearchMin) _ = Search(query, listed);
        }

        /// <summary><paramref name="listed"/>: the slugs the picker lists without the search.</summary>
        public async Task Search(string query, Func<IEnumerable<string>> listed)
        {
            string q = query.Trim();
            int mine = ++_seq;
            string token = await Token();
            if (mine != _seq) return;
            if (token == null || !CanSearch)
            {
                Say("");
                return;
            }
            Say("Searching OpenSkiData...");
            var reply = await Answer(() => _client.Search(token, q));
            if (mine != _seq) return;
            var matches = reply.Body?.Matches;
            if (!reply.Ok || matches == null)
            {
                // no service or no route, or the session was refused: the filtered list only. The route's own
                // failure (no MapPacker clone, no Python) says why in one line.
                Say(reply.Body?.Error != null && reply.Status >= 500 ? $"Search is unavailable: {reply.Body.Error}" : "");
                return;
            }
            _found = matches;
            _foundFor = q;
            _skipped = (int)Math.Floor(reply.Body.Skipped ?? 0);
            var have = new HashSet<string>(listed());
            if (matches.Count == 0)
            {
                var closest = reply.Body.Closest;
                string near = closest != null && closest.Count > 0 ? $" Closest: {string.Join(", ", closest)}" : "";
                // with no match but some left out, the line under the list says what was found
                Note = SkippedNote(_skipped, false) != "" ? "" : $"No ski area by that name.{near}";
            }
            else Note = matches.All(m => have.Contains(m.Slug)) ? "Every match is in the list already." : "";
            Changed?.Invoke();
        }

        /// <summary>The account's token; a throw is logged and reads as none.</summary>
        async Task<string> Token()
        {
            try { return await _account.IdToken(); }
            catch (Exception e)
            {
                _log?.Invoke(e);
                return null;
            }
        }

        /// <summary>The service's answer; a throw is logged and reads as no answer, so no row or note waits for good.</summary>
        async Task<RestReply<T>> Answer<T>(Func<Task<RestReply<T>>> ask) where T : class
        {
            try { return await ask(); }
            catch (Exception e)
            {
                _log?.Invoke(e);
                return new RestReply<T>(0, null, e.Message);
            }
        }

        void Say(string note)
        {
            Note = note;
            Changed?.Invoke();
        }

        /// <summary>Build it on a row: starts MapPacker's build of the match, once.</summary>
        public async Task Build(string slug)
        {
            var start = _starts.Find(s => s.Match.Slug == slug);
            var match = _found?.Find(m => m.Slug == slug) ?? start?.Match;
            if (match == null || start?.State == StartState.Starting) return;
            if (start == null) _starts.Add(start = new Start());
            start.Match = match;
            start.State = StartState.Starting;
            start.Why = null;
            start.At = _now();
            Changed?.Invoke();
            string token = await Token();
            if (token == null || !CanSearch)
            {
                Ended(start, StartState.Failed, "Sign in as a maintainer first.");
                return;
            }
            var reply = await Answer(() => _client.Build(token, match));
            // 409: the service started that build a moment ago
            if (reply.Status == 202 || reply.Status == 409)
            {
                Ended(start, StartState.Started, null);
                _watch.Expect(slug);
            }
            else Ended(start, StartState.Failed, reply.Status == 0 ? reply.Error : reply.Body?.Error ?? $"HTTP {reply.Status}");
        }

        void Ended(Start start, StartState state, string why)
        {
            start.State = state;
            start.Why = why;
            Changed?.Invoke();
        }

        /// <summary>Why a Build it from this session failed, for the row's tooltip; null when it did not.</summary>
        public string WhyFailed(string slug) => _starts.Find(s => s.Match.Slug == slug)?.Why;

        /// <summary>
        /// The rows the list shows: the picker's rows whose name matches the query (each saying how its rebuild is
        /// going), then the search matches not listed yet (each with Build it), then every Build it of this session
        /// and every build the watcher lists that has no row, whatever the query.
        /// </summary>
        public List<Row> Shown(List<Row> rows, string query)
        {
            string q = query.Trim();
            var newest = new List<BuildInfo>();
            foreach (var b in _watch.Builds)
            {
                int i = newest.FindIndex(o => o.Slug == b.Slug);
                if (i < 0) newest.Add(b);
                else if (b.Started > newest[i].Started) newest[i] = b;
            }
            BuildInfo Of(string slug) => newest.Find(b => b.Slug == slug);

            var shown = new List<Row>();
            foreach (var r in rows.Where(r => q == "" || ResortRows.NameMatches(q, r.name, r.slug)))
            {
                var live = Live(r.slug, Of(r.slug));
                shown.Add(live == null ? r : r.With(new RowBuild(live)));
            }
            var have = new HashSet<string>(rows.Select(r => r.slug));
            foreach (var m in (_foundFor == q ? _found : null) ?? new List<SearchMatch>())
                if (have.Add(m.Slug)) shown.Add(BuildRow(m.Slug, m, Of(m.Slug)));
            foreach (var s in _starts)
                if (have.Add(s.Match.Slug)) shown.Add(BuildRow(s.Match.Slug, s.Match, Of(s.Match.Slug)));
            foreach (var b in newest)
                if (have.Add(b.Slug)) shown.Add(BuildRow(b.Slug, null, b));
            return shown;
        }

        /// <summary>The line under the matches for the ones the search left out as unbuildable; "" for none.</summary>
        public string SkippedLine(string query) =>
            _found != null && _foundFor == query.Trim() ? SkippedNote(_skipped, _found.Count > 0) : "";

        /// <summary><paramref name="listed"/>: whether any match was listed, so the line says "more" only after some.</summary>
        public static string SkippedNote(int skipped, bool listed)
        {
            if (skipped <= 0) return "";
            string areas = skipped == 1 ? "ski area" : "ski areas";
            return $"{skipped}{(listed ? " more" : "")} {areas} found that can't be built yet " +
                "(no runs or lifts mapped, or no OpenStreetMap or Skimap.org id).";
        }

        /// <summary>"boston-mills" reads "Boston Mills", for a build whose resort the game knows only by its slug.</summary>
        public static string SlugName(string slug) =>
            string.Join(" ", slug.Split('-').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)));

        /// <summary>The service's build of the slug when it is the resort's latest: not older than a Build it from here.</summary>
        BuildInfo Live(string slug, BuildInfo listed)
        {
            var start = _starts.Find(s => s.Match.Slug == slug);
            if (listed == null || start == null) return listed;
            // a Build it newer than the listed run: its own run has not shown up yet, or its start failed
            return start.State != StartState.Starting && listed.Started >= start.At - BuildWatch.ClockSlack ? listed : null;
        }

        /// <summary>A resort to build: a search match, a Build it of this session, or a build the watcher lists.</summary>
        Row BuildRow(string slug, SearchMatch match, BuildInfo listed)
        {
            var start = _starts.Find(s => s.Match.Slug == slug);
            var row = new Row
            {
                slug = slug, name = match?.Name ?? SlugName(slug), detail = match == null ? "" : Detail(match), act = RowAct.none,
            };
            var live = Live(slug, listed);
            if (live != null)
            {
                row.build = new RowBuild(live);
                // a failed build can be tried again when there is a match to build from
                bool again = live.State == BuildState.Failed && match != null;
                row.note = again ? $"{row.build.Label}. Build it again" : row.build.Label;
                if (again) row.act = RowAct.build;
                return row;
            }
            row.note = start == null ? "Build it"
                : start.State == StartState.Starting ? "Starting..."
                : start.State == StartState.Started ? "Build started" : "Build failed";
            if ((start == null || start.State == StartState.Failed) && match != null) row.act = RowAct.build;
            return row;
        }

        /// <summary>"Ohio, US, 9 runs, 9 lifts"</summary>
        static string Detail(SearchMatch m)
        {
            string place = string.Join(", ", new[] { m.Region, m.Country }.Where(s => !string.IsNullOrEmpty(s)));
            return string.Join(", ", new[] { place, $"{m.Runs} runs, {m.Lifts} lifts" }.Where(s => s != ""));
        }
    }
}
