using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Accounts.Tests
{
    /// <summary>Adding the other sign-in method to the signed-in account (FEAT-274 in TS, FEAT-653 here).</summary>
    public class AddMethodTests
    {
        static readonly string Token = Jwt.Id("u1", ",\"player\":1");
        static readonly string Linked = Jwt.Id("u1", ",\"player\":1,\"linked\":true");

        DateTimeOffset clock;
        FakeHttp http;
        MemoryStore store;
        FirebaseAccount account;

        [SetUp]
        public void Make()
        {
            clock = DateTimeOffset.FromUnixTimeSeconds(1_000_000);
            http = new FakeHttp();
            store = new MemoryStore();
            var client = new HttpClient(http);
            account = new FirebaseAccount(new FirebaseRest(Fb.Config, client, () => clock),
                new GitHubDevice(client, (t, ct) => { ct.ThrowIfCancellationRequested(); clock += t; return Task.CompletedTask; }, () => clock),
                store, () => clock);
        }

        /// <summary>signed in by GitHub, an account with no password</summary>
        async Task GitHubAccount()
        {
            GitHubRoutes();
            http.On("signInWithIdp", 200, Fb.Session("u1", Token))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.GitHub));
            Assert.That((await account.SignInGitHub(_ => { }, CancellationToken.None)).Ok, Is.True);
            http.Clear();
        }

        /// <summary>signed in by email and password, an account with no GitHub</summary>
        async Task PasswordAccount()
        {
            http.On("signInWithPassword", 200, Fb.Session("u1", Token))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.Password));
            Assert.That((await account.SignInPassword("rider@example.test", "pw", false)).Ok, Is.True);
            http.Clear();
        }

        void GitHubRoutes() => http
            .On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?client_id=Ov23abc\"}")
            .On("login/device/code", 200, "{\"device_code\":\"dc\",\"user_code\":\"ABCD-1234\",\"verification_uri\":\"https://github.com/login/device\",\"expires_in\":900,\"interval\":5}")
            .On("login/oauth/access_token", 200, "{\"access_token\":\"gho_tok\",\"token_type\":\"bearer\"}");

        [Test]
        public async Task AddPasswordLinksWithTheSessionAndSendsAVerifyLink()
        {
            await GitHubAccount();
            http.On("accounts:update", 200, Fb.Session("u1", Linked, "refresh-linked"))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", false, "Rider", Providers.GitHub, Providers.Password))
                .On("sendOobCode", 200, "{}");
            var r = await account.AddPassword(" rider@example.test ", "secret1");
            Assert.That(r.Ok, Is.True, r.Message);
            Assert.That(r.Message, Is.EqualTo("Added. We sent a link to rider@example.test to verify the address."));
            var body = http.To("accounts:update").Single().Body;
            Assert.That(body, Does.Contain("\"idToken\":\"" + Token + "\"").And.Contain("\"email\":\"rider@example.test\"").And.Contain("\"password\":\"secret1\""));
            Assert.That(http.To("sendOobCode").Single().Body, Does.Contain("VERIFY_EMAIL").And.Contain(Linked));
            Assert.That(account.State.Player.Providers, Is.EqualTo(new[] { Providers.GitHub, Providers.Password }));
            Assert.That(store.Token, Is.EqualTo("refresh-linked"), "the link's session is the one kept");
        }

        [Test]
        public async Task AddPasswordWhoseVerifyLinkFailsIsStillAdded()
        {
            await GitHubAccount();
            http.On("accounts:update", 200, Fb.Session("u1", Linked))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", false, "Rider", Providers.GitHub, Providers.Password))
                .Error("sendOobCode", "TOO_MANY_ATTEMPTS_TRY_LATER");
            var r = await account.AddPassword("rider@example.test", "secret1");
            Assert.That(r.Ok, Is.True, r.Message);
            Assert.That(r.Message, Is.EqualTo("Added: you can sign in either way now."));
        }

        [Test]
        public async Task AddGitHubLinksTheDeviceFlowTokenToTheSession()
        {
            await PasswordAccount();
            GitHubRoutes();
            http.On("signInWithIdp", 200, Fb.Session("u1", Linked))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.Password, Providers.GitHub));
            DeviceCode shown = null;
            var r = await account.AddGitHub(c => shown = c, CancellationToken.None);
            Assert.That(r.Ok, Is.True, r.Message);
            Assert.That(shown.UserCode, Is.EqualTo("ABCD-1234"));
            Assert.That(r.Message, Is.EqualTo("Added: you can sign in either way now."));
            Assert.That(http.To("signInWithIdp").Single().Body, Does.Contain("\"idToken\":\"" + Token + "\"").And.Contain("access_token=gho_tok"));
            Assert.That(http.To("sendOobCode"), Is.Empty, "only a password add verifies the address");
        }

        [Test]
        public async Task AddForAGuestOrAMethodItHasNeverGoesOut()
        {
            var guest = await account.AddPassword("rider@example.test", "pw");
            Assert.That(guest.Code, Is.EqualTo(FailureCode.NotSignedIn));
            Assert.That(guest.Message, Is.EqualTo("Sign in first, then add a sign-in method from your account."));
            await PasswordAccount();
            int before = http.Requests.Count;
            var again = await account.AddPassword("rider@example.test", "new-password");
            Assert.That(again.Code, Is.EqualTo(FailureCode.AlreadyAdded));
            Assert.That(again.Message, Is.EqualTo(AuthErrors.AlreadyAdded));
            Assert.That((await account.AddPassword("", "pw")).Code, Is.EqualTo(FailureCode.AlreadyAdded), "the guard comes before the fields");
            Assert.That(http.Requests.Count, Is.EqualTo(before), "accounts:update would change the password, so it never goes out");
        }

        [Test]
        public async Task AddWithABlankFieldNeverGoesOut()
        {
            await GitHubAccount();
            int before = http.Requests.Count;
            Assert.That((await account.AddPassword("  ", "pw")).Message, Is.EqualTo("Type your email address."));
            Assert.That((await account.AddPassword("rider@example.test", "")).Message, Is.EqualTo("Type your password."));
            Assert.That(http.Requests.Count, Is.EqualTo(before));
        }

        [Test]
        public async Task AMethodThatBelongsToAnotherAccountIsRefused()
        {
            await GitHubAccount();
            http.Error("accounts:update", "EMAIL_EXISTS");
            var email = await account.AddPassword("other@example.test", "secret1");
            Assert.That(email.Code, Is.EqualTo(FailureCode.EmailInUse));
            Assert.That(email.Message, Is.EqualTo(AuthErrors.AddEmailInUse));
            Assert.That(account.State.Player.Providers, Is.EqualTo(new[] { Providers.GitHub }), "still the same account");

            Make();
            await PasswordAccount();
            GitHubRoutes();
            http.Error("signInWithIdp", "FEDERATED_USER_ID_ALREADY_LINKED");
            var gh = await account.AddGitHub(_ => { }, CancellationToken.None);
            Assert.That(gh.Message, Is.EqualTo(AuthErrors.AddGitHubInUse));
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.SignedIn));
        }

        [Test]
        public async Task SignedOutWhileTheLinkRunsReportsNothingAdded()
        {
            await GitHubAccount();
            var gate = new TaskCompletionSource<bool>();
            http.On("accounts:update", () => { gate.Task.Wait(); return Ok(Fb.Session("u1", Linked, "refresh-linked")); })
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.GitHub, Providers.Password));
            var add = account.AddPassword("rider@example.test", "secret1");
            account.SignOut();
            gate.SetResult(true);
            var r = await add;
            Assert.That(r.Code, Is.EqualTo(FailureCode.Cancelled));
            Assert.That(r.Message, Is.EqualTo(""));
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.Null, "the gone session's link is not saved");
        }

        [Test]
        public async Task AddWhenTheRefreshIsRefusedIsCancelledAndOfflineSaysSo()
        {
            await GitHubAccount();
            clock += TimeSpan.FromHours(2);
            http.Error("securetoken", "USER_DISABLED");
            var refused = await account.AddPassword("rider@example.test", "secret1");
            Assert.That(refused.Code, Is.EqualTo(FailureCode.Cancelled));
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));

            Make();
            await GitHubAccount();
            clock += TimeSpan.FromHours(2);
            http.On("securetoken", () => throw new HttpRequestException("offline"));
            var offline = await account.AddPassword("rider@example.test", "secret1");
            Assert.That(offline.Code, Is.EqualTo(FailureCode.Network));
            Assert.That(http.To("accounts:update"), Is.Empty);
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.SignedIn));
        }

        [Test]
        public async Task AnAddWhileASignInIsPendingIsTheSameTask()
        {
            await GitHubAccount();
            var gate = new TaskCompletionSource<bool>();
            http.On("accounts:update", () => { gate.Task.Wait(); return Ok(Fb.Session("u1", Linked)); })
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.GitHub, Providers.Password));
            var a = account.AddPassword("rider@example.test", "secret1");
            Assert.That(account.AddPassword("rider@example.test", "secret1"), Is.SameAs(a));
            Assert.That(account.SignInPassword("rider@example.test", "secret1", false), Is.SameAs(a));
            gate.SetResult(true);
            Assert.That((await a).Ok, Is.True);
            Assert.That(http.To("accounts:update").Count(), Is.EqualTo(1));
        }

        [Test]
        public async Task AddGitHubCancelledReadsCancelled()
        {
            await PasswordAccount();
            http.On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?client_id=Ov23abc\"}")
                .On("login/device/code", 200, "{\"device_code\":\"dc\",\"user_code\":\"X\",\"verification_uri\":\"u\",\"expires_in\":900,\"interval\":5}");
            var cts = new CancellationTokenSource();
            var r = await account.AddGitHub(_ => cts.Cancel(), cts.Token);
            Assert.That(r.Code, Is.EqualTo(FailureCode.Cancelled));
            Assert.That(r.Message, Is.EqualTo(""));
            Assert.That(account.State.Player.Providers, Is.EqualTo(new[] { Providers.Password }));
        }

        [Test]
        public void TheViewsOfEachState()
        {
            var pending = AccountViews.Line(AccountState.Pending, true, "");
            Assert.That(pending.Shown, Is.False);
            var guest = AccountViews.Line(AccountState.Guest, true, "");
            Assert.That((guest.Who, guest.Label, guest.Disabled, guest.Note), Is.EqualTo(("Playing as guest", "Sign in", false, "")));
            var off = AccountViews.Line(AccountState.Guest, false, "No config.");
            Assert.That((off.Disabled, off.Note), Is.EqualTo((true, "No config.")));
            var p = new Player { DisplayName = "Rider", PlayerNumber = 0, Providers = new[] { Providers.GitHub }, Email = "r@example.test" };
            var signed = AccountViews.Line(AccountState.SignedIn(p), true, "");
            Assert.That((signed.Who, signed.Label), Is.EqualTo(("Rider · player 0", "Account")));

            Assert.That(AccountViews.Panel(AccountState.Pending).Kind, Is.EqualTo(PanelKind.None));
            Assert.That(AccountViews.Panel(AccountState.Guest).Kind, Is.EqualTo(PanelKind.SignIn));
            var panel = AccountViews.Panel(AccountState.SignedIn(p));
            Assert.That(panel.Methods, Is.EqualTo(new[] { "GitHub" }));
            Assert.That(panel.Add, Is.EqualTo(new[] { Providers.Password }));
            Assert.That(panel.Email, Is.EqualTo("r@example.test"));
            p.Providers = new[] { Providers.Password, Providers.GitHub };
            Assert.That(AccountViews.Panel(AccountState.SignedIn(p)).Add, Is.Empty);
        }

        [Test]
        public void ARecentLoginRefusalKeepsItsSdkCode()
        {
            Assert.That(AuthErrors.FromRest("CREDENTIAL_TOO_OLD_LOGIN_AGAIN"), Is.EqualTo("auth/requires-recent-login"));
            Assert.That(AuthErrors.SignInFailure("auth/requires-recent-login", true, true).Message, Is.EqualTo("Sign-in failed (auth/requires-recent-login)."));
        }

        static HttpResponseMessage Ok(string json) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
    }
}
