using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// The account panel, a pop-up over the main menu that the corner line opens (<see cref="AccountLine"/>). A guest
    /// signs in with GitHub (the device flow: the code shows here and github.com opens to type it) or an email and
    /// password, makes a password account, or asks for a reset email. Signed in, it shows the who line and the sign-in
    /// methods, adds the missing one, and signs out. A sign-in or Sign out closes it; an add or a reset keeps it open
    /// with its note. While a request runs every button and field is off. Open, it is the top MenuNav screen
    /// (<see cref="nav"/>): Esc / B cancels a GitHub wait and closes it. Port of game/src/ui/AccountPanel.ts.
    /// </summary>
    public sealed class AccountPanel : IDisposable
    {
        public readonly VisualElement el;
        public readonly NavScreen nav;
        readonly IAccountService account;
        /// <summary>each field's button: Enter in the field presses it</summary>
        readonly Dictionary<TextField, Button> submits = new Dictionary<TextField, Button>();
        string note = "";
        bool noteOk, busy;
        string pressed;
        /// <summary>the email typed, kept across redraws (null: none typed since the account changed)</summary>
        string keepEmail;
        AccountKind lastKind;
        DeviceCode code;
        CancellationTokenSource githubCancel;

        public bool open => el.style.display == DisplayStyle.Flex;
        /// <summary>the line under the panel's buttons ("" when none)</summary>
        public string Note => note;
        /// <summary>opens GitHub's code page in the browser; tests replace it so a run opens no browser or "open with"
        /// box</summary>
        public Action<string> OpenUrl { get; set; } = Application.OpenURL;

        public AccountPanel(IAccountService account)
        {
            this.account = account;
            el = new VisualElement { name = "account-pop" };
            el.AddToClassList("pop");
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Accounts"));
            el.style.display = DisplayStyle.None;
            nav = new NavScreen(el)
            {
                primary = () => el.Q(className: "primary") ?? nav.Items().FirstOrDefault(e => e is Button),
                onBack = Close,
                // Enter in a field presses its button (TS data-submit)
                onIntent = (i, down) =>
                {
                    if (!down || i != Intent.select || !(nav.focused is TextField f) || !submits.TryGetValue(f, out var b)) return false;
                    if (b.enabledSelf) NavScreen.Press(b);
                    return true;
                },
                onFocus = FocusField,
            };
            lastKind = account.State.Kind;
            account.Changed += OnChanged;
        }

        public void Open()
        {
            if (open) return;
            el.style.display = DisplayStyle.Flex;
            Draw(null);
            MenuNav.Push(nav);
        }

        public void Close()
        {
            githubCancel?.Cancel();
            if (!open) return;
            el.style.display = DisplayStyle.None;
            MenuNav.Pop(nav);
            FocusField(null);
        }

        public void Dispose()
        {
            account.Changed -= OnChanged;
            githubCancel?.Cancel();
        }

        /// <summary>a field takes the keys while it has the focus, so B and the letters type (MenuNav.typing)</summary>
        void FocusField(VisualElement e)
        {
            if (MenuNav.typing != null && MenuNav.typing != e) { MenuNav.typing.Blur(); MenuNav.typing = null; }
            if (e is TextField f) { MenuNav.typing = f; f.Focus(); }
        }

        void OnChanged(AccountState s)
        {
            if (s.Kind != lastKind) { lastKind = s.Kind; if (!busy) { note = ""; keepEmail = null; } }
            if (!busy && open) Draw(null);
        }

        async Task Run(string act, Func<Task<AuthResult>> go, bool closeOnOk)
        {
            if (busy) return;
            busy = true; note = ""; pressed = act; Draw(null);
            AuthResult r;
            try { r = await go(); }
            catch (Exception e) { Debug.LogException(e); r = AuthResult.Fail(FailureCode.Unknown, $"Sign-in failed ({e.GetType().Name})."); }
            busy = false; pressed = null; code = null;
            if (closeOnOk && r.Ok) { note = ""; Close(); return; }
            note = r.Message;
            noteOk = r.Ok || (r.Code == FailureCode.Unverified && act == "signup");
            if (!open) return;
            // a reset request: focus stays on the link, or goes to the email field when that is what needs fixing;
            // a refused password: back to its field to try again
            string focus = act == "forgot" ? (r.Code == FailureCode.InvalidEmail ? "email" : "forgot")
                : !r.Ok && act != "github" && act != "add-github" ? "password" : null;
            Draw(focus);
        }

        Task<AuthResult> GitHub(bool add)
        {
            githubCancel = new CancellationTokenSource();
            Action<DeviceCode> show = c =>
            {
                code = c;
                GUIUtility.systemCopyBuffer = c.UserCode;
                OpenUrl(c.VerificationUri);
                Draw(null);
            };
            return add ? account.AddGitHub(show, githubCancel.Token) : account.SignInGitHub(show, githubCancel.Token);
        }

        void Draw(string focus)
        {
            string was = nav.focused?.name;
            var typed = el.Q<TextField>("email");
            if (typed != null) keepEmail = typed.value;
            el.Clear();
            submits.Clear();
            var v = AccountViews.Panel(account.State);
            if (v.Kind == PanelKind.None)
            {
                el.Add(Text("ph", "ACCOUNT"));
                el.Add(Text("acct-p", "Checking your sign-in..."));
            }
            else if (code != null)
            {
                el.Add(Text("ph", v.Kind == PanelKind.Account ? "ADD GITHUB" : "SIGN IN WITH GITHUB"));
                el.Add(Text("acct-p", $"At {code.VerificationUri} (opened in your browser), enter this code. It is on the clipboard too."));
                el.Add(Text("acct-code", code.UserCode));
                el.Add(Act("open-github", "Open GitHub again", "acct-btn", () => OpenUrl(code.VerificationUri), true));
                el.Add(Act("cancel", "Cancel", "acct-btn", () => githubCancel?.Cancel(), true));
            }
            else if (v.Kind == PanelKind.SignIn) DrawSignIn();
            else DrawAccount(v);
            var n = Text(noteOk ? "acct-note ok" : "acct-note", note);
            n.name = "note";
            n.style.display = note == "" ? DisplayStyle.None : DisplayStyle.Flex;
            el.Add(n);
            if (!open) return;
            var again = focus ?? was;
            var target = again == null ? null : el.Q(again);
            if (target != null && NavScreen.Shown(target) && target.ClassListContains("nav")) nav.Focus(target);
            else nav.Refresh();
        }

        void DrawSignIn()
        {
            el.Add(Text("ph", "SIGN IN"));
            if (!account.Available) { el.Add(Text("acct-p", account.UnavailableReason)); return; }
            el.Add(Text("acct-p", "Signing in is optional: a guest rides everything."));
            el.Add(Act("github", "Sign in with GitHub", "primary", () => _ = Run("github", () => GitHub(false), true)));
            el.Add(Text("acct-or", "OR WITH EMAIL AND PASSWORD"));
            var (email, password) = Fields(keepEmail ?? "");
            var row = new VisualElement();
            row.AddToClassList("acct-row");
            var signin = Act("signin", "Sign in", "acct-btn", () => _ = Run("signin", () => account.SignInPassword(email.value, password.value, false), true));
            var signup = Act("signup", "Make an account", "acct-btn", () => _ = Run("signup", () => account.SignInPassword(email.value, password.value, true), true));
            row.Add(signin);
            row.Add(signup);
            el.Add(row);
            submits[email] = signin;
            submits[password] = signin;
            el.Add(Act("forgot", "Forgot your password?", "acct-link", () => _ = Run("forgot", () => account.SendPasswordReset(email.value), false)));
        }

        void DrawAccount(PanelView v)
        {
            el.Add(Text("ph", "ACCOUNT"));
            el.Add(Text("acct-who", v.Who));
            el.Add(Text("acct-p", $"Signs in with: {string.Join(", ", v.Methods)}."));
            if (v.Add.Count > 0)
            {
                el.Add(Text("acct-or", "ADD A SIGN-IN METHOD"));
                if (v.Add.Contains(Providers.GitHub))
                    el.Add(Act("add-github", "Add GitHub", "acct-btn", () => _ = Run("add-github", () => GitHub(true), false)));
                if (v.Add.Contains(Providers.Password))
                {
                    var (email, password) = Fields(keepEmail ?? v.Email);
                    var add = Act("add-password", "Add email and password", "acct-btn",
                        () => _ = Run("add-password", () => account.AddPassword(email.value, password.value), false));
                    el.Add(add);
                    submits[email] = add;
                    submits[password] = add;
                }
            }
            el.Add(Act("signout", "Sign out", "acct-btn acct-out", () => _ = Run("signout", () => { account.SignOut(); keepEmail = null; return Task.FromResult(AuthResult.Success(null)); }, true)));
        }

        (TextField email, TextField password) Fields(string email)
        {
            var form = new VisualElement();
            form.AddToClassList("acct-form");
            var em = Field("email", "Email", false);
            em.SetValueWithoutNotify(email);
            var pw = Field("password", "Password", true);
            form.Add(em);
            form.Add(pw);
            el.Add(form);
            return (em, pw);
        }

        TextField Field(string name, string placeholder, bool secret)
        {
            var f = new TextField { name = name, isPasswordField = secret, maxLength = 200 };
            f.textEdition.placeholder = placeholder;
            f.AddToClassList("nav");
            f.SetEnabled(!busy);
            return f;
        }

        /// <summary>a button; `always`: on while busy (the GitHub wait's own Cancel and Open GitHub again)</summary>
        Button Act(string name, string label, string cls, Action click, bool always = false)
        {
            var b = new Button(click) { name = name, text = busy && pressed == name ? "Working..." : label, focusable = false };
            foreach (var c in cls.Split(' ')) b.AddToClassList(c);
            b.AddToClassList("nav");
            if (b.ClassListContains("primary")) FocusRing.Add(b, FocusLook.Gap);
            b.SetEnabled(always || !busy);
            return b;
        }

        static Label Text(string cls, string text)
        {
            var l = new Label(text);
            foreach (var c in cls.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) l.AddToClassList(c);
            return l;
        }
    }
}
