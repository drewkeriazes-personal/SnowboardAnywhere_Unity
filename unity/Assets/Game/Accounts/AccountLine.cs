using System;
using SnowboardAnywhere.Game.UI;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>
    /// The main menu's corner line: "Playing as guest" with Sign in, or the who line with Account, kept current as the
    /// account changes; hidden while the saved session is checked. Its link opens the account panel and never gates
    /// RIDE. Port of game/src/ui/AccountLine.ts.
    /// </summary>
    public sealed class AccountLine : IDisposable
    {
        readonly VisualElement host;
        readonly IAccountService account;
        readonly Label who, note;
        public readonly Button link;

        /// <summary>draws into `host` (the menu's corner slot); `open` opens the panel</summary>
        public AccountLine(VisualElement host, IAccountService account, Action open)
        {
            this.host = host;
            this.account = account;
            who = new Label { name = "who" };
            link = new Button(() => open()) { name = "account-link", focusable = false };
            link.AddToClassList("link");
            link.AddToClassList("nav");
            FocusRing.Add(link, FocusLook.Bar);
            note = new Label { name = "account-note" };
            host.Add(who);
            host.Add(link);
            host.Add(note);
            account.Changed += Draw;
            Draw(account.State);
        }

        public string Who => who.text;

        void Draw(AccountState s)
        {
            var v = AccountViews.Line(s, account.Available, account.UnavailableReason);
            host.style.display = v.Shown ? DisplayStyle.Flex : DisplayStyle.None;
            who.text = v.Who;
            link.text = v.Label;
            link.SetEnabled(!v.Disabled);
            note.text = v.Note;
            note.style.display = v.Note == "" ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void Dispose() => account.Changed -= Draw;
    }
}
