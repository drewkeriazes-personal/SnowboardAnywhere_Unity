using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>The public client config: the same Firebase project as the TS game. Referer is optional: sent as the
    /// Referer header, so a key restricted to the web game's sites (the TS browser key) also answers the desktop game.</summary>
    public sealed class FirebaseConfig
    {
        public string ApiKey;
        public string ProjectId;
        public string Referer;

        /// <summary>{"apiKey": ..., "projectId": ..., "referer": ...}; null when apiKey or projectId is missing or blank</summary>
        public static FirebaseConfig Parse(string json)
        {
            if (!(Json.Parse(json) is Dictionary<string, object> o)) return null;
            var c = new FirebaseConfig { ApiKey = Rest.Str(o, "apiKey").Trim(), ProjectId = Rest.Str(o, "projectId").Trim(), Referer = Rest.Str(o, "referer").Trim() };
            return c.ApiKey == "" || c.ProjectId == "" ? null : c;
        }
    }

    /// <summary>A Firebase session: the ID token, the refresh token and when the ID token expires.</summary>
    public sealed class Session
    {
        public string Uid;
        public string IdToken;
        public string RefreshToken;
        public DateTimeOffset ExpiresAt;
    }

    /// <summary>accounts:lookup's user</summary>
    public sealed class UserInfo
    {
        public string Uid;
        public string Email;
        public bool EmailVerified;
        public string DisplayName;
        public IReadOnlyList<string> Providers = new string[0];
    }

    /// <summary>JSON over HTTP, shared by Firebase and GitHub. A failed request throws AuthException.</summary>
    static class Rest
    {
        internal static string Str(Dictionary<string, object> o, string k) => o != null && o.TryGetValue(k, out var v) && v is string s ? s : "";

        /// <summary>a flat JSON object of strings and bools</summary>
        internal static string Body(params (string key, object value)[] fields)
        {
            var sb = new StringBuilder("{");
            foreach (var (k, v) in fields)
            {
                if (sb.Length > 1) sb.Append(',');
                Quote(sb, k).Append(':');
                if (v is bool b) sb.Append(b ? "true" : "false"); else Quote(sb, (string)v);
            }
            return sb.Append('}').ToString();
        }

        static StringBuilder Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"');
        }

        /// <summary>POSTs and parses the JSON answer. Status and body go to `check`, which throws on an error answer;
        /// no connection is AuthErrors.Network.</summary>
        internal static async Task<Dictionary<string, object>> Post(HttpClient http, string url, HttpContent content, string referer,
            Action<int, Dictionary<string, object>> check)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            req.Headers.Accept.ParseAdd("application/json");
            if (!string.IsNullOrEmpty(referer)) req.Headers.Referrer = new Uri(referer);
            string text;
            int status;
            try
            {
                using (var res = await http.SendAsync(req))
                {
                    status = (int)res.StatusCode;
                    text = await res.Content.ReadAsStringAsync();
                }
            }
            catch (HttpRequestException) { throw new AuthException(AuthErrors.Network); }
            catch (TaskCanceledException) { throw new AuthException(AuthErrors.Network); } // HttpClient's timeout
            Dictionary<string, object> body;
            try { body = Json.Parse(text) as Dictionary<string, object>; }
            catch (FormatException) { body = null; }
            check(status, body);
            return body ?? new Dictionary<string, object>();
        }
    }

    /// <summary>U-78: the Firebase Auth REST API (identitytoolkit and securetoken), the calls the TS game makes through
    /// the JS SDK. Firebase's Unity SDK is beta on desktop, so the desktop game talks REST to the same project.</summary>
    public sealed class FirebaseRest
    {
        const string Identity = "https://identitytoolkit.googleapis.com/v1/accounts:";
        const string Token = "https://securetoken.googleapis.com/v1/token";
        /// <summary>any URL on an authorized domain; Firebase only checks it, nothing is opened there</summary>
        const string RequestUri = "http://localhost";

        public readonly FirebaseConfig Config;
        readonly HttpClient http;
        readonly Func<DateTimeOffset> now;

        public FirebaseRest(FirebaseConfig config, HttpClient http, Func<DateTimeOffset> now = null)
        {
            Config = config;
            this.http = http;
            this.now = now ?? (() => DateTimeOffset.UtcNow);
        }

        Task<Dictionary<string, object>> Call(string method, string json) =>
            Rest.Post(http, Identity + method + "?key=" + Uri.EscapeDataString(Config.ApiKey),
                new StringContent(json, Encoding.UTF8, "application/json"), Config.Referer, Check);

        static void Check(int status, Dictionary<string, object> body)
        {
            if (status >= 200 && status < 300 && body != null) return;
            var err = body != null && body.TryGetValue("error", out var e) ? e as Dictionary<string, object> : null;
            string message = Rest.Str(err, "message");
            // securetoken answers {"error": {"message": ...}} too; anything unreadable keeps its status
            throw new AuthException(message != "" ? AuthErrors.FromRest(message) : $"auth/http-{status}");
        }

        Session SessionFrom(Dictionary<string, object> o) => new Session
        {
            Uid = Rest.Str(o, "localId"),
            IdToken = Rest.Str(o, "idToken"),
            RefreshToken = Rest.Str(o, "refreshToken"),
            ExpiresAt = now().AddSeconds(double.TryParse(Rest.Str(o, "expiresIn"), out var s) ? s : 3600),
        };

        public async Task<Session> SignInPassword(string email, string password) =>
            SessionFrom(await Call("signInWithPassword", Rest.Body(("email", email), ("password", password), ("returnSecureToken", true))));

        public async Task<Session> SignUp(string email, string password) =>
            SessionFrom(await Call("signUp", Rest.Body(("email", email), ("password", password), ("returnSecureToken", true))));

        /// <summary>signInWithIdp with a GitHub access token (GithubAuthProvider.credential in the JS SDK). With "Link
        /// accounts that use the same email" on, an email another account has comes back as needConfirmation, not an error.</summary>
        public async Task<Session> SignInGitHub(string accessToken)
        {
            var o = await Call("signInWithIdp", Rest.Body(
                ("postBody", "access_token=" + Uri.EscapeDataString(accessToken) + "&providerId=" + Providers.GitHub),
                ("requestUri", RequestUri), ("returnSecureToken", true), ("returnIdpCredential", true)));
            if (o.TryGetValue("needConfirmation", out var nc) && nc is bool b && b) throw new AuthException("auth/account-exists-with-different-credential");
            return SessionFrom(o);
        }

        /// <summary>securetoken's refresh grant: a new ID token (and the refresh token, which may change)</summary>
        public async Task<Session> Refresh(string refreshToken)
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken });
            var o = await Rest.Post(http, Token + "?key=" + Uri.EscapeDataString(Config.ApiKey), form, Config.Referer, Check);
            return new Session
            {
                Uid = Rest.Str(o, "user_id"),
                IdToken = Rest.Str(o, "id_token"),
                RefreshToken = Rest.Str(o, "refresh_token"),
                ExpiresAt = now().AddSeconds(double.TryParse(Rest.Str(o, "expires_in"), out var s) ? s : 3600),
            };
        }

        public async Task<UserInfo> Lookup(string idToken)
        {
            var o = await Call("lookup", Rest.Body(("idToken", idToken)));
            var u = o.TryGetValue("users", out var us) && us is List<object> list && list.Count > 0 ? list[0] as Dictionary<string, object> : null;
            if (u == null) throw new AuthException("auth/user-not-found");
            var providers = u.TryGetValue("providerUserInfo", out var p) && p is List<object> pl
                ? pl.Select(x => Rest.Str(x as Dictionary<string, object>, "providerId")).Where(id => id != "").ToArray()
                : new string[0];
            return new UserInfo
            {
                Uid = Rest.Str(u, "localId"),
                Email = Rest.Str(u, "email") is var e && e != "" ? e : null,
                EmailVerified = u.TryGetValue("emailVerified", out var v) && v is bool b && b,
                DisplayName = Rest.Str(u, "displayName"),
                Providers = providers,
            };
        }

        public Task SendVerification(string idToken) => Call("sendOobCode", Rest.Body(("requestType", "VERIFY_EMAIL"), ("idToken", idToken)));

        public Task SendPasswordReset(string email) => Call("sendOobCode", Rest.Body(("requestType", "PASSWORD_RESET"), ("email", email)));

        /// <summary>The GitHub OAuth app's client id, as Firebase's GitHub provider is set up (read from createAuthUri's
        /// authorize URL), so the device flow asks for the same app the web game's popup does.</summary>
        public async Task<string> GitHubClientId()
        {
            var o = await Call("createAuthUri", Rest.Body(("providerId", Providers.GitHub), ("continueUri", RequestUri)));
            string uri = Rest.Str(o, "authUri");
            int q = uri.IndexOf('?');
            foreach (var pair in q < 0 ? new string[0] : uri.Substring(q + 1).Split('&'))
                if (pair.StartsWith("client_id=", StringComparison.Ordinal)) return Uri.UnescapeDataString(pair.Substring(10));
            throw new AuthException("auth/operation-not-allowed");
        }
    }
}
