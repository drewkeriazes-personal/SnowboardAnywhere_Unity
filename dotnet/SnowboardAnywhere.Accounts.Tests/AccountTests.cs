using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Accounts.Tests
{
    public class AccountTests
    {
        static readonly string MaintainerToken = Jwt.Id("u1", ",\"role\":\"maintainer\",\"player\":1");
        static readonly string PlayerToken = Jwt.Id("u1");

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

        void PasswordAccount(string token, bool verified = true) => http
            .On("signInWithPassword", 200, Fb.Session("u1", token))
            .On("lookup", 200, Fb.User("u1", "rider@example.test", verified, "Rider", Providers.Password));

        [Test]
        public async Task ExistingPasswordAccountSignsInWithItsMaintainerClaim()
        {
            PasswordAccount(MaintainerToken);
            AccountState seen = null;
            account.Changed += s => seen = s;
            var r = await account.SignInPassword(" rider@example.test ", "pw", false);
            Assert.That(r.Ok, Is.True, r.Message);
            Assert.That(seen.IsMaintainer, Is.True);
            Assert.That(account.State.Player.WhoLine, Is.EqualTo("Rider · player 1 · maintainer"));
            Assert.That(account.State.Player.Providers, Is.EqualTo(new[] { Providers.Password }));
            Assert.That(store.Token, Is.EqualTo("refresh-1"));
            Assert.That(http.To("signInWithPassword").Single().Body, Does.Contain("\"email\":\"rider@example.test\""));
        }

        [Test]
        public async Task WrongPasswordReadsTheOneLine()
        {
            http.Error("signInWithPassword", "INVALID_LOGIN_CREDENTIALS");
            var r = await account.SignInPassword("rider@example.test", "nope", false);
            Assert.That(r.Code, Is.EqualTo(FailureCode.BadCredentials));
            Assert.That(r.Message, Is.EqualTo(AuthErrors.BadCredentials));
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Pending), "nothing changed");
            Assert.That(store.Token, Is.Null);
        }

        [Test]
        public async Task BlankFieldsNeverGoOut()
        {
            Assert.That((await account.SignInPassword("  ", "pw", false)).Code, Is.EqualTo(FailureCode.InvalidEmail));
            Assert.That((await account.SignInPassword("a@b.test", "", false)).Code, Is.EqualTo(FailureCode.BadCredentials));
            Assert.That((await account.SendPasswordReset("not-an-email")).Code, Is.EqualTo(FailureCode.InvalidEmail));
            Assert.That(http.Requests, Is.Empty);
        }

        [Test]
        public async Task UnverifiedSignUpSendsALinkAndStaysGuest()
        {
            http.On("signUp", 200, Fb.Session("u2", PlayerToken))
                .On("lookup", 200, Fb.User("u2", "new@example.test", false, "", Providers.Password))
                .On("sendOobCode", 200, "{}");
            var r = await account.SignInPassword("new@example.test", "longpassword", true);
            Assert.That(r.Code, Is.EqualTo(FailureCode.Unverified));
            Assert.That(r.Message, Is.EqualTo("Account made. We sent a link to new@example.test: open it, then sign in here."));
            Assert.That(http.To("sendOobCode").Single().Body, Does.Contain("VERIFY_EMAIL"));
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.Null, "never saved");
        }

        [Test]
        public async Task ResetReadsTheSameLineWithOrWithoutAnAccount()
        {
            http.Error("sendOobCode", "EMAIL_NOT_FOUND");
            var none = await account.SendPasswordReset("nobody@example.test");
            Assert.That(none.Ok, Is.True);
            Assert.That(none.Message, Is.EqualTo(AuthErrors.ResetSent));
        }

        [Test]
        public async Task GitHubDeviceFlowSignsIn()
        {
            http.On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?client_id=Ov23abc&scope=user:email\"}")
                .On("login/device/code", 200, "{\"device_code\":\"dc\",\"user_code\":\"ABCD-1234\",\"verification_uri\":\"https://github.com/login/device\",\"expires_in\":900,\"interval\":5}")
                .On("login/oauth/access_token", 200, "{\"error\":\"authorization_pending\"}")
                .On("login/oauth/access_token", () => throw new HttpRequestException("dropped"))
                .On("login/oauth/access_token", 200, "{\"error\":\"slow_down\",\"interval\":10}")
                .On("login/oauth/access_token", 200, "{\"access_token\":\"gho_tok\",\"token_type\":\"bearer\"}")
                .On("signInWithIdp", 200, Fb.Session("u1", MaintainerToken))
                .On("lookup", 200, Fb.User("u1", null, false, "Drewish", Providers.GitHub));
            DeviceCode shown = null;
            var start = clock;
            var r = await account.SignInGitHub(c => shown = c, CancellationToken.None);
            Assert.That(r.Ok, Is.True, r.Message);
            Assert.That(shown.UserCode, Is.EqualTo("ABCD-1234"));
            Assert.That(account.State.IsMaintainer, Is.True);
            Assert.That(http.To("login/device/code").Single().Body, Is.EqualTo("client_id=Ov23abc&scope=user%3Aemail"));
            Assert.That(http.To("access_token").Count(), Is.EqualTo(4));
            Assert.That(clock - start, Is.EqualTo(TimeSpan.FromSeconds(5 + 5 + 5 + 10)), "the interval (a dropped poll too), then slow_down's");
            Assert.That(http.To("signInWithIdp").Single().Body, Does.Contain("access_token=gho_tok"));
            Assert.That(store.Token, Is.EqualTo("refresh-1"));
        }

        [Test]
        public async Task GitHubDeviceFlowOffOrCancelled()
        {
            http.On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?client_id=Ov23abc\"}")
                .On("login/device/code", 200, "{\"error\":\"device_flow_disabled\",\"error_description\":\"Device Flow must be explicitly enabled for this App\"}");
            var off = await account.SignInGitHub(_ => { }, CancellationToken.None);
            Assert.That(off.Code, Is.EqualTo(FailureCode.NotEnabled));

            Make();
            http.On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?client_id=Ov23abc\"}")
                .On("login/device/code", 200, "{\"device_code\":\"dc\",\"user_code\":\"X\",\"verification_uri\":\"u\",\"expires_in\":900,\"interval\":5}");
            var cts = new CancellationTokenSource();
            var gone = await account.SignInGitHub(_ => cts.Cancel(), cts.Token);
            Assert.That(gone.Code, Is.EqualTo(FailureCode.Cancelled));
            Assert.That(gone.Message, Is.EqualTo(""));
        }

        [Test]
        public async Task ASecondSignInWhileOneIsPendingIsTheSameTask()
        {
            var gate = new TaskCompletionSource<bool>();
            http.On("signInWithPassword", () => { gate.Task.Wait(); return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(Fb.Session("u1", PlayerToken)) }; })
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.Password));
            var a = account.SignInPassword("rider@example.test", "pw", false);
            var b = account.SignInPassword("rider@example.test", "pw", false);
            Assert.That(b, Is.SameAs(a));
            gate.SetResult(true);
            Assert.That((await a).Ok, Is.True);
        }

        [Test]
        public async Task RestoreOpensTheSavedSession()
        {
            store.Token = "saved";
            http.On("securetoken", 200, Fb.Refreshed("u1", MaintainerToken))
                .On("lookup", 200, Fb.User("u1", "rider@example.test", true, "Rider", Providers.Password));
            await account.Restore();
            Assert.That(account.State.IsMaintainer, Is.True);
            Assert.That(http.To("securetoken").Single().Body, Is.EqualTo("grant_type=refresh_token&refresh_token=saved"));
            Assert.That(store.Token, Is.EqualTo("refresh-2"));
        }

        [Test]
        public async Task RestoreWithoutTokenOrRefusedOrOffline()
        {
            await account.Restore();
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(http.Requests, Is.Empty);

            Make();
            store.Token = "revoked";
            http.Error("securetoken", "TOKEN_EXPIRED");
            await account.Restore();
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.Null, "a refused token is forgotten");

            Make();
            store.Token = "saved";
            http.On("securetoken", () => throw new HttpRequestException("offline"));
            await account.Restore();
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.EqualTo("saved"), "kept for the next run");
        }

        [Test]
        public void RefreshTiming()
        {
            var exp = DateTimeOffset.FromUnixTimeSeconds(10_000);
            Assert.That(FirebaseAccount.NeedsRefresh(exp, exp.AddMinutes(-6)), Is.False);
            Assert.That(FirebaseAccount.NeedsRefresh(exp, exp.AddMinutes(-5)), Is.True);
            Assert.That(FirebaseAccount.NeedsRefresh(exp, exp.AddMinutes(1)), Is.True);
        }

        [Test]
        public async Task IdTokenRefreshesNearExpiryAndPicksUpANewRole()
        {
            PasswordAccount(PlayerToken);
            await account.SignInPassword("rider@example.test", "pw", false);
            Assert.That(await account.IdToken(), Is.EqualTo(PlayerToken));
            Assert.That(http.To("securetoken"), Is.Empty);

            http.On("securetoken", 200, Fb.Refreshed("u1", MaintainerToken));
            clock += TimeSpan.FromMinutes(56);
            var a = account.IdToken();
            var b = account.IdToken();
            Assert.That(await a, Is.EqualTo(MaintainerToken));
            Assert.That(await b, Is.EqualTo(MaintainerToken));
            Assert.That(http.To("securetoken").Count(), Is.EqualTo(1), "one refresh for both");
            Assert.That(http.To("securetoken").Single().Body, Does.Contain("refresh_token=refresh-1"));
            Assert.That(account.State.IsMaintainer, Is.True);
            Assert.That(store.Token, Is.EqualTo("refresh-2"));
            Assert.That(await account.IdToken(), Is.EqualTo(MaintainerToken), "fresh for another hour");
            Assert.That(http.To("securetoken").Count(), Is.EqualTo(1));
        }

        [Test]
        public async Task RefusedRefreshSignsOutAndOfflineStaysIn()
        {
            PasswordAccount(PlayerToken);
            await account.SignInPassword("rider@example.test", "pw", false);
            clock += TimeSpan.FromHours(2);
            http.On("securetoken", () => throw new HttpRequestException("offline"));
            Assert.That(await account.IdToken(), Is.Null);
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.SignedIn));

            Make();
            PasswordAccount(PlayerToken);
            await account.SignInPassword("rider@example.test", "pw", false);
            clock += TimeSpan.FromHours(2);
            http.Error("securetoken", "USER_DISABLED");
            Assert.That(await account.IdToken(), Is.Null);
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.Null);
        }

        [Test]
        public async Task ASaveThatFailsStillSignsIn()
        {
            PasswordAccount(PlayerToken);
            var client = new HttpClient(http);
            var broken = new FirebaseAccount(new FirebaseRest(Fb.Config, client), new GitHubDevice(client), new BrokenStore());
            Assert.That((await broken.SignInPassword("rider@example.test", "pw", false)).Ok, Is.True);
            Assert.That(broken.State.Kind, Is.EqualTo(AccountKind.SignedIn));
        }

        sealed class BrokenStore : ITokenStore
        {
            public string Load() => null;
            public void Save(string t) => throw new System.IO.IOException("disk full");
            public void Clear() { }
        }

        [Test]
        public async Task SignOutForgetsTheSession()
        {
            PasswordAccount(PlayerToken);
            await account.SignInPassword("rider@example.test", "pw", false);
            account.SignOut();
            Assert.That(account.State.Kind, Is.EqualTo(AccountKind.Guest));
            Assert.That(store.Token, Is.Null);
            Assert.That(await account.IdToken(), Is.Null);
        }

        [Test]
        public async Task UnavailableAccountIsAGuestThatSaysWhy()
        {
            var off = FirebaseAccount.Unavailable("Sign-in is off: no Firebase config in this build.");
            Assert.That(off.Available, Is.False);
            Assert.That(off.State.Kind, Is.EqualTo(AccountKind.Guest));
            var r = await off.SignInPassword("a@b.test", "pw", false);
            Assert.That(r.Code, Is.EqualTo(FailureCode.Unavailable));
            Assert.That(r.Message, Is.EqualTo(off.UnavailableReason));
            off.SignOut();
        }
    }
}
