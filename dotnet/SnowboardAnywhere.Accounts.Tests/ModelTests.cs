using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Accounts.Tests
{
    public class ClaimsTests
    {
        static readonly UserInfo User = new UserInfo { Uid = "u1", DisplayName = "  ", Providers = new[] { Providers.GitHub } };

        static Player From(string extra, string aud = "test-project") =>
            Claims.PlayerFrom(User, Claims.Decode(Jwt.Id("u1", extra, aud)), "test-project");

        [Test]
        public void MaintainerClaimAndPlayerNumberRead()
        {
            var p = From(",\"role\":\"maintainer\",\"player\":1");
            Assert.That(p.Role, Is.EqualTo(Role.Maintainer));
            Assert.That(p.PlayerNumber, Is.EqualTo(1));
            Assert.That(p.DisplayName, Is.EqualTo("Player"));
            Assert.That(p.WhoLine, Is.EqualTo("Player · player 1 · maintainer"));
            Assert.That(AccountState.SignedIn(p).IsMaintainer, Is.True);
        }

        [Test]
        public void AnythingElseIsAPlayer()
        {
            Assert.That(From(",\"role\":\"Maintainer\"").Role, Is.EqualTo(Role.Player));
            Assert.That(From(",\"role\":true").Role, Is.EqualTo(Role.Player));
            Assert.That(From("").Role, Is.EqualTo(Role.Player));
            Assert.That(From(",\"role\":\"maintainer\"", aud: "other-project").Role, Is.EqualTo(Role.Player), "a token for another project");
            Assert.That(Claims.PlayerFrom(User, Claims.Decode("not.a.jwt!"), "test-project").Role, Is.EqualTo(Role.Player));
            Assert.That(Claims.Decode("garbage").Role, Is.Null);
            string notAnObject = "e30." + Convert.ToBase64String(Encoding.UTF8.GetBytes("[\"maintainer\"]")).TrimEnd('=') + ".sig";
            Assert.That(Claims.PlayerFrom(User, Claims.Decode(notAnObject), "test-project").Role, Is.EqualTo(Role.Player), "a payload not an object");
            Assert.That(From(",\"role\":[\"maintainer\"]").Role, Is.EqualTo(Role.Player), "a role of another type");
            Assert.That(AccountState.Guest.IsMaintainer, Is.False);
            Assert.That(AccountState.Pending.IsMaintainer, Is.False);
        }

        [Test]
        public void PlayerNumberOnlyForAnIntegerZeroOrMore()
        {
            Assert.That(From(",\"player\":0").PlayerNumber, Is.EqualTo(0));
            Assert.That(From(",\"player\":1.5").PlayerNumber, Is.Null);
            Assert.That(From(",\"player\":-1").PlayerNumber, Is.Null);
            Assert.That(From(",\"player\":\"2\"").PlayerNumber, Is.Null);
            Assert.That(From(",\"player\":0").WhoLine, Is.EqualTo("Player · player 0"));
        }

        [Test]
        public void UnverifiedPasswordOnlyAccountsAreHeldBack()
        {
            Assert.That(Providers.NeedsVerification(new[] { Providers.Password }, false), Is.True);
            Assert.That(Providers.NeedsVerification(new[] { Providers.Password }, true), Is.False);
            Assert.That(Providers.NeedsVerification(new[] { Providers.Password, Providers.GitHub }, false), Is.False);
            Assert.That(Providers.NeedsVerification(new string[0], false), Is.False);
        }
    }

    public class RequestTests
    {
        [Test]
        public async Task PasswordSignInPostsJsonWithTheKey()
        {
            var http = new FakeHttp().On("signInWithPassword", 200, Fb.Session("u1", "id"));
            var cfg = new FirebaseConfig { ApiKey = "k+y", ProjectId = "p", Referer = "http://localhost/" };
            var s = await new FirebaseRest(cfg, new HttpClient(http), () => DateTimeOffset.FromUnixTimeSeconds(1000)).SignInPassword("a@b.test", "p\"w\\");
            var r = http.Requests[0];
            Assert.That(r.Url, Is.EqualTo("https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=k%2By"));
            Assert.That(r.Body, Is.EqualTo("{\"email\":\"a@b.test\",\"password\":\"p\\\"w\\\\\",\"returnSecureToken\":true}"));
            Assert.That(r.Referer, Is.EqualTo("http://localhost/"));
            Assert.That(s.ExpiresAt, Is.EqualTo(DateTimeOffset.FromUnixTimeSeconds(4600)));
            Assert.That(s.RefreshToken, Is.EqualTo("refresh-1"));
        }

        [Test]
        public async Task GitHubIdpRefreshAndOobBodies()
        {
            var http = new FakeHttp()
                .On("signInWithIdp", 200, Fb.Session("u1", "id"))
                .On("securetoken", 200, Fb.Refreshed("u1", "id2"))
                .On("sendOobCode", 200, "{}")
                .On("createAuthUri", 200, "{\"authUri\":\"https://github.com/login/oauth/authorize?response_type=code&client_id=Ov23abc&redirect_uri=http://localhost\"}");
            var rest = new FirebaseRest(Fb.Config, new HttpClient(http));
            await rest.SignInGitHub("gho_x&y");
            await rest.Refresh("r/1");
            await rest.SendVerification("id");
            await rest.SendPasswordReset("a@b.test");
            Assert.That(await rest.GitHubClientId(), Is.EqualTo("Ov23abc"));
            Assert.That(http.Requests[0].Body, Is.EqualTo("{\"postBody\":\"access_token=gho_x%26y&providerId=github.com\",\"requestUri\":\"http://localhost\",\"returnSecureToken\":true,\"returnIdpCredential\":true}"));
            Assert.That(http.Requests[1].Url, Is.EqualTo("https://securetoken.googleapis.com/v1/token?key=test-key"));
            Assert.That(http.Requests[1].Body, Is.EqualTo("grant_type=refresh_token&refresh_token=r%2F1"));
            Assert.That(http.Requests[2].Body, Is.EqualTo("{\"requestType\":\"VERIFY_EMAIL\",\"idToken\":\"id\"}"));
            Assert.That(http.Requests[3].Body, Is.EqualTo("{\"requestType\":\"PASSWORD_RESET\",\"email\":\"a@b.test\"}"));
            Assert.That(http.Requests[0].Referer, Is.Null, "no referer unless the config has one");
        }

        [Test]
        public void ConfigNeedsKeyAndProject()
        {
            Assert.That(FirebaseConfig.Parse("{\"apiKey\":\" k \",\"projectId\":\"p\"}").ApiKey, Is.EqualTo("k"));
            Assert.That(FirebaseConfig.Parse("{\"apiKey\":\"k\",\"projectId\":\"p\"}").Referer, Is.EqualTo(""));
            Assert.That(FirebaseConfig.Parse("{\"apiKey\":\"\",\"projectId\":\"p\"}"), Is.Null);
            Assert.That(FirebaseConfig.Parse("{\"apiKey\":\"k\"}"), Is.Null);
        }
    }

    public class ErrorTests
    {
        [TestCase("INVALID_LOGIN_CREDENTIALS", "auth/invalid-credential")]
        [TestCase("WEAK_PASSWORD : Password should be at least 6 characters", "auth/weak-password")]
        [TestCase("TOO_MANY_ATTEMPTS_TRY_LATER : Access to this account has been temporarily disabled", "auth/too-many-requests")]
        [TestCase("EMAIL_EXISTS", "auth/email-already-in-use")]
        [TestCase("INVALID_REFRESH_TOKEN", "auth/invalid-user-token")]
        [TestCase("Requests from referer <empty> are blocked.", "auth/requests-from-referer-blocked")]
        [TestCase("API key not valid. Please pass a valid API key.", "auth/api-key-not-valid")]
        [TestCase("SOMETHING_NEW", "auth/something-new")]
        public void RestMessagesMapToSdkCodes(string message, string code) => Assert.That(AuthErrors.FromRest(message), Is.EqualTo(code));

        [Test]
        public void SignInFailuresMatchTheTsLines()
        {
            Assert.That(AuthErrors.SignInFailure("auth/invalid-credential", true).Message, Is.EqualTo(AuthErrors.BadCredentials));
            Assert.That(AuthErrors.SignInFailure("auth/invalid-credential", false).Code, Is.EqualTo(FailureCode.Unknown));
            Assert.That(AuthErrors.SignInFailure("auth/account-exists-with-different-credential", false).Message, Is.EqualTo(AuthErrors.EmailInUse));
            Assert.That(AuthErrors.SignInFailure("auth/operation-not-allowed", true).Message, Is.EqualTo("Email and password sign-in is not turned on for this game."));
            Assert.That(AuthErrors.SignInFailure(AuthErrors.DeviceFlowDisabled, false).Code, Is.EqualTo(FailureCode.NotEnabled));
            Assert.That(AuthErrors.SignInFailure("auth/user-cancelled", false).Message, Is.EqualTo(""));
            Assert.That(AuthErrors.SignInFailure("auth/user-disabled", true).Message, Is.EqualTo("Sign-in failed (auth/user-disabled)."));
        }

        [Test]
        public void ResetNeverSaysWhetherThereIsAnAccount()
        {
            Assert.That(AuthErrors.ResetFailure("auth/user-not-found").Ok, Is.True);
            Assert.That(AuthErrors.ResetFailure("auth/user-not-found").Message, Is.EqualTo(AuthErrors.ResetSent));
            Assert.That(AuthErrors.ResetFailure("auth/too-many-requests").Code, Is.EqualTo(FailureCode.TooManyRequests));
            Assert.That(AuthErrors.ResetFailure("auth/weird").Message, Is.EqualTo("The reset email did not go out (auth/weird). Try again in a minute."));
        }

        [Test]
        public void HttpErrorsAndOutagesThrowCodes()
        {
            var http = new FakeHttp()
                .Error("signInWithPassword", "Requests from referer <empty> are blocked.", 403)
                .On("signUp", () => throw new HttpRequestException("no route"))
                .On("lookup", 500, "<html>oops</html>");
            var rest = new FirebaseRest(Fb.Config, new HttpClient(http));
            Assert.That(Assert.ThrowsAsync<AuthException>(() => rest.SignInPassword("a@b.test", "pw")).Code, Is.EqualTo("auth/requests-from-referer-blocked"));
            Assert.That(Assert.ThrowsAsync<AuthException>(() => rest.SignUp("a@b.test", "pw")).Code, Is.EqualTo(AuthErrors.Network));
            Assert.That(Assert.ThrowsAsync<AuthException>(() => rest.Lookup("id")).Code, Is.EqualTo("auth/http-500"));
        }

        [Test]
        public void NeedConfirmationIsAnEmailInUse()
        {
            var http = new FakeHttp().On("signInWithIdp", 200, "{\"needConfirmation\":true,\"email\":\"a@b.test\"}");
            var rest = new FirebaseRest(Fb.Config, new HttpClient(http));
            Assert.That(Assert.ThrowsAsync<AuthException>(() => rest.SignInGitHub("t")).Code, Is.EqualTo("auth/account-exists-with-different-credential"));
        }
    }

    public class TokenStoreTests
    {
        string dir;
        [SetUp] public void Make() => dir = Path.Combine(Path.GetTempPath(), "sa-accounts-" + Guid.NewGuid().ToString("N"));
        [TearDown] public void Remove() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        [Test]
        public void PlainFileRoundTrips()
        {
            var s = new FileTokenStore(Path.Combine(dir, "account", "refresh-token"), false);
            Assert.That(s.Load(), Is.Null);
            s.Save("tok");
            Assert.That(s.Load(), Is.EqualTo("tok"));
            s.Clear();
            Assert.That(s.Load(), Is.Null);
            s.Clear();
        }

        [Test]
        public void WindowsFileIsEncrypted()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Assert.Ignore("DPAPI is Windows only");
            string path = Path.Combine(dir, "refresh-token");
            var s = new FileTokenStore(path);
            s.Save("secret-refresh-token");
            Assert.That(Encoding.UTF8.GetString(File.ReadAllBytes(path)), Does.Not.Contain("secret-refresh-token"));
            Assert.That(new FileTokenStore(path).Load(), Is.EqualTo("secret-refresh-token"));
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            Assert.That(s.Load(), Is.Null, "an unreadable file is no token");
        }
    }
}
