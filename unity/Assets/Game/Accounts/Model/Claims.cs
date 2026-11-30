using System;
using System.Collections.Generic;
using System.Text;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>U-78: reads a Firebase ID token's claims and builds the Player (TS game/src/account/claims.ts).
    /// The token is read, not verified: it came straight from Google over TLS, and every gate that matters
    /// (the build routes) verifies it server side. Fail closed: anything unreadable is a player.</summary>
    public static class Claims
    {
        public const string RoleMaintainer = "maintainer";

        /// <summary>the JWT's payload as a JSON object; empty when the token does not parse</summary>
        public static Dictionary<string, object> Decode(string jwt)
        {
            try
            {
                var parts = jwt.Split('.');
                if (parts.Length != 3) return new Dictionary<string, object>();
                string b64 = parts[1].Replace('-', '+').Replace('_', '/');
                b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
                return Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64))) as Dictionary<string, object>
                    ?? new Dictionary<string, object>();
            }
            catch (FormatException) { return new Dictionary<string, object>(); }
        }

        /// <summary>TS playerFromUser: role maintainer only for that exact string, the number only for an integer
        /// 0 or more, and a blank name reads "Player". A token for another project reads as no claims.</summary>
        public static Player PlayerFrom(UserInfo user, Dictionary<string, object> claims, string projectId)
        {
            if (!(claims.TryGetValue("aud", out var aud) && aud as string == projectId)) claims = new Dictionary<string, object>();
            int? number = null;
            if (claims.TryGetValue("player", out var n) && n is double d && d >= 0 && d == Math.Floor(d) && d <= int.MaxValue) number = (int)d;
            string name = (user.DisplayName ?? "").Trim();
            return new Player
            {
                Uid = user.Uid,
                PlayerNumber = number,
                DisplayName = name == "" ? "Player" : name,
                Role = claims.TryGetValue("role", out var r) && r as string == RoleMaintainer ? Role.Maintainer : Role.Player,
                Providers = user.Providers,
                Email = user.Email,
            };
        }
    }
}
