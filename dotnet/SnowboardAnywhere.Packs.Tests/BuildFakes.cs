using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Accounts;
using SnowboardAnywhere.Game.Packs;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>a guest, a player or a maintainer, switchable</summary>
    sealed class FakeAccount : IAccount
    {
        public AccountState State { get; private set; }
        public event Action<AccountState> Changed;
        public FakeAccount(Role? role) => State = Of(role);
        /// <summary>set: the token is held back until the test lets it go</summary>
        public TaskCompletionSource<bool> TokenGate;
        /// <summary>signed in, but the token can't be refreshed</summary>
        public bool NoToken;

        public async Task<string> IdToken()
        {
            if (TokenGate != null) await TokenGate.Task;
            return State.Kind == AccountKind.SignedIn && !NoToken ? "tok" : null;
        }

        public void Set(Role? role)
        {
            State = Of(role);
            Changed?.Invoke(State);
        }

        static AccountState Of(Role? role) => role == null ? AccountState.Guest
            : AccountState.SignedIn(new Player { Uid = "u", DisplayName = "D", Role = role.Value, Providers = new string[0] });
    }

    /// <summary>the Build it service's answers in order (the last repeats), and what was asked</summary>
    sealed class FakeService : HttpMessageHandler
    {
        public sealed class Asked { public string Method, Url, Auth, Body; }
        public readonly List<Asked> asked = new List<Asked>();
        readonly Queue<Func<HttpResponseMessage>> answers = new Queue<Func<HttpResponseMessage>>();

        public FakeService Json(string json, int status = 200) => Then(() => Reply(status, json, "application/json"));
        public FakeService Text(string text, int status, string type) => Then(() => Reply(status, text, type));
        public FakeService Down() => Then(() => throw new HttpRequestException("connection refused"));
        /// <summary>a failure the REST helper does not expect</summary>
        public FakeService Throws() => Then(() => throw new ObjectDisposedException("HttpClient"));
        public FakeService Builds(params string[] builds) => Json("{\"builds\":[" + string.Join(",", builds) + "]}");

        FakeService Then(Func<HttpResponseMessage> answer)
        {
            answers.Enqueue(answer);
            return this;
        }

        static HttpResponseMessage Reply(int status, string text, string type) =>
            new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(text, Encoding.UTF8, type) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            asked.Add(new Asked
            {
                Method = req.Method.Method, Url = req.RequestUri.ToString(), Auth = req.Headers.Authorization?.ToString(),
                Body = req.Content?.ReadAsStringAsync().Result,
            });
            try { return Task.FromResult((answers.Count > 1 ? answers.Dequeue() : answers.Peek())()); }
            catch (HttpRequestException e) { return Task.FromException<HttpResponseMessage>(e); }
        }
    }

    /// <summary>a watcher over a fake service, its timers stepped by hand; every answer lands at once, so a test never waits</summary>
    sealed class WatchRig
    {
        public readonly FakeAccount account;
        public readonly FakeService service = new FakeService();
        public readonly BuildItClient client;
        public readonly BuildWatch watch;
        public readonly List<(TimeSpan wait, Action run)> timers = new List<(TimeSpan, Action)>();
        public readonly List<string> changes = new List<string>();
        public readonly List<Exception> logged = new List<Exception>();
        public DateTimeOffset now = DateTimeOffset.Parse("2026-11-13T07:20:00Z");

        public WatchRig(Role? role = Role.Maintainer)
        {
            account = new FakeAccount(role);
            client = new BuildItClient(new HttpClient(service), "http://buildit.test");
            watch = new BuildWatch(account, client, () => now, (wait, run) =>
            {
                var timer = (wait, run);
                timers.Add(timer);
                return () => timers.Remove(timer);
            }, logged.Add);
            watch.Changed += (all, ch) => changes.Add(string.Join(",", ch.Select(Line)));
        }

        static string Line(BuildChange c)
        {
            string stage = c.Build.Stage is BuildStage s ? ":" + BuildInfo.Name(s) : "";
            return $"{c.Build.Slug}:{(c.Prev == null ? "-" : Wire(c.Prev.State))}>{Wire(c.Build.State)}{stage}";
        }

        static string Wire(BuildState s) => s.ToString().ToLowerInvariant();

        /// <summary>run the next timer; its wait</summary>
        public TimeSpan Tick()
        {
            var t = timers[0];
            timers.RemoveAt(0);
            t.run();
            return t.wait;
        }

        /// <summary>one entry of the builds route</summary>
        public static string Info(string slug, long run, string state, string extra = "", string at = "2026-11-13T07:10:00Z") =>
            $"{{\"slug\":\"{slug}\",\"runId\":{run},\"url\":\"https://github.com/x/runs/{run}\"," +
            $"\"state\":\"{state}\",\"at\":\"{at}\"{extra}}}";
    }
}
