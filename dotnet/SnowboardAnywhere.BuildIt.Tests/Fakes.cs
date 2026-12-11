using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.BuildIt;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.BuildIt.Tests
{
    /// <summary>a fixed table of tokens; any other token is refused</summary>
    sealed class FakeVerifier : ITokenVerifier
    {
        public const string Drew = "tok-drew", Player = "tok-p", Odd = "tok-odd";
        static readonly Dictionary<string, VerifiedAccount> Tokens = new Dictionary<string, VerifiedAccount>
        {
            [Drew] = new VerifiedAccount("u-drew", Role.Maintainer, 1),
            [Player] = new VerifiedAccount("u-p", Role.Player),
            [Odd] = new VerifiedAccount("bad uid with spaces", Role.Maintainer),
        };

        public bool Configured { get; set; } = true;
        public string KeyPath => "C:/secret/place/key.json";

        public Task<VerifiedAccount> Verify(string token) =>
            Tokens.TryGetValue(token, out var account) ? Task.FromResult(account) : throw new InvalidOperationException("unknown token");
    }

    /// <summary>stands in for gh and Python: records each call and answers by gh's first two words, or as the test says</summary>
    sealed class FakeRunner : ICommandRunner
    {
        public sealed class Call
        {
            public string Command, Cwd;
            public string[] Args;
            public TimeSpan Timeout;
            public string Kind => $"{Args[0]} {Args[1]}";
        }

        public readonly List<Call> Calls = new List<Call>();
        /// <summary>gh's answers by "run list", "run view", "pr list", "workflow run"</summary>
        public readonly Dictionary<string, Func<string[], Task<CommandResult>>> Gh = new Dictionary<string, Func<string[],
            Task<CommandResult>>>();
        /// <summary>every other command's answer (Python)</summary>
        public Func<CommandResult> Other = () => Ok("");

        public static CommandResult Ok(string stdout) => new CommandResult { ExitCode = 0, Stdout = stdout };
        public static CommandResult Fail(string stderr, int code = 1) => new CommandResult { ExitCode = code, Stderr = stderr };
        public static CommandResult Missing(string what) => new CommandResult { NotFound = true, Message = $"spawn {what} ENOENT" };

        public void On(string kind, Func<string[], CommandResult> answer) => Gh[kind] = args => Task.FromResult(answer(args));
        public IEnumerable<string> Kinds => Snapshot().Select(c => c.Kind);
        public List<Call> Snapshot() { lock (Calls) return Calls.ToList(); }
        public void Clear() { lock (Calls) Calls.Clear(); }

        public Task<CommandResult> Run(string command, IReadOnlyList<string> args, string workingDirectory, TimeSpan timeout)
        {
            var call = new Call { Command = command, Args = args.ToArray(), Cwd = workingDirectory, Timeout = timeout };
            lock (Calls) Calls.Add(call);
            if (command != "gh") return Task.FromResult(Other());
            return Gh.TryGetValue(call.Kind, out var answer) ? answer(call.Args)
                : Task.FromResult(Fail($"unexpected gh {string.Join(" ", args)}"));
        }
    }

    /// <summary>what a request to the service came back as</summary>
    sealed class Answer
    {
        public int Status;
        public string Text, ContentType, CacheControl;
        public JToken Json;
        public string Error => (string)Json?["error"];
    }

    /// <summary>the service on a free loopback port, over a fake verifier and a fake runner, with a clock the test moves</summary>
    sealed class ServiceRig : IAsyncDisposable
    {
        public readonly FakeVerifier Verifier = new FakeVerifier();
        public readonly FakeRunner Runner = new FakeRunner();
        public readonly HttpClient Http = new HttpClient();
        public readonly string Temp = Path.Combine(Path.GetTempPath(), "sba-buildit-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public readonly string MapPacker;
        public DateTimeOffset Now = DateTimeOffset.FromUnixTimeMilliseconds(1_000_000);
        public ResortService Service { get; private set; }
        public string Url { get; private set; }
        WebApplication _app;

        ServiceRig()
        {
            MapPacker = Path.Combine(Temp, "MapPacker");
            Directory.CreateDirectory(Path.Combine(MapPacker, "pipeline"));
            File.WriteAllText(Path.Combine(MapPacker, "pipeline", "resort.py"), "# stand-in: the fake runner answers for it\n");
        }

        /// <param name="mapPacker">SBA_MAPPACKER; default a temp folder holding pipeline/resort.py</param>
        public static async Task<ServiceRig> Start(string mapPacker = null)
        {
            var rig = new ServiceRig();
            rig.Service = new ResortService(new ServiceOptions
            {
                Verifier = rig.Verifier, Runner = rig.Runner, Now = () => rig.Now, Repo = rig.Temp,
                Env = name => name == "SBA_MAPPACKER" ? mapPacker ?? rig.MapPacker : null,
            });
            rig._app = Program.Listen(rig.Service, 0);
            await rig._app.StartAsync();
            rig.Url = rig._app.Urls.Single();
            return rig;
        }

        public async Task<Answer> Send(HttpMethod method, string path, string token = null, string body = null, string origin = null,
            string cookie = null)
        {
            var request = new HttpRequestMessage(method, Url + path);
            if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (origin != null) request.Headers.Add("Origin", origin);
            if (cookie != null) request.Headers.Add("Cookie", cookie);
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Http.SendAsync(request);
            var answer = new Answer
            {
                Status = (int)response.StatusCode,
                Text = await response.Content.ReadAsStringAsync(),
                ContentType = response.Content.Headers.ContentType?.MediaType,
                CacheControl = response.Headers.CacheControl?.ToString(),
            };
            answer.Json = Rest.Parse<JToken>(answer.Text);
            return answer;
        }

        public Task<Answer> Get(string path, string token = FakeVerifier.Drew, string origin = null) => Send(HttpMethod.Get, path, token,
            origin: origin);
        public Task<Answer> Post(string path, string body, string token = FakeVerifier.Drew, string origin = null, string cookie = null) =>
            Send(HttpMethod.Post, path, token, body, origin, cookie);

        public async ValueTask DisposeAsync()
        {
            await _app.DisposeAsync();
            Http.Dispose();
            try { Directory.Delete(Temp, true); } catch (IOException) { }
        }
    }

    static class Fixtures
    {
        /// <summary>fixtures/buildit/build-progress.json: gh's JSON recorded against MapPacker, one case per state
        /// (copied from the TS repo)</summary>
        public static JObject BuildProgress()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "buildit", "build-progress.json");
                if (File.Exists(p)) return Rest.Parse<JObject>(File.ReadAllText(p));
            }
            throw new FileNotFoundException("fixtures/buildit/build-progress.json");
        }
    }
}
