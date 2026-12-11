using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>
    /// The resort builds a maintainer started and how each is going, from the Build it service's builds route.
    /// Port of game/src/ui/BuildWatch.ts. Builds keep going on GitHub when the game closes, so it asks when the account
    /// opens and then every 15 s while a build is open, with the resort picker open or not. It asks nothing for a guest
    /// or a player. A service that is not running is asked again a minute later; an address that answers without the
    /// route turns the watcher off. Run it from one thread, as the account.
    /// </summary>
    public sealed class BuildWatch
    {
        public static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);
        /// <summary>After a failed request (no service, gh down) it asks again this much later.</summary>
        public static readonly TimeSpan Retry = TimeSpan.FromSeconds(60);
        /// <summary>A Build it just started keeps it asking this long for the run to show up.</summary>
        public static readonly TimeSpan ExpectFor = TimeSpan.FromMinutes(3);
        /// <summary>How far GitHub's clock (a run's start) may be behind this PC's when matching a Build it to its run.</summary>
        public static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(2);

        readonly IAccount _account;
        readonly BuildItClient _client;
        readonly Func<DateTimeOffset> _now;
        readonly Func<TimeSpan, Action, Action> _after;
        readonly Dictionary<string, DateTimeOffset> _expected = new Dictionary<string, DateTimeOffset>();
        List<BuildInfo> _builds = new List<BuildInfo>();
        Dictionary<long, BuildInfo> _byRun = new Dictionary<long, BuildInfo>();
        Action _cancelTimer;
        Task _inFlight;
        bool _started;
        bool _gone;
        /// <summary>Bumped on stop and on an account change, so an answer for the old account is dropped.</summary>
        int _epoch;
        int _asks;

        /// <summary>The last request's failure, "" when it worked.</summary>
        public string LastError { get; private set; } = "";
        /// <summary>A signed-in maintainer, at an address that has the route as far as the game knows.</summary>
        public bool Active => _started && !_gone && _account.State.IsMaintainer;
        /// <summary>What the last answer said, newest first.</summary>
        public IReadOnlyList<BuildInfo> Builds => _builds;

        /// <summary>Every answer that changed something: all the builds, and what changed.</summary>
        public event Action<IReadOnlyList<BuildInfo>, IReadOnlyList<BuildChange>> Changed;

        /// <param name="after">Runs the action once after the wait and returns its cancel (tests step it by hand).</param>
        public BuildWatch(IAccount account, BuildItClient client, Func<DateTimeOffset> now = null,
            Func<TimeSpan, Action, Action> after = null)
        {
            _account = account;
            _client = client;
            _now = now ?? (() => DateTimeOffset.UtcNow);
            _after = after ?? After;
        }

        public void Start()
        {
            if (_started) return;
            _started = true;
            _account.Changed += OnAccount;
            AccountChanged();
        }

        public void Stop()
        {
            _started = false;
            _epoch++;
            _account.Changed -= OnAccount;
            Unschedule();
        }

        /// <summary>Build it just started: ask now, and keep asking until its run shows up.</summary>
        public void Expect(string slug)
        {
            _expected[slug] = _now();
            _ = AskAgain();
        }

        /// <summary>A request already out may have left before the build started, so ask once it is in.</summary>
        async Task AskAgain()
        {
            if (_inFlight != null) await _inFlight;
            await Refresh();
        }

        /// <summary>Ask now, unless a request is out already; done when the answer is in.</summary>
        public Task Refresh()
        {
            if (!Active) return Task.CompletedTask;
            if (_inFlight != null) return _inFlight;
            Unschedule();
            int ask = ++_asks;
            var task = Run();
            if (!task.IsCompleted) _inFlight = task;
            return task;

            async Task Run()
            {
                try { await Ask(); }
                finally { if (_asks == ask) _inFlight = null; }
            }
        }

        void OnAccount(AccountState state) => AccountChanged();

        void AccountChanged()
        {
            _epoch++;
            Unschedule();
            _inFlight = null;
            if (!Active)
            {
                // signed out, or not a maintainer: forget what the last account saw
                _expected.Clear();
                if (_builds.Count > 0) Apply(new List<BuildInfo>());
                return;
            }
            _ = Refresh();
        }

        void Unschedule()
        {
            _cancelTimer?.Invoke();
            _cancelTimer = null;
        }

        void Schedule(TimeSpan wait)
        {
            Unschedule();
            if (!Active) return;
            _cancelTimer = _after(wait, () =>
            {
                _cancelTimer = null;
                _ = Refresh();
            });
        }

        async Task Ask()
        {
            int epoch = _epoch;
            string token;
            try { token = await _account.IdToken(); }
            catch (Exception) { token = null; }
            if (epoch != _epoch || !Active || token == null) return;
            var reply = await _client.Builds(token);
            if (epoch != _epoch) return;
            if (reply.Status == 0)
            {
                LastError = reply.Error;
                Schedule(Retry);
                return;
            }
            if (!Active) return;
            if (reply.Body == null || reply.Status == 404 || reply.Status == 405)
            {
                // no builds route at this address (not JSON, or not found): off for this run of the game, quietly
                _gone = true;
                LastError = "";
                return;
            }
            var builds = reply.Body.Builds();
            LastError = reply.Body.Error ?? $"HTTP {reply.Status}";
            // 401 and 403: the service does not take this session as a maintainer's, so wait for the account to change
            if (reply.Status == 401 || reply.Status == 403) return;
            if (reply.Status != 200 || builds == null)
            {
                Schedule(Retry);
                return;
            }
            LastError = "";
            Apply(builds);
            var now = _now();
            foreach (var (slug, at) in _expected.ToList())
            {
                bool listed = _builds.Any(b => b.Slug == slug && b.Started >= at - ClockSlack);
                if (listed || now - at > ExpectFor) _expected.Remove(slug);
            }
            if (_builds.Any(b => b.IsOpen) || _expected.Count > 0) Schedule(Poll);
        }

        void Apply(List<BuildInfo> next)
        {
            var changes = new List<BuildChange>();
            var byRun = new Dictionary<long, BuildInfo>();
            foreach (var b in next)
            {
                byRun[b.RunId] = b;
                _byRun.TryGetValue(b.RunId, out var prev);
                if (prev == null || !prev.SameAs(b)) changes.Add(new BuildChange(b, prev));
            }
            bool dropped = _byRun.Keys.Any(id => !byRun.ContainsKey(id));
            _builds = next;
            _byRun = byRun;
            if (changes.Count > 0 || dropped) Changed?.Invoke(_builds, changes);
        }

        /// <summary>The default timer: the action runs where the caller's awaits come back (Unity's main thread).</summary>
        static Action After(TimeSpan wait, Action then)
        {
            var cancel = new CancellationTokenSource();
            Run();
            return cancel.Cancel;

            async void Run()
            {
                try { await Task.Delay(wait, cancel.Token); }
                catch (OperationCanceledException) { return; }
                then();
            }
        }
    }
}
