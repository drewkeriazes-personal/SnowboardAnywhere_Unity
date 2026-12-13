using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Accounts.Tests
{
    /// <summary>An offline HttpMessageHandler: answers by the first route whose URL fragment matches, in order
    /// (a route with several answers gives them one per call, then repeats the last), and records every request.</summary>
    sealed class FakeHttp : HttpMessageHandler
    {
        public sealed class Sent { public string Url; public string Body; public string Referer; }
        readonly List<(string fragment, Queue<Func<HttpResponseMessage>> answers)> routes = new List<(string, Queue<Func<HttpResponseMessage>>)>();
        public readonly List<Sent> Requests = new List<Sent>();

        public FakeHttp On(string fragment, int status, string json) => On(fragment, () => Reply(status, json));

        public FakeHttp On(string fragment, Func<HttpResponseMessage> answer)
        {
            var r = routes.FirstOrDefault(x => x.fragment == fragment);
            if (r.answers == null) routes.Add((fragment, r.answers = new Queue<Func<HttpResponseMessage>>()));
            r.answers.Enqueue(answer);
            return this;
        }

        /// <summary>forgets every route (the requests stay recorded), so the next call's answers are set anew</summary>
        public FakeHttp Clear() { routes.Clear(); return this; }

        public FakeHttp Error(string fragment, string message, int status = 400) =>
            On(fragment, status, "{\"error\":{\"code\":" + status + ",\"message\":\"" + message + "\"}}");

        static HttpResponseMessage Reply(int status, string json) =>
            new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public IEnumerable<Sent> To(string fragment) => Requests.Where(r => r.Url.Contains(fragment));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            await Task.Yield(); // answer off the caller's stack, as a real socket does
            Requests.Add(new Sent
            {
                Url = req.RequestUri.ToString(),
                Body = req.Content == null ? "" : await req.Content.ReadAsStringAsync(),
                Referer = req.Headers.Referrer?.ToString(),
            });
            foreach (var (fragment, answers) in routes)
            {
                if (!req.RequestUri.ToString().Contains(fragment)) continue;
                var a = answers.Count > 1 ? answers.Dequeue() : answers.Peek();
                return a();
            }
            throw new InvalidOperationException("no fake route for " + req.RequestUri);
        }
    }

    sealed class MemoryStore : ITokenStore
    {
        public string Token;
        public string Load() => Token;
        public void Save(string t) => Token = t;
        public void Clear() => Token = null;
    }

    static class Jwt
    {
        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        /// <summary>an unsigned token with this payload, the shape Firebase's ID tokens have</summary>
        public static string Make(string payloadJson) => B64("{\"alg\":\"RS256\",\"typ\":\"JWT\"}") + "." + B64(payloadJson) + ".c2ln";

        public static string Id(string uid, string extra = "", string aud = "test-project") =>
            Make("{\"aud\":\"" + aud + "\",\"user_id\":\"" + uid + "\",\"exp\":2000000000" + extra + "}");
    }

    /// <summary>Canned Firebase answers for a fake project, "test-project", with the accounts the tests use.</summary>
    static class Fb
    {
        public static readonly FirebaseConfig Config = new FirebaseConfig { ApiKey = "test-key", ProjectId = "test-project" };

        public static string Session(string uid, string idToken, string refresh = "refresh-1", int expiresIn = 3600) =>
            "{\"localId\":\"" + uid + "\",\"idToken\":\"" + idToken + "\",\"refreshToken\":\"" + refresh + "\",\"expiresIn\":\"" + expiresIn + "\"}";

        public static string Refreshed(string uid, string idToken, string refresh = "refresh-2", int expiresIn = 3600) =>
            "{\"user_id\":\"" + uid + "\",\"id_token\":\"" + idToken + "\",\"refresh_token\":\"" + refresh + "\",\"expires_in\":\"" + expiresIn + "\"}";

        public static string User(string uid, string email, bool verified, string name, params string[] providers) =>
            "{\"users\":[{\"localId\":\"" + uid + "\"," + (email == null ? "" : "\"email\":\"" + email + "\",") + "\"emailVerified\":" + (verified ? "true" : "false") +
            ",\"displayName\":\"" + name + "\",\"providerUserInfo\":[" + string.Join(",", providers.Select(p => "{\"providerId\":\"" + p + "\"}")) + "]}]}";
    }
}
