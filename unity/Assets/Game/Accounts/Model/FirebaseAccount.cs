using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// U-78: the account over the Firebase Auth REST API, ported from TS game/src/account/firebaseAccount.ts: email and
    /// password sign-in and sign-up, the verification hold, the password reset email, GitHub (device flow), sign-out,
    /// and the ID token for <c>Authorization: Bearer</c>, refreshed before it expires. Fail closed: anything unreadable
    /// is a player, never a maintainer. Run it from one thread (Unity's main thread); the awaits come back to it.
    /// </summary>
    public sealed class FirebaseAccount : IAccount
    {
        /// <summary>refresh this long before the ID token expires (the JS SDK's margin)</summary>
        public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

        readonly FirebaseRest rest;
        readonly GitHubDevice github;
        readonly ITokenStore store;
        readonly Func<DateTimeOffset> now;
        Session session;
        UserInfo user;
        int seq;
        Task<AuthResult> inFlight;
        Task<Session> refreshing;

        public AccountState State { get; private set; } = AccountState.Pending;
        /// <summary>false when sign-in can't work here (no config); UnavailableReason says why</summary>
        public bool Available => rest != null;
        public string UnavailableReason { get; }
        public event Action<AccountState> Changed;

        public FirebaseAccount(FirebaseRest rest, GitHubDevice github, ITokenStore store, Func<DateTimeOffset> now = null)
        {
            this.rest = rest;
            this.github = github;
            this.store = store;
            this.now = now ?? (() => DateTimeOffset.UtcNow);
            UnavailableReason = "";
        }

        FirebaseAccount(string reason) { UnavailableReason = reason; State = AccountState.Guest; }
        public static FirebaseAccount Unavailable(string reason) => new FirebaseAccount(reason);

        /// <summary>The saved session, if any: refreshed, looked up and opened. No connection keeps the saved token for
        /// next time; a token Firebase refuses (revoked, disabled, deleted) is forgotten.</summary>
        public async Task Restore()
        {
            if (!Available) return;
            string saved = store.Load();
            if (saved == null) { Set(AccountState.Guest); return; }
            int mine = ++seq;
            try
            {
                var s = await rest.Refresh(saved);
                var u = await rest.Lookup(s.IdToken);
                if (mine != seq) return;
                if (Providers.NeedsVerification(u.Providers, u.EmailVerified)) { store.Clear(); Set(AccountState.Guest); return; }
                Open(s, u);
            }
            catch (AuthException e)
            {
                if (mine != seq) return;
                if (AuthErrors.EndsSession(e.Code)) store.Clear();
                Set(AccountState.Guest);
            }
        }

        /// <summary>A second sign-in while one is pending returns the same task.</summary>
        public Task<AuthResult> SignInPassword(string email, string password, bool create) =>
            Once(() => DoPassword(email, password, create));

        /// <summary>GitHub's device flow: `show` gets the code to type at GitHub (open its VerificationUri in the browser),
        /// then this waits for the player to approve it. Cancelling `ct` reads as a cancelled sign-in.</summary>
        public Task<AuthResult> SignInGitHub(Action<DeviceCode> show, CancellationToken ct) =>
            Once(() => DoGitHub(show, ct));

        Task<AuthResult> Once(Func<Task<AuthResult>> go)
        {
            if (!Available) return Task.FromResult(AuthResult.Fail(FailureCode.Unavailable, UnavailableReason));
            if (inFlight == null || inFlight.IsCompleted) inFlight = go();
            return inFlight;
        }

        async Task<AuthResult> DoPassword(string email, string password, bool create)
        {
            string e = (email ?? "").Trim();
            if (e == "") return AuthResult.Fail(FailureCode.InvalidEmail, "Type your email address.");
            if (string.IsNullOrEmpty(password)) return AuthResult.Fail(FailureCode.BadCredentials, "Type your password.");
            Session s;
            UserInfo u;
            try
            {
                s = create ? await rest.SignUp(e, password) : await rest.SignInPassword(e, password);
                u = await rest.Lookup(s.IdToken);
            }
            catch (AuthException x) { return AuthErrors.SignInFailure(x.Code, true); }
            if (Providers.NeedsVerification(u.Providers, u.EmailVerified)) return await HoldForVerification(s, u.Email ?? e, create);
            return Opened(s, u);
        }

        /// <summary>A password-only account with an unverified email: a new verification link goes out and the session
        /// is dropped (never saved), so the account never opens until the link is used.</summary>
        async Task<AuthResult> HoldForVerification(Session s, string to, bool created)
        {
            bool sent = true;
            try { await rest.SendVerification(s.IdToken); } catch (AuthException) { sent = false; }
            Forget();
            string message = created
                ? (sent ? $"Account made. We sent a link to {to}: open it, then sign in here." : $"Account made, but the verification email to {to} did not go out. Sign in again to get a new link.")
                : (sent ? $"Verify your email first: we sent a new link to {to}. Open it, then sign in here." : $"Verify your email first: open the link we sent to {to}, then sign in here.");
            return AuthResult.Fail(FailureCode.Unverified, message);
        }

        async Task<AuthResult> DoGitHub(Action<DeviceCode> show, CancellationToken ct)
        {
            Session s;
            UserInfo u;
            try
            {
                string clientId = await rest.GitHubClientId();
                var code = await github.Start(clientId);
                show(code);
                string token = await github.Wait(clientId, code, ct);
                s = await rest.SignInGitHub(token);
                u = await rest.Lookup(s.IdToken);
            }
            catch (OperationCanceledException) { return AuthResult.Fail(FailureCode.Cancelled, ""); }
            catch (AuthException x) { return AuthErrors.SignInFailure(x.Code, false); }
            return Opened(s, u);
        }

        AuthResult Opened(Session s, UserInfo u)
        {
            ++seq;
            Open(s, u);
            return AuthResult.Success(State.Player);
        }

        void Open(Session s, UserInfo u)
        {
            session = s;
            user = u;
            // a disk that refuses the file still signs in; the session is just not remembered for the next run
            try { store.Save(s.RefreshToken); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { }
            Set(AccountState.SignedIn(Claims.PlayerFrom(u, Claims.Decode(s.IdToken), rest.Config.ProjectId)));
        }

        /// <summary>FEAT-283: a blank or malformed address never goes to Firebase; anything that went in reads ResetSent.</summary>
        public async Task<AuthResult> SendPasswordReset(string email)
        {
            string e = (email ?? "").Trim();
            if (e == "") return AuthResult.Fail(FailureCode.InvalidEmail, "Type your email address above, then press Forgot your password? again.");
            if (!Regex.IsMatch(e, @"^[^@\s]+@[^@\s]+$")) return AuthResult.Fail(FailureCode.InvalidEmail, "That is not an email address.");
            if (!Available) return AuthResult.Fail(FailureCode.Unavailable, UnavailableReason);
            try { await rest.SendPasswordReset(e); }
            catch (AuthException x) { return AuthErrors.ResetFailure(x.Code); }
            return AuthResult.Success(null, AuthErrors.ResetSent);
        }

        /// <summary>Signs out here: the saved refresh token is deleted. Like the JS SDK's signOut, nothing is revoked server side.</summary>
        public void SignOut()
        {
            if (!Available) return;
            Forget();
            store.Clear();
        }

        void Forget()
        {
            seq++;
            session = null;
            user = null;
            refreshing = null;
            Set(AccountState.Guest);
        }

        /// <summary>True when the ID token is within RefreshMargin of expiring (or past it).</summary>
        public static bool NeedsRefresh(DateTimeOffset expiresAt, DateTimeOffset at) => at >= expiresAt - RefreshMargin;

        /// <summary>The current ID token for <c>Authorization: Bearer</c>, refreshed first when near expiry; null for a guest.
        /// A refresh also re-reads the claims, so a new role shows without signing out. A refused refresh signs out;
        /// no connection returns null and stays signed in.</summary>
        public async Task<string> IdToken()
        {
            var s = session;
            if (s == null || State.Kind != AccountKind.SignedIn) return null;
            if (!NeedsRefresh(s.ExpiresAt, now())) return s.IdToken;
            int mine = seq;
            refreshing ??= rest.Refresh(s.RefreshToken);
            var task = refreshing;
            Session fresh;
            try { fresh = await task; }
            catch (AuthException e)
            {
                if (refreshing == task) refreshing = null;
                if (mine == seq && AuthErrors.EndsSession(e.Code)) SignOut();
                return null;
            }
            if (refreshing == task) refreshing = null;
            // FEAT-246: a sign-out (or another account) during the await never gets the previous token
            if (mine != seq) return null;
            if (session != s) return session?.IdToken;
            Open(fresh, user);
            return fresh.IdToken;
        }

        void Set(AccountState s)
        {
            if (State.Kind == s.Kind && s.Kind != AccountKind.SignedIn) return;
            State = s;
            Changed?.Invoke(s);
        }
    }
}
