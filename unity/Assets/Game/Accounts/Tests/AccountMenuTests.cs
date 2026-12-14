using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Accounts.Tests
{
    /// <summary>
    /// The main menu's account line and panel over a fake account (TS game/tools/accountmenucheck.mjs): the corner line
    /// for each state, the panel it opens, the keys in its fields, a busy request, adding the missing method, and the
    /// menu card's Preview badge. Input System test fixture, a virtual keyboard, the shipped MainMenu, AccountLine and
    /// AccountPanel.
    /// </summary>
    public sealed class AccountMenuTests : InputTestFixture
    {
        Keyboard kb;
        GameObject go;
        VisualElement root;
        FakeAccount account;
        MainMenu menu;
        AccountPanel panel;
        AccountLine line;
        /// <summary>the links the panel asked the browser to open</summary>
        readonly List<string> opened = new List<string>();

        public override void Setup()
        {
            base.Setup();
            kb = InputSystem.AddDevice<Keyboard>();
            kb.MakeCurrent();
        }

        [UnitySetUp]
        public IEnumerator Make()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Account menu test " + Guid.NewGuid().ToString("N"));
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            for (int i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene")) yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(other);
            }
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.suspended = false;
            MenuNav.typing = null;
            go = new GameObject("Account menu test");
            var doc = go.AddComponent<UIDocument>();
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("SnowboardAnywhere/Theme");
            ps.scaleMode = PanelScaleMode.ConstantPixelSize;
            doc.panelSettings = ps;
            yield return null;
            root = doc.rootVisualElement;
            root.style.width = 1280; root.style.height = 800;
            account = new FakeAccount();
        }

        [UnityTearDown]
        public IEnumerator Drop()
        {
            line?.Dispose();
            panel?.Dispose();
            while (MenuNav.top != null) MenuNav.Pop(MenuNav.top);
            MenuNav.typing = null;
            Object.Destroy(go);
            yield return null;
        }

        /// <summary>the menu with the line in its corner and the panel over it, as App.MountAccount wires them</summary>
        IEnumerator Mount(bool preview = false)
        {
            menu = new MainMenu(new MenuInfo { place = "Test", region = "", facts = "", resortName = "AAA", resortMeta = "", start = "", built = 1, preview = preview });
            panel = new AccountPanel(account);
            opened.Clear();
            panel.OpenUrl = opened.Add;
            menu.el.Add(panel.el);
            line = new AccountLine(menu.account, account, panel.Open);
            root.Add(menu.el);
            menu.SetReady();
            MenuNav.Push(menu.nav);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        IEnumerator Tap(ButtonControl k)
        {
            Press(k);
            yield return null;
            MenuNav.Frame(0.016f);
            Release(k);
            yield return null;
            MenuNav.Frame(0.016f);
        }

        /// <summary>a few frames for an awaited request to come back (Unity posts continuations to the next frame)</summary>
        static IEnumerator Settle() { for (int i = 0; i < 3; i++) yield return null; }

        string Note => panel.el.Q<Label>("note").text;
        bool On(string name) => panel.el.Q<Button>(name).enabledSelf;

        [UnityTest, Timeout(60000)]
        public IEnumerator TheCornerLineFollowsTheAccount()
        {
            account.State = AccountState.Pending;
            yield return Mount();
            Assert.AreEqual(DisplayStyle.None, menu.account.style.display.value, "hidden while the session is checked");
            account.Set(AccountState.Guest);
            Assert.AreEqual(DisplayStyle.Flex, menu.account.style.display.value);
            Assert.AreEqual("Playing as guest", line.Who);
            Assert.AreEqual("Sign in", line.link.text);
            Assert.True(line.link.enabledSelf);
            account.Set(AccountState.SignedIn(FakeAccount.Rider(Providers.GitHub)));
            Assert.AreEqual("Rider · player 0", line.Who);
            Assert.AreEqual("Account", line.link.text);
            account.Set(AccountState.Guest);
            Assert.AreEqual("Playing as guest", line.Who, "signed out elsewhere: the guest line again");

            line.Dispose();
            account.Available = false;
            account.UnavailableReason = "No config here.";
            line = new AccountLine(new VisualElement(), account, () => { });
            Assert.False(line.link.enabledSelf, "no config: Sign in is off");
            Assert.AreEqual(2, account.Subscribers, "the panel and the new line: the disposed line no longer listens");
        }

        /// <summary>the panel opens on its primary (Sign in with GitHub) with TS's dark gap and gold ring (button.primary)</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator ThePanelsPrimaryShowsTheGoldRing()
        {
            root.AddToClassList("reduce-motion"); // the ring snaps on
            yield return Mount();
            NavScreen.Press(line.link);
            yield return null;
            yield return null;
            var github = panel.el.Q<Button>("github");
            Assert.AreSame(github, panel.nav.focused, "the panel opens on its primary");
            var ring = github.Children().First(c => c.ClassListContains("focus-ring"));
            var st = ring.resolvedStyle;
            Assert.AreEqual(1f, st.opacity, "the ring shows");
            Assert.AreEqual(2f, st.borderTopWidth, "2 px");
            Assert.That(Vector4.Distance(new Color32(0xff, 0xd1, 0x66, 0xff), (Vector4)st.borderTopColor), Is.LessThan(0.01f), "gold");
            Assert.AreEqual(github.worldBound.xMin - 5, ring.worldBound.xMin, 0.5f, "5 px outside the button");
            var gap = ring.Q(className: "focus-in").resolvedStyle;
            Assert.AreEqual(3f, gap.borderTopWidth, "the 3 px dark gap");
            var bgDeep = new Color32(0x06, 0x0a, 0x14, 0xff);
            Assert.That(Vector4.Distance(bgDeep, (Vector4)gap.borderTopColor), Is.LessThan(0.01f), "--bg-deep");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SignInFromTheCornerWithTheKeys()
        {
            yield return Mount();
            Assert.True(menu.nav.Items().Contains(line.link), "MenuNav reaches the corner link");
            NavScreen.Press(line.link);
            Assert.True(panel.open, "Sign in opens the panel");
            Assert.AreSame(panel.nav, MenuNav.top, "the panel has the keys");
            Assert.NotNull(panel.el.Q<Button>("github"), "GitHub");
            Assert.NotNull(panel.el.Q<TextField>("password"), "and email and password");

            var email = panel.el.Q<TextField>("email");
            panel.nav.Focus(email);
            Assert.AreSame(email, MenuNav.typing, "the email field takes the keys");
            string d0 = menu.discipline;
            yield return Tap(kb.bKey);
            Assert.AreEqual(d0, menu.discipline, "B types instead of switching Snowboard / Skis");
            Assert.True(panel.open);

            email.value = "rider@example.test";
            var pw = panel.el.Q<TextField>("password");
            panel.nav.Focus(pw);
            Assert.AreNotSame(email, MenuNav.typing);
            pw.value = "nope";
            account.Next = AuthResult.Fail(FailureCode.BadCredentials, AuthErrors.BadCredentials);
            yield return Tap(kb.enterKey);
            yield return Settle();
            Assert.AreEqual("signin rider@example.test nope", account.Calls[0], "Enter in the password field presses Sign in");
            Assert.AreEqual(AuthErrors.BadCredentials, Note, "a refusal keeps the panel with its line");
            Assert.True(panel.open);
            Assert.AreEqual("password", MenuNav.top.focused?.name, "focus back on the password field");
            Assert.AreEqual("rider@example.test", panel.el.Q<TextField>("email").value, "the email stays");

            account.Next = AuthResult.Success(null);
            account.OnCall = () => account.Set(AccountState.SignedIn(FakeAccount.Rider(Providers.Password)));
            NavScreen.Press(panel.el.Q<Button>("signin"));
            yield return Settle();
            Assert.False(panel.open, "a sign-in closes the panel");
            Assert.AreSame(menu.nav, MenuNav.top, "the menu has the keys again");
            Assert.AreEqual("Account", line.link.text);
            Assert.IsNull(MenuNav.typing, "no field keeps the keys");

            panel.Open();
            yield return Tap(kb.escapeKey);
            Assert.False(panel.open, "Esc closes the panel");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ABusyRequestTurnsTheButtonsOffAndEscCancelsGitHub()
        {
            yield return Mount();
            panel.Open();
            var wait = new TaskCompletionSource<AuthResult>();
            CancellationToken seen = default;
            account.GitHub = (show, ct) =>
            {
                seen = ct;
                show(new DeviceCode { UserCode = "ABCD-1234", VerificationUri = "about:blank" });
                ct.Register(() => wait.TrySetResult(AuthResult.Fail(FailureCode.Cancelled, "")));
                return wait.Task;
            };
            NavScreen.Press(panel.el.Q<Button>("github"));
            yield return null;
            Assert.AreEqual("ABCD-1234", panel.el.Q<Label>(className: "acct-code").text, "the code to type at GitHub");
            CollectionAssert.AreEqual(new[] { "about:blank" }, opened, "GitHub's page opens once");
            NavScreen.Press(panel.el.Q<Button>("open-github"));
            yield return null;
            CollectionAssert.AreEqual(new[] { "about:blank", "about:blank" }, opened, "Open GitHub again opens it again");
            Assert.True(On("cancel"), "the GitHub wait keeps its Cancel");
            account.Set(AccountState.Guest);
            Assert.NotNull(panel.el.Q(className: "acct-code"), "an account change while busy does not redraw over the code");
            yield return Tap(kb.escapeKey);
            yield return Settle();
            Assert.True(seen.IsCancellationRequested, "Esc cancels the wait");
            Assert.False(panel.open);

            panel.Open();
            var slow = new TaskCompletionSource<AuthResult>();
            account.Pending = slow.Task;
            panel.el.Q<TextField>("email").value = "a@b.test";
            panel.el.Q<TextField>("password").value = "pw";
            NavScreen.Press(panel.el.Q<Button>("signin"));
            yield return null;
            Assert.AreEqual("Working...", panel.el.Q<Button>("signin").text);
            Assert.False(On("signup"), "every button is off while busy");
            Assert.False(panel.el.Q<TextField>("email").enabledSelf, "and every field");
            panel.nav.Focus(panel.el.Q<TextField>("password"));
            yield return Tap(kb.enterKey);
            Assert.AreEqual(1, account.Calls.Count, "Enter while busy sends nothing more");
            slow.SetResult(AuthResult.Fail(FailureCode.Network, "No connection."));
            yield return Settle();
            Assert.True(On("signin"));
            Assert.AreEqual("No connection.", Note);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheAccountAddsTheMissingMethod()
        {
            account.State = AccountState.SignedIn(FakeAccount.Rider(Providers.GitHub));
            yield return Mount();
            NavScreen.Press(line.link);
            StringAssert.Contains("Signs in with: GitHub.", Texts());
            Assert.IsNull(panel.el.Q<Button>("add-github"), "it has GitHub");
            Assert.AreEqual("rider@example.test", panel.el.Q<TextField>("email").value, "the account's email is filled in");
            panel.el.Q<TextField>("password").value = "secret1";
            account.Next = AuthResult.Success(null, "Added. We sent a link to rider@example.test to verify the address.");
            account.OnCall = () => account.Set(AccountState.SignedIn(FakeAccount.Rider(Providers.GitHub, Providers.Password)));
            panel.nav.Focus(panel.el.Q<TextField>("password"));
            yield return Tap(kb.enterKey);
            yield return Settle();
            Assert.AreEqual("add rider@example.test secret1", account.Calls[0]);
            Assert.True(panel.open, "an add keeps the panel open");
            StringAssert.Contains("Signs in with: GitHub, Email and password.", Texts());
            StringAssert.DoesNotContain("ADD A SIGN-IN METHOD", Texts());
            StringAssert.StartsWith("Added. We sent a link", Note);
            Assert.True(panel.el.Q<Label>("note").ClassListContains("ok"), "good news reads as good news");

            account.Next = AuthResult.Success(null);
            NavScreen.Press(panel.el.Q<Button>("signout"));
            yield return Settle();
            Assert.AreEqual("signout", account.Calls[1]);
            Assert.False(panel.open, "Sign out closes the panel");
            Assert.AreEqual("Playing as guest", line.Who);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ThePreviewBadgeOnTheResortCard()
        {
            yield return Mount(preview: true);
            var badge = menu.el.Q(className: "resort").Q<Label>(className: "badge-preview");
            Assert.NotNull(badge, "a preview pack says so on its card");
            Assert.AreEqual("PREVIEW", badge.text);
            root.Clear();
            yield return Mount(preview: false);
            Assert.IsNull(menu.el.Q(className: "resort").Q<Label>(className: "badge-preview"), "a playable pack has none");
        }

        string Texts()
        {
            var all = new List<string>();
            panel.el.Query<Label>().ForEach(l => all.Add(l.text));
            return string.Join("\n", all);
        }

        /// <summary>An account that answers with <see cref="Next"/> (or the <see cref="Pending"/> task) and records each call.</summary>
        sealed class FakeAccount : IAccountService
        {
            public AccountState State { get; set; } = AccountState.Guest;
            public bool Available { get; set; } = true;
            public string UnavailableReason { get; set; } = "";
            public event Action<AccountState> Changed;
            public readonly List<string> Calls = new List<string>();
            public AuthResult Next = AuthResult.Success(null);
            public Task<AuthResult> Pending;
            /// <summary>runs as a call answers (the account it opens, say)</summary>
            public Action OnCall;
            public Func<Action<DeviceCode>, CancellationToken, Task<AuthResult>> GitHub;
            public int Subscribers => Changed?.GetInvocationList().Length ?? 0;

            public static Player Rider(params string[] providers) =>
                new Player { Uid = "u1", DisplayName = "Rider", PlayerNumber = 0, Providers = providers, Email = "rider@example.test" };

            public void Set(AccountState s) { State = s; Changed?.Invoke(s); }

            Task<AuthResult> Answer(string call)
            {
                Calls.Add(call);
                if (Pending != null) { var p = Pending; Pending = null; return p; }
                OnCall?.Invoke();
                OnCall = null;
                return Task.FromResult(Next);
            }

            public Task<string> IdToken() => Task.FromResult<string>(null);
            public Task<AuthResult> SignInPassword(string email, string password, bool create) => Answer($"{(create ? "signup" : "signin")} {email} {password}");
            public Task<AuthResult> SignInGitHub(Action<DeviceCode> show, CancellationToken ct) => GitHub(show, ct);
            public Task<AuthResult> AddPassword(string email, string password) => Answer($"add {email} {password}");
            public Task<AuthResult> AddGitHub(Action<DeviceCode> show, CancellationToken ct) => GitHub(show, ct);
            public Task<AuthResult> SendPasswordReset(string email) => Answer($"reset {email}");
            public void SignOut() { Answer("signout"); Set(AccountState.Guest); }
        }
    }
}
