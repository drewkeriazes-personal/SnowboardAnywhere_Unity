using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>What the player types at GitHub: UserCode at VerificationUri.</summary>
    public sealed class DeviceCode
    {
        public string Code;
        public string UserCode;
        public string VerificationUri;
        public int Interval;
        public DateTimeOffset ExpiresAt;
    }

    /// <summary>U-78: GitHub's device flow (RFC 8628) for the GitHub access token that signInWithIdp takes.
    /// A loopback redirect can't work for this project: Firebase's GitHub OAuth app has one callback URL, the
    /// firebaseapp.com handler the web popup uses, and GitHub refuses any other redirect host. The device flow needs
    /// only the public client id, once Device Flow is turned on in that OAuth app's settings.</summary>
    public sealed class GitHubDevice
    {
        const string CodeUrl = "https://github.com/login/device/code";
        const string TokenUrl = "https://github.com/login/oauth/access_token";

        readonly HttpClient http;
        readonly Func<TimeSpan, CancellationToken, Task> delay;
        readonly Func<DateTimeOffset> now;

        public GitHubDevice(HttpClient http, Func<TimeSpan, CancellationToken, Task> delay = null, Func<DateTimeOffset> now = null)
        {
            this.http = http;
            this.delay = delay ?? Task.Delay;
            this.now = now ?? (() => DateTimeOffset.UtcNow);
        }

        sealed class Answer
        {
            public string Error { get; set; }
            [JsonProperty("device_code")] public string DeviceCode { get; set; }
            [JsonProperty("user_code")] public string UserCode { get; set; }
            [JsonProperty("verification_uri")] public string VerificationUri { get; set; }
            [JsonProperty("access_token")] public string AccessToken { get; set; }
            public double? Interval { get; set; }
            [JsonProperty("expires_in")] public double? ExpiresIn { get; set; }
        }

        /// <summary>GitHub answers errors with 200 and an "error" field; the ones the flow can meet get their own
        /// codes. authorization_pending and slow_down come back for Wait to handle.</summary>
        async Task<Answer> Post(string url, Dictionary<string, string> form)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
            var reply = await Rest.Send<Answer>(http, request);
            if (reply.Status == 0) throw new AuthException(AuthErrors.Network);
            string error = reply.Body?.Error ?? "";
            if (error == "" && reply.Ok) return reply.Body;
            switch (error)
            {
                case "authorization_pending": case "slow_down": return reply.Body;
                case "device_flow_disabled": throw new AuthException(AuthErrors.DeviceFlowDisabled);
                case "access_denied": throw new AuthException("auth/user-cancelled");
                case "expired_token": throw new AuthException(AuthErrors.DeviceCodeExpired);
            }
            throw new AuthException(error != "" ? "github/" + error.Replace('_', '-') : $"github/http-{reply.Status}");
        }

        public async Task<DeviceCode> Start(string clientId)
        {
            var a = await Post(CodeUrl, new Dictionary<string, string> { ["client_id"] = clientId, ["scope"] = "user:email" });
            return new DeviceCode
            {
                Code = a.DeviceCode ?? "",
                UserCode = a.UserCode ?? "",
                VerificationUri = a.VerificationUri ?? "",
                Interval = (int)(a.Interval ?? 5),
                ExpiresAt = now().AddSeconds(a.ExpiresIn ?? 900),
            };
        }

        /// <summary>Polls at GitHub's interval (5 s more after each slow_down) until the player approves, refuses,
        /// or the code expires. A cancel throws OperationCanceledException.</summary>
        public async Task<string> Wait(string clientId, DeviceCode code, CancellationToken ct)
        {
            int interval = Math.Max(code.Interval, 1);
            for (;;)
            {
                await delay(TimeSpan.FromSeconds(interval), ct);
                ct.ThrowIfCancellationRequested();
                if (now() >= code.ExpiresAt) throw new AuthException(AuthErrors.DeviceCodeExpired);
                Answer a;
                try
                {
                    a = await Post(TokenUrl, new Dictionary<string, string>
                    {
                        ["client_id"] = clientId,
                        ["device_code"] = code.Code,
                        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                    });
                }
                catch (AuthException e) when (e.Code == AuthErrors.Network) { continue; } // one dropped poll: ask again until the code expires
                if (!string.IsNullOrEmpty(a.AccessToken)) return a.AccessToken;
                if (a.Error == "slow_down") interval = (int)(a.Interval ?? interval + 5);
            }
        }
    }
}
