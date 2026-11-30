using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// U-78: the sign-in panel, ported from TS ui/AccountPanel.ts (FEAT-274, FEAT-283) in plain UI Toolkit. A guest signs
    /// in with GitHub (the device flow: the code shows here and github.com opens to type it) or an email and password,
    /// makes a password account, or asks for a reset email. Signed in, it shows the who line, the sign-in methods, the
    /// maintainer claim and Sign out. Adding a second method from here (TS's Add GitHub / Add email and password) is not
    /// ported yet. Styling is inline until U-71's Theme.uss lands; it then mounts in the main menu's pop-up.
    /// </summary>
    public sealed class AccountPanel : IDisposable
    {
        public readonly VisualElement Root = new VisualElement();
        readonly FirebaseAccount account;
        readonly TextField email = new TextField("Email");
        readonly TextField password = new TextField("Password") { isPasswordField = true };
        string note = "";
        bool busy;
        DeviceCode code;
        CancellationTokenSource githubCancel;

        public AccountPanel(FirebaseAccount account)
        {
            this.account = account;
            var s = Root.style;
            s.position = Position.Absolute;
            s.top = 16; s.right = 16; s.width = 380;
            s.paddingTop = s.paddingBottom = s.paddingLeft = s.paddingRight = 14;
            s.backgroundColor = new Color(0.07f, 0.09f, 0.13f, 0.94f);
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 8;
            account.Changed += OnChanged;
            Draw();
        }

        public void Dispose()
        {
            account.Changed -= OnChanged;
            githubCancel?.Cancel();
        }

        void OnChanged(AccountState _) { if (!busy) Draw(); }

        static Label Text(string text, int size = 14, bool bold = false)
        {
            var l = new Label(text);
            l.style.fontSize = size;
            l.style.color = Color.white;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginBottom = 6;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            return l;
        }

        Button Act(string label, Func<Task<AuthResult>> go)
        {
            var b = new Button(() => _ = Run(go)) { text = label };
            b.SetEnabled(!busy);
            return b;
        }

        async Task Run(Func<Task<AuthResult>> go)
        {
            if (busy) return;
            busy = true; note = ""; Draw();
            AuthResult r;
            try { r = await go(); }
            catch (Exception e) { Debug.LogException(e); r = AuthResult.Fail(FailureCode.Unknown, $"Sign-in failed ({e.GetType().Name})."); }
            busy = false; code = null;
            note = r.Message;
            if (r.Ok) password.value = "";
            Draw();
        }

        Task<AuthResult> GitHub()
        {
            githubCancel = new CancellationTokenSource();
            return account.SignInGitHub(c =>
            {
                code = c;
                GUIUtility.systemCopyBuffer = c.UserCode;
                Application.OpenURL(c.VerificationUri);
                Draw();
            }, githubCancel.Token);
        }

        void Draw()
        {
            Root.Clear();
            var st = account.State;
            if (st.Kind == AccountKind.Pending)
            {
                Root.Add(Text("Account", 18, true));
                Root.Add(Text("Checking your sign-in..."));
            }
            else if (code != null)
            {
                Root.Add(Text("Sign in with GitHub", 18, true));
                Root.Add(Text($"At {code.VerificationUri} (opened in your browser), enter this code. It is on the clipboard too."));
                Root.Add(Text(code.UserCode, 28, true));
                Root.Add(new Button(() => Application.OpenURL(code.VerificationUri)) { text = "Open GitHub again" });
                Root.Add(new Button(() => githubCancel?.Cancel()) { text = "Cancel" });
            }
            else if (st.Kind == AccountKind.Guest)
            {
                Root.Add(Text("Sign in", 18, true));
                Root.Add(Text(account.Available ? "Signing in is optional: a guest rides everything." : account.UnavailableReason));
                if (account.Available)
                {
                    Root.Add(Act(busy ? "Working..." : "Sign in with GitHub", GitHub));
                    Root.Add(Text("or with email and password"));
                    email.SetEnabled(!busy); password.SetEnabled(!busy);
                    Root.Add(email);
                    Root.Add(password);
                    Root.Add(Act("Sign in", () => account.SignInPassword(email.value, password.value, false)));
                    Root.Add(Act("Make an account", () => account.SignInPassword(email.value, password.value, true)));
                    Root.Add(Act("Forgot your password?", () => account.SendPasswordReset(email.value)));
                }
            }
            else
            {
                var p = st.Player;
                Root.Add(Text("Account", 18, true));
                Root.Add(Text(p.WhoLine, 16, true));
                Root.Add(Text($"Signs in with: {string.Join(", ", p.Providers.Select(Providers.Label))}."));
                Root.Add(Text(st.IsMaintainer ? "Maintainer claim: yes (Build it is open to this account)." : "Maintainer claim: no."));
                Root.Add(new Button(() => { account.SignOut(); note = ""; Draw(); }) { text = "Sign out" });
            }
            if (note != "") Root.Add(Text(note));
        }
    }
}
