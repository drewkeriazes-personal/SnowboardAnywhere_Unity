using System;
using System.IO;
using System.Net.Http;
using SnowboardAnywhere.Game.Options;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// U-78: the one account service, and the <c>-accounts</c> player flag that shows the sign-in panel over whatever
    /// scene is running. The config is the gitignored <c>Resources/SnowboardAnywhere/firebase.json</c> (written by
    /// <c>tools/firebase_config.mjs</c>); without it the account is unavailable and the game plays as a guest. The
    /// refresh token is saved per OS user under <c>Application.persistentDataPath/account/</c>, DPAPI-encrypted on Windows.
    /// The panel mounts standalone on its own UIDocument until the main menu (U-71) gives it a place.
    /// </summary>
    public sealed class Accounts : MonoBehaviour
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromFlag()
        {
            if (GameOptions.Current.Accounts) ShowPanel();
        }

        /// <summary>Shows the sign-in panel (once) in the running game.</summary>
        public static void ShowPanel()
        {
            if (FindAnyObjectByType<Accounts>() != null) return;
            var go = new GameObject("Accounts (U-78)");
            DontDestroyOnLoad(go);
            go.AddComponent<Accounts>();
        }

        AccountPanel panel;

        void Awake()
        {
            var doc = gameObject.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/AccountsTheme");
            ps.sortingOrder = 100;
            doc.panelSettings = ps;
            panel = new AccountPanel(Service);
            doc.rootVisualElement.Add(panel.Root);
        }

        void OnDestroy() => panel?.Dispose();
    }
}
