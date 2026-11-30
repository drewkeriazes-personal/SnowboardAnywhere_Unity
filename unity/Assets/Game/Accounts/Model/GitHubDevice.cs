using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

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

        /// <summary>GitHub answers errors with 200 and an "error" field; map the ones the flow can meet.</summary>
        static void Check(int status, Dictionary<string, object> body)
        {
            string error = Rest.Str(body, "error");
            if (error == "" && status >= 200 && status < 300 && body != null) return;
            switch (error)
            {
                case "authorization_pending": case "slow_down": return; // Wait handles these
                case "device_flow_disabled": throw new AuthException(AuthErrors.DeviceFlowDisabled);
                case "access_denied": throw new AuthException("auth/user-cancelled");
                case "expired_token": throw new AuthException(AuthErrors.DeviceCodeExpired);
            }
            throw new AuthException(error != "" ? "github/" + error.Replace('_', '-') : $"github/http-{status}");
        }

        Task<Dictionary<string, object>> Post(string url, Dictionary<string, string> form) =>
            Rest.Post(http, url, new FormUrlEncodedContent(form), null, Check);

        public async Task<DeviceCode> Start(string clientId)
        {
            var o = await Post(CodeUrl, new Dictionary<string, string> { ["client_id"] = clientId, ["scope"] = "user:email" });
            return new DeviceCode
            {
                Code = Rest.Str(o, "device_code"),
                UserCode = Rest.Str(o, "user_code"),
                VerificationUri = Rest.Str(o, "verification_uri"),
                Interval = o.TryGetValue("interval", out var i) && i is double d ? (int)d : 5,
                ExpiresAt = now().AddSeconds(o.TryGetValue("expires_in", out var e) && e is double x ? x : 900),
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
                Dictionary<string, object> o;
                try
                {
                    o = await Post(TokenUrl, new Dictionary<string, string>
                    {
                        ["client_id"] = clientId,
                        ["device_code"] = code.Code,
                        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                    });
                }
                catch (AuthException e) when (e.Code == AuthErrors.Network) { continue; } // one dropped poll: ask again until the code expires
                string token = Rest.Str(o, "access_token");
                if (token != "") return token;
                if (Rest.Str(o, "error") == "slow_down")
                    interval = o.TryGetValue("interval", out var i) && i is double d ? (int)d : interval + 5;
            }
        }
    }
}
