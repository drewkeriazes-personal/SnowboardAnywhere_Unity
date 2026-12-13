using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>What the main menu's corner line shows: the who, its link ("Sign in" or "Account"), and why it is off.</summary>
    public sealed class LineView
    {
        /// <summary>false while the saved session is being checked: the line is hidden</summary>
        public bool Shown;
        public string Who = "", Label = "", Note = "";
        public bool Disabled;
    }

    public enum PanelKind { None, SignIn, Account }

    /// <summary>What the account panel shows: the sign-in form, or the account with the methods it can still add.</summary>
    public sealed class PanelView
    {
        public PanelKind Kind;
        public string Who = "", Email = "";
        /// <summary>the account's sign-in methods, by name</summary>
        public IReadOnlyList<string> Methods = new string[0];
        /// <summary>the provider ids it can still add</summary>
        public IReadOnlyList<string> Add = new string[0];
    }

    /// <summary>
    /// The corner line's and the panel's views of an account state, kept pure so the tests read them. Port of
    /// game/src/ui/AccountLine.ts accountLineView and game/src/ui/AccountPanel.ts accountPanelView.
    /// </summary>
    public static class AccountViews
    {
        public static LineView Line(AccountState state, bool available, string reason)
        {
            if (state.Kind == AccountKind.Pending) return new LineView();
            if (state.Kind == AccountKind.Guest)
                return new LineView { Shown = true, Who = "Playing as guest", Label = "Sign in", Disabled = !available, Note = available ? "" : reason };
            return new LineView { Shown = true, Who = state.Player.WhoLine, Label = "Account" };
        }

        public static PanelView Panel(AccountState state)
        {
            if (state.Kind == AccountKind.Pending) return new PanelView();
            if (state.Kind == AccountKind.Guest) return new PanelView { Kind = PanelKind.SignIn };
            var p = state.Player;
            return new PanelView
            {
                Kind = PanelKind.Account,
                Who = p.WhoLine,
                Email = p.Email ?? "",
                Methods = p.Providers.Select(Providers.Label).ToArray(),
                Add = new[] { Providers.GitHub, Providers.Password }.Where(id => !p.Providers.Contains(id)).ToArray(),
            };
        }
    }
}
