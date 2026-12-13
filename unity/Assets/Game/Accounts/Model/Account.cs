using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Accounts
{
    // U-78: the account types, ported from TS game/src/account/Account.ts (FEAT-273, FEAT-274, FEAT-283). No HTTP here.

    public enum Role { Player, Maintainer }

    /// <summary>A signed-in account. PlayerNumber null is normal and 0 is valid. Providers are Firebase's provider ids
    /// ("github.com", "password"); Email is null when the account has none.</summary>
    public sealed class Player
    {
        public string Uid;
        public int? PlayerNumber;
        public string DisplayName;
        public Role Role;
        public IReadOnlyList<string> Providers;
        public string Email;

        /// <summary>TS whoLine: the name, the player number when there is one, the role</summary>
        public string WhoLine => string.Join(" · ", new[]
        {
            DisplayName,
            PlayerNumber.HasValue ? $"player {PlayerNumber.Value}" : "",
            Role == Role.Maintainer ? "maintainer" : "",
        }.Where(s => s != ""));
    }

    public enum AccountKind { Pending, Guest, SignedIn }

    public sealed class AccountState
    {
        public readonly AccountKind Kind;
        public readonly Player Player;
        AccountState(AccountKind kind, Player player) { Kind = kind; Player = player; }
        public static readonly AccountState Pending = new AccountState(AccountKind.Pending, null);
        public static readonly AccountState Guest = new AccountState(AccountKind.Guest, null);
        public static AccountState SignedIn(Player p) => new AccountState(AccountKind.SignedIn, p);
        /// <summary>FEAT-246's role check: fails closed, only a signed-in maintainer</summary>
        public bool IsMaintainer => Kind == AccountKind.SignedIn && Player.Role == Role.Maintainer;
    }

    /// <summary>What the rest of the game asks of the account: who is signed in, and the token that proves it.</summary>
    public interface IAccount
    {
        AccountState State { get; }
        event Action<AccountState> Changed;
        /// <summary>The ID token for <c>Authorization: Bearer</c>; null for a guest.</summary>
        Task<string> IdToken();
    }

    /// <summary>The account the menu's corner line and panel drive (TS AccountService): sign in, add the other method,
    /// reset a password, sign out. FirebaseAccount is the one; the panel's tests drive a fake.</summary>
    public interface IAccountService : IAccount
    {
        /// <summary>false when sign-in can't work here (no config); UnavailableReason says why</summary>
        bool Available { get; }
        string UnavailableReason { get; }
        Task<AuthResult> SignInPassword(string email, string password, bool create);
        /// <summary>`show` gets the code to type at GitHub; cancelling `ct` reads as a cancelled sign-in</summary>
        Task<AuthResult> SignInGitHub(Action<DeviceCode> show, CancellationToken ct);
        Task<AuthResult> AddPassword(string email, string password);
        Task<AuthResult> AddGitHub(Action<DeviceCode> show, CancellationToken ct);
        Task<AuthResult> SendPasswordReset(string email);
        void SignOut();
    }

    public enum FailureCode
    {
        None, Cancelled, EmailInUse, UnauthorizedDomain, Network, NotEnabled, Unavailable,
        BadCredentials, Unverified, WeakPassword, InvalidEmail, TooManyRequests, AlreadyAdded, NotSignedIn, Unknown,
    }

    /// <summary>A sign-in or reset outcome. When Ok, Message is the optional note (a reset's "on its way" line).</summary>
    public sealed class AuthResult
    {
        public bool Ok;
        public FailureCode Code;
        public string Message = "";
        public Player Player;
        public static AuthResult Success(Player p, string note = "") => new AuthResult { Ok = true, Player = p, Message = note };
        public static AuthResult Fail(FailureCode code, string message) => new AuthResult { Code = code, Message = message };
    }

    public static class Providers
    {
        public const string GitHub = "github.com";
        public const string Password = "password";
        public static string Label(string id) => id == GitHub ? "GitHub" : id == Password ? "Email and password" : id;

        /// <summary>FEAT-274: an account whose only way in is a never-verified email and password does not sign in
        /// (it could be anyone's address). An account with another method was opened by that method.</summary>
        public static bool NeedsVerification(IReadOnlyList<string> providers, bool emailVerified) =>
            !emailVerified && providers.Count > 0 && providers.All(p => p == Password);
    }
}
