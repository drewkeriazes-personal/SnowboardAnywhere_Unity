using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.BuildIt
{
    /// <summary>Who sent a request, as Firebase says. Player is the player number, null when the account has none.</summary>
    public sealed class VerifiedAccount
    {
        public string Uid { get; }
        public Role Role { get; }
        public int? Player { get; }

        public VerifiedAccount(string uid, Role role, int? player = null)
        {
            Uid = uid;
            Role = role;
            Player = player;
        }
    }

    public interface ITokenVerifier
    {
        /// <summary>Whether the Admin key is in place; read on each use, so a key added later needs no restart.</summary>
        bool Configured { get; }
        /// <summary>For the console only, never for a reply.</summary>
        string KeyPath { get; }
        /// <summary>Throws for any token it does not accept: bad, expired, revoked, another project's, empty.</summary>
        Task<VerifiedAccount> Verify(string token);
    }

    /// <summary>The claim rules of game/tools/accounts/verifier.mjs, over a verified token's claims.</summary>
    public static class TokenClaims
    {
        /// <summary>Role maintainer only for that exact string; a player number only for an integer 0 or more.</summary>
        public static VerifiedAccount Account(string uid, JObject claims)
        {
            bool maintainer = claims["role"]?.Type == JTokenType.String && (string)claims["role"] == Claims.RoleMaintainer;
            var n = claims["player"];
            bool number = n != null && (n.Type == JTokenType.Integer || n.Type == JTokenType.Float);
            double value = number ? (double)n : -1;
            bool whole = value >= 0 && value == Math.Floor(value) && value <= int.MaxValue;
            return new VerifiedAccount(uid, maintainer ? Role.Maintainer : Role.Player, whole ? (int)value : (int?)null);
        }

        /// <summary>
        /// A token of an account whose only way in is an email and password that was never verified. The game never
        /// opens such an account; this turns away a token got some other way too. An account with another method
        /// linked was opened by that method and passes.
        /// </summary>
        public static bool HeldForVerification(JObject claims)
        {
            var identities = (claims["firebase"] as JObject)?["identities"] as JObject;
            var ids = identities?.Properties().Select(p => p.Name).ToList();
            bool verified = claims["email_verified"]?.Type == JTokenType.Boolean && (bool)claims["email_verified"];
            return !verified && ids != null && ids.Count > 0 && ids.All(id => id == "email");
        }
    }

    /// <summary>
    /// The real verifier: the Firebase Admin SDK over a service-account key that stays outside every checkout
    /// (<c>SBA_FIREBASE_ADMIN_KEY</c>, else <c>~/.snowboardanywhere/firebase-admin-key.json</c>, the TS dev server's
    /// file). Tokens are checked for revocation too.
    /// </summary>
    public sealed class FirebaseVerifier : ITokenVerifier
    {
        const string AppName = "sba-build-it";
        readonly object _gate = new object();
        FirebaseAuth _auth;

        public string KeyPath { get; }
        public bool Configured => File.Exists(KeyPath);

        public FirebaseVerifier(string keyPath) => KeyPath = keyPath;

        public static string DefaultKeyPath(Func<string, string> env)
        {
            string set = env("SBA_FIREBASE_ADMIN_KEY");
            if (!string.IsNullOrWhiteSpace(set)) return set;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".snowboardanywhere", "firebase-admin-key.json");
        }

        public async Task<VerifiedAccount> Verify(string token)
        {
            if (string.IsNullOrEmpty(token)) throw new ArgumentException("no token");
            if (!Configured) throw new InvalidOperationException("accounts are not set up");
            var decoded = await Auth().VerifyIdTokenAsync(token, checkRevoked: true);
            var claims = JObject.FromObject(decoded.Claims);
            if (TokenClaims.HeldForVerification(claims)) throw new InvalidOperationException("email not verified");
            return TokenClaims.Account(decoded.Uid, claims);
        }

        /// <summary>Made on the first verify. A key file that does not load is tried again on the next request, so
        /// fixing the file needs no restart; the console says why, the reply only that the session was not accepted.</summary>
        FirebaseAuth Auth()
        {
            lock (_gate)
            {
                if (_auth != null) return _auth;
                try
                {
                    var key = CredentialFactory.FromFile<ServiceAccountCredential>(KeyPath).ToGoogleCredential();
                    var app = FirebaseApp.GetInstance(AppName) ?? FirebaseApp.Create(new AppOptions { Credential = key }, AppName);
                    return _auth = FirebaseAuth.GetAuth(app);
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"[accounts] the Firebase Admin key at {KeyPath} did not load: {e.Message}");
                    throw;
                }
            }
        }
    }
}
