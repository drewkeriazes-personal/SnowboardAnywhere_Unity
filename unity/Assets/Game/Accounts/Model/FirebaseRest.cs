using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;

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
            FirebaseConfig c;
            try { c = JsonConvert.DeserializeObject<FirebaseConfig>(json, Rest.Settings); }
            catch (JsonReaderException e) { throw new FormatException(e.Message); }
            catch (JsonSerializationException) { return null; }
            if (c == null) return null;
            c.ApiKey = (c.ApiKey ?? "").Trim();
            c.ProjectId = (c.ProjectId ?? "").Trim();
            c.Referer = (c.Referer ?? "").Trim();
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

        class Answer
        {
            public sealed class ErrorBody { public string Message { get; set; } }
            public ErrorBody Error { get; set; }
        }

        /// <summary>identitytoolkit names the session localId, idToken, ...; securetoken user_id, id_token, ...</summary>
        sealed class SessionAnswer : Answer
        {
            public string LocalId { get; set; }
            public string IdToken { get; set; }
            public string RefreshToken { get; set; }
            public string ExpiresIn { get; set; }
            [JsonProperty("user_id")] public string UserId { get; set; }
            [JsonProperty("id_token")] public string IdTokenSnake { get; set; }
            [JsonProperty("refresh_token")] public string RefreshTokenSnake { get; set; }
            [JsonProperty("expires_in")] public string ExpiresInSnake { get; set; }
            public bool NeedConfirmation { get; set; }
        }

        sealed class LookupAnswer : Answer
        {
            public sealed class Provider { public string ProviderId { get; set; } }
            public sealed class User
            {
                public string LocalId { get; set; }
                public string Email { get; set; }
                public string DisplayName { get; set; }
                public bool EmailVerified { get; set; }
                public List<Provider> ProviderUserInfo { get; set; }
            }
            public List<User> Users { get; set; }
        }

        sealed class AuthUriAnswer : Answer { public string AuthUri { get; set; } }

        Task<T> Call<T>(string method, object body) where T : Answer =>
            Post<T>(Identity + method + "?key=" + Uri.EscapeDataString(Config.ApiKey), Rest.Json(body));

        /// <summary>POSTs and reads the answer; an error answer, or none, throws AuthException.</summary>
        async Task<T> Post<T>(string url, HttpContent content) where T : Answer
        {
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            if (!string.IsNullOrEmpty(Config.Referer)) request.Headers.Referrer = new Uri(Config.Referer);
            var reply = await Rest.Send<T>(http, request);
            if (reply.Status == 0) throw new AuthException(AuthErrors.Network);
            if (reply.Ok) return reply.Body;
            // securetoken answers {"error": {"message": ...}} too; anything unreadable keeps its status
            string message = reply.Body?.Error?.Message ?? "";
            throw new AuthException(message != "" ? AuthErrors.FromRest(message) : $"auth/http-{reply.Status}");
        }

        Session SessionFrom(SessionAnswer a) => new Session
        {
            Uid = a.LocalId ?? a.UserId ?? "",
            IdToken = a.IdToken ?? a.IdTokenSnake ?? "",
            RefreshToken = a.RefreshToken ?? a.RefreshTokenSnake ?? "",
            ExpiresAt = now().AddSeconds(double.TryParse(a.ExpiresIn ?? a.ExpiresInSnake, out var s) ? s : 3600),
        };

        public async Task<Session> SignInPassword(string email, string password) =>
            SessionFrom(await Call<SessionAnswer>("signInWithPassword", new { email, password, returnSecureToken = true }));

        public async Task<Session> SignUp(string email, string password) =>
            SessionFrom(await Call<SessionAnswer>("signUp", new { email, password, returnSecureToken = true }));

        /// <summary>signInWithIdp with a GitHub access token (GithubAuthProvider.credential in the JS SDK). With "Link
        /// accounts that use the same email" on, an email another account has comes back as needConfirmation, not an error.</summary>
        public Task<Session> SignInGitHub(string accessToken) => GitHubIdp(accessToken, null);

        /// <summary>Links the GitHub identity to the account `idToken` signs in (signInWithIdp with an ID token, as the JS
        /// SDK's linkWithPopup does). One that belongs to another account answers FEDERATED_USER_ID_ALREADY_LINKED.</summary>
        public Task<Session> LinkGitHub(string idToken, string accessToken) => GitHubIdp(accessToken, idToken);

        async Task<Session> GitHubIdp(string accessToken, string idToken)
        {
            var a = await Call<SessionAnswer>("signInWithIdp", new
            {
                idToken,
                postBody = "access_token=" + Uri.EscapeDataString(accessToken) + "&providerId=" + Providers.GitHub,
                requestUri = RequestUri,
                returnSecureToken = true,
                returnIdpCredential = true,
            });
            if (a.NeedConfirmation) throw new AuthException("auth/account-exists-with-different-credential");
            return SessionFrom(a);
        }

        /// <summary>Adds an email and password to the account `idToken` signs in (accounts:update, the JS SDK's
        /// linkWithCredential). On an account that already has a password this changes it, so the caller checks first.</summary>
        public async Task<Session> LinkPassword(string idToken, string email, string password) =>
            SessionFrom(await Call<SessionAnswer>("update", new { idToken, email, password, returnSecureToken = true }));

        /// <summary>securetoken's refresh grant: a new ID token (and the refresh token, which may change)</summary>
        public async Task<Session> Refresh(string refreshToken)
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken });
            return SessionFrom(await Post<SessionAnswer>(Token + "?key=" + Uri.EscapeDataString(Config.ApiKey), form));
        }

        public async Task<UserInfo> Lookup(string idToken)
        {
            var a = await Call<LookupAnswer>("lookup", new { idToken });
            var u = a.Users?.FirstOrDefault();
            if (u == null) throw new AuthException("auth/user-not-found");
            return new UserInfo
            {
                Uid = u.LocalId ?? "",
                Email = string.IsNullOrEmpty(u.Email) ? null : u.Email,
                EmailVerified = u.EmailVerified,
                DisplayName = u.DisplayName ?? "",
                Providers = (u.ProviderUserInfo ?? new List<LookupAnswer.Provider>())
                    .Select(p => p?.ProviderId).Where(id => !string.IsNullOrEmpty(id)).ToArray(),
            };
        }

        public Task SendVerification(string idToken) => Call<Answer>("sendOobCode", new { requestType = "VERIFY_EMAIL", idToken });

        public Task SendPasswordReset(string email) => Call<Answer>("sendOobCode", new { requestType = "PASSWORD_RESET", email });

        /// <summary>The GitHub OAuth app's client id, as Firebase's GitHub provider is set up (read from createAuthUri's
        /// authorize URL), so the device flow asks for the same app the web game's popup does.</summary>
        public async Task<string> GitHubClientId()
        {
            var a = await Call<AuthUriAnswer>("createAuthUri", new { providerId = Providers.GitHub, continueUri = RequestUri });
            string uri = a.AuthUri ?? "";
            int q = uri.IndexOf('?');
            foreach (var pair in q < 0 ? new string[0] : uri.Substring(q + 1).Split('&'))
                if (pair.StartsWith("client_id=", StringComparison.Ordinal)) return Uri.UnescapeDataString(pair.Substring(10));
            throw new AuthException("auth/operation-not-allowed");
        }
    }
}
