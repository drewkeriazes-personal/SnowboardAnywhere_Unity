using System;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>A failed call: Code is a Firebase JS SDK auth code ("auth/invalid-credential") or one of ours
    /// ("github/device-flow-disabled"), so the mapping to the player's line stays the TS one.</summary>
    public sealed class AuthException : Exception
    {
        public readonly string Code;
        public AuthException(string code) : base(code) { Code = code; }
    }

    /// <summary>U-78: TS game/src/account/errors.ts, plus the REST error strings mapped to the SDK's codes the way
    /// the Firebase JS SDK maps them, so the lines the player reads match the browser game.</summary>
    public static class AuthErrors
    {
        public const string Network = "auth/network-request-failed";
        public const string DeviceFlowDisabled = "github/device-flow-disabled";
        public const string DeviceCodeExpired = "github/expired-token";

        public const string EmailInUse = "That email already belongs to another account. Sign in the way you usually do, then add this method from your account.";
        public const string BadCredentials = "That email and password do not open an account. Check them, or sign in the way you usually do and add a password from your account.";
        public const string AddEmailInUse = "That email already belongs to another account, so it cannot be added to this one.";
        public const string AddGitHubInUse = "That GitHub account already belongs to another account, so it cannot be added to this one.";
        public const string AlreadyAdded = "This account already has that sign-in method.";
        public const string ResetSent = "If that email has an account, a reset link is on its way.";
        const string KeyRefused = "Sign-in is not set up for the desktop game: this API key only takes requests from the web game.";

        /// <summary>A REST error body's message ("WEAK_PASSWORD : Password should be at least 6 characters") as an SDK code.
        /// A key restricted to websites answers 403 "Requests from referer &lt;empty&gt; are blocked."</summary>
        public static string FromRest(string message)
        {
            message ??= "";
            if (message.StartsWith("Requests from referer", StringComparison.Ordinal)) return "auth/requests-from-referer-blocked";
            if (message.StartsWith("API key not valid", StringComparison.Ordinal)) return "auth/api-key-not-valid";
            int colon = message.IndexOf(" : ", StringComparison.Ordinal);
            string key = colon >= 0 ? message.Substring(0, colon) : message;
            switch (key)
            {
                case "INVALID_LOGIN_CREDENTIALS": case "INVALID_IDP_RESPONSE": return "auth/invalid-credential";
                case "EMAIL_NOT_FOUND": return "auth/user-not-found";
                case "INVALID_PASSWORD": return "auth/wrong-password";
                case "MISSING_PASSWORD": return "auth/missing-password";
                case "EMAIL_EXISTS": return "auth/email-already-in-use";
                case "FEDERATED_USER_ID_ALREADY_LINKED": return "auth/credential-already-in-use";
                case "WEAK_PASSWORD": return "auth/weak-password";
                case "PASSWORD_DOES_NOT_MEET_REQUIREMENTS": return "auth/password-does-not-meet-requirements";
                case "INVALID_EMAIL": return "auth/invalid-email";
                case "MISSING_EMAIL": return "auth/missing-email";
                case "TOO_MANY_ATTEMPTS_TRY_LATER": return "auth/too-many-requests";
                case "OPERATION_NOT_ALLOWED": case "PASSWORD_LOGIN_DISABLED": return "auth/operation-not-allowed";
                case "USER_DISABLED": return "auth/user-disabled";
                case "USER_NOT_FOUND": return "auth/user-not-found";
                case "TOKEN_EXPIRED": return "auth/user-token-expired";
                case "INVALID_REFRESH_TOKEN": case "INVALID_ID_TOKEN": return "auth/invalid-user-token";
                case "CREDENTIAL_TOO_OLD_LOGIN_AGAIN": return "auth/requires-recent-login";
            }
            return "auth/" + key.ToLowerInvariant().Replace('_', '-');
        }

        /// <summary>A refresh refused for good (the account was disabled, deleted or its tokens revoked), not a network blip.</summary>
        public static bool EndsSession(string code) =>
            code == "auth/user-token-expired" || code == "auth/invalid-user-token" || code == "auth/user-disabled" || code == "auth/user-not-found";

        /// <summary>TS signInFailure: a code to our failure and the line the player reads. `adding`: the method was being
        /// added to the signed-in account, so a method in use elsewhere says it cannot join this one.</summary>
        public static AuthResult SignInFailure(string code, bool password, bool adding = false)
        {
            switch (code)
            {
                case "auth/requests-from-referer-blocked": return AuthResult.Fail(FailureCode.UnauthorizedDomain, KeyRefused);
                case "auth/api-key-not-valid": return AuthResult.Fail(FailureCode.Unavailable, "Sign-in is not set up correctly in this build.");
                case "auth/user-cancelled": return AuthResult.Fail(FailureCode.Cancelled, "");
                case "auth/account-exists-with-different-credential":
                case "auth/email-already-in-use":
                case "auth/credential-already-in-use":
                    if (adding) return AuthResult.Fail(FailureCode.EmailInUse, password ? AddEmailInUse : AddGitHubInUse);
                    return AuthResult.Fail(FailureCode.EmailInUse, EmailInUse);
                case "auth/provider-already-linked": return AuthResult.Fail(FailureCode.AlreadyAdded, AlreadyAdded);
                case Network: return AuthResult.Fail(FailureCode.Network, "No connection to the sign-in service. Try again, or play as a guest.");
                case "auth/too-many-requests": return AuthResult.Fail(FailureCode.TooManyRequests, "Too many tries. Wait a few minutes, then try again.");
                case "auth/operation-not-allowed":
                    return AuthResult.Fail(FailureCode.NotEnabled, password ? "Email and password sign-in is not turned on for this game." : "GitHub sign-in is not turned on for this game.");
                case DeviceFlowDisabled:
                    return AuthResult.Fail(FailureCode.NotEnabled, "GitHub sign-in from the desktop game needs Device Flow turned on in the game's GitHub OAuth app.");
                case DeviceCodeExpired: return AuthResult.Fail(FailureCode.Cancelled, "The GitHub code expired before it was entered. Try again.");
                case "auth/invalid-email":
                case "auth/missing-email":
                    return AuthResult.Fail(FailureCode.InvalidEmail, "That is not an email address.");
                case "auth/weak-password":
                case "auth/password-does-not-meet-requirements":
                    return AuthResult.Fail(FailureCode.WeakPassword, "That password is too short or too simple: pick a longer one.");
            }
            if (password && (code == "auth/invalid-credential" || code == "auth/wrong-password" || code == "auth/user-not-found" || code == "auth/missing-password"))
                return AuthResult.Fail(FailureCode.BadCredentials, BadCredentials);
            return AuthResult.Fail(FailureCode.Unknown, $"Sign-in failed ({code}).");
        }

        /// <summary>TS resetFailure: no such account reads as a request that went in, so the panel never says whether there is one.</summary>
        public static AuthResult ResetFailure(string code)
        {
            if (code == "auth/user-not-found" || code == "auth/invalid-credential") return AuthResult.Success(null, ResetSent);
            var f = SignInFailure(code, true);
            if (f.Code == FailureCode.Unknown || f.Code == FailureCode.BadCredentials)
                return AuthResult.Fail(FailureCode.Unknown, $"The reset email did not go out ({code}). Try again in a minute.");
            return f;
        }
    }
}
