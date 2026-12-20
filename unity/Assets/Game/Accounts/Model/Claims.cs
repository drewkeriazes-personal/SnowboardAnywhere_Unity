using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>The ID token's claims the game reads; a claim that is missing or of another type is null.</summary>
    public sealed class TokenClaims
    {
        [JsonProperty("aud")] public string Audience;
        [JsonProperty("role")] public string Role;
        /// <summary>the raw claim: TS takes it only when it is a JSON number (typeof 'number'), never a numeric string</summary>
        [JsonProperty("player")] public JToken Player;
    }

    /// <summary>U-78: reads a Firebase ID token's claims and builds the Player (TS game/src/account/claims.ts).
    /// The token is read, not verified: it came straight from Google over TLS, and every gate that matters
    /// (the build routes) verifies it server side. Fail closed: anything unreadable is a player.</summary>
    public static class Claims
    {
        public const string RoleMaintainer = "maintainer";

        /// <summary>the JWT's payload claims; no claims when the token or its payload does not parse</summary>
        public static TokenClaims Decode(string jwt)
        {
            var parts = jwt.Split('.');
            if (parts.Length != 3) return new TokenClaims();
            string b64 = parts[1].Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            try { return Rest.Parse<TokenClaims>(Encoding.UTF8.GetString(Convert.FromBase64String(b64))) ?? new TokenClaims(); }
            catch (FormatException) { return new TokenClaims(); }
        }

        /// <summary>TS playerFromUser: role maintainer only for that exact string, the number only for an integer
        /// 0 or more, and a blank name reads "Player". A token for another project reads as no claims.</summary>
        public static Player PlayerFrom(UserInfo user, TokenClaims claims, string projectId)
        {
            if (claims.Audience != projectId) claims = new TokenClaims();
            int? number = null;
            var n = claims.Player;
            if (n != null && (n.Type == JTokenType.Integer || n.Type == JTokenType.Float))
            {
                double d = (double)n;
                if (d >= 0 && d == Math.Floor(d) && d <= int.MaxValue) number = (int)d;
            }
            string name = (user.DisplayName ?? "").Trim();
            return new Player
            {
                Uid = user.Uid,
                PlayerNumber = number,
                DisplayName = name == "" ? "Player" : name,
                Role = claims.Role == RoleMaintainer ? Role.Maintainer : Role.Player,
                Providers = user.Providers,
                Email = user.Email,
            };
        }
    }
}
