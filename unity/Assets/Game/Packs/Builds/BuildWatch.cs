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
    /// or a player. A request that fails, whatever the reason, is asked again a minute later; only an address without the
    /// route (404, 405) turns the watcher off. Run it from one thread, as the account.
    /// </summary>
    public sealed class BuildWatch
    {
        public static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);
        /// <summary>After a failed request (no service, gh down, no token, a throw) it asks again this much later.</summary>
        public static readonly TimeSpan Retry = TimeSpan.FromSeconds(60);
        /// <summary>A Build it just started keeps it asking this long for the run to show up.</summary>
        public static readonly TimeSpan ExpectFor = TimeSpan.FromMinutes(3);
        /// <summary>How far GitHub's clock (a run's start) may be behind this PC's when matching a Build it to its run.</summary>
        public static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(2);

        readonly IAccount _account;
        readonly BuildItClient _client;
        readonly Func<DateTimeOffset> _now;
        readonly Func<TimeSpan, Action, Action> _after;
        readonly Action<Exception> _log;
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
        /// <param name="log">Told of every exception the watch caught: its own requests' and its listeners'.</param>
        public BuildWatch(IAccount account, BuildItClient client, Func<DateTimeOffset> now = null,
            Func<TimeSpan, Action, Action> after = null, Action<Exception> log = null)
        {
            _account = account;
            _client = client;
            _now = now ?? (() => DateTimeOffset.UtcNow);
            _after = after ?? After;
            _log = log;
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
                int epoch = _epoch;
                try { await Ask(); }
                catch (Exception e)
                {
                    _log?.Invoke(e);
                    // a request for the old account must not replace the new one's timer
                    if (epoch == _epoch) Failed(e.Message);
                }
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

        void Failed(string error)
        {
            LastError = error;
            Schedule(Retry);
        }

        async Task Ask()
        {
            int epoch = _epoch;
            string token = await _account.IdToken();
            if (epoch != _epoch || !Active) return;
            if (token == null)
            {
                // still signed in, so the token needed a refresh and there was no connection
                Failed("no ID token");
                return;
            }
            var reply = await _client.Builds(token);
            if (epoch != _epoch) return;
            if (reply.Status == 0)
            {
                Failed(reply.Error);
                return;
            }
            if (!Active) return;
            if (reply.Status == 404 || reply.Status == 405)
            {
                // no builds route at this address: off until the next scene load, quietly
                _gone = true;
                LastError = "";
                return;
            }
            // no body: a page from something in between, such as a proxy's 502
            string error = reply.Body?.Error ?? $"HTTP {reply.Status}";
            // 401 and 403: the service does not take this session as a maintainer's, so wait for the account to change
            if (reply.Status == 401 || reply.Status == 403)
            {
                LastError = error;
                return;
            }
            var builds = reply.Body?.Builds();
            if (reply.Status != 200 || builds == null)
            {
                Failed(error);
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
            if (Changed == null || (changes.Count == 0 && !dropped)) return;
            // one by one: a listener that throws must not cost the others this change, which is not told again
            foreach (Action<IReadOnlyList<BuildInfo>, IReadOnlyList<BuildChange>> listener in Changed.GetInvocationList())
            {
                try { listener(next, changes); }
                catch (Exception e) { _log?.Invoke(e); }
            }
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
