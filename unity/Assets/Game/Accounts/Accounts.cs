using System;
using System.IO;
using System.Net.Http;
using UnityEngine;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// U-78: the one account service. The config is the gitignored <c>Resources/SnowboardAnywhere/firebase.json</c>
    /// (written by <c>tools/firebase_config.mjs</c>); without it the account is unavailable and the game plays as a
    /// guest. The refresh token is saved per OS user under <c>Application.persistentDataPath/account/</c>,
    /// DPAPI-encrypted on Windows. The main menu's corner line opens its panel (<see cref="AccountPanel"/>).
    /// </summary>
    public static class Accounts
    {
        static FirebaseAccount shared;
        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        /// <summary>the account, made (and its saved session restored) on first use</summary>
        public static FirebaseAccount Service
        {
            get
            {
                if (shared != null) return shared;
                shared = Create();
                shared.Changed += s => Debug.Log(s.Kind == AccountKind.SignedIn
                    ? $"Accounts: signed in as {s.Player.WhoLine} (role {s.Player.Role}, providers {string.Join(", ", s.Player.Providers)})"
                    : $"Accounts: {s.Kind}");
                _ = shared.Restore();
                return shared;
            }
        }

        static FirebaseAccount Create()
        {
            var asset = Resources.Load<TextAsset>("SnowboardAnywhere/firebase");
            FirebaseConfig config = null;
            try { config = asset == null ? null : FirebaseConfig.Parse(asset.text); }
            catch (FormatException e) { Debug.LogWarning($"Accounts: firebase.json does not parse ({e.Message})"); }
            if (config == null) return FirebaseAccount.Unavailable("Sign-in is off: this build has no Firebase config. You can play as a guest.");
            var store = new FileTokenStore(Path.Combine(Application.persistentDataPath, "account", "refresh-token"));
            return new FirebaseAccount(new FirebaseRest(config, Http), new GitHubDevice(Http), store);
        }
    }
}
