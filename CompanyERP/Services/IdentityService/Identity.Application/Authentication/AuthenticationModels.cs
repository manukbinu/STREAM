using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>The person who has signed in, as the interface needs to know them.</summary>
public sealed record SignedInUser(long Id, string Username, string DisplayName, string? Email, bool MustChangePassword);

/// <summary>
/// A refresh token for the web layer to deliver in an HttpOnly cookie. It is never part of a response body: whoever can read the body of a
/// response (a script on the page) must not be able to read the token that renews the session.
/// </summary>
public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAt, bool Persistent);

/// <summary>An access token for the response body and, usually, a new refresh token for the cookie.</summary>
/// <param name="RefreshToken">Null when no new cookie is to be set (a refresh that repeated one already answered).</param>
public sealed record AuthenticationResult(string AccessToken, DateTimeOffset AccessTokenExpiresAt, SignedInUser User, IssuedRefreshToken? RefreshToken);

/// <summary>The errors of the authentication flows. Their messages are deliberately uninformative: they must not tell an attacker what exists.</summary>
public static class AuthErrors
{
    /// <summary>Unknown name, wrong password, deactivated, locked: always this, so the answer reveals nothing about the account.</summary>
    public static readonly Error InvalidCredentials = Error.Unauthorized("auth.invalid_credentials", "The username or password is incorrect.");

    public static readonly Error RefreshTokenMissing = Error.Unauthorized("auth.refresh_token_missing", "You are not signed in.");

    public static readonly Error RefreshTokenInvalid = Error.Unauthorized("auth.refresh_token_invalid", "Your session is not valid. Sign in again.");

    public static readonly Error SessionEnded = Error.Unauthorized("auth.session_ended", "Your session has ended. Sign in again.");

    /// <summary>A refresh token that had already been used was presented again: the session is ended because someone else may hold the token.</summary>
    public static readonly Error TokenReuseDetected = Error.Unauthorized("auth.token_reuse_detected", "Your session was ended for your security. Sign in again.");

    /// <summary>Unknown, expired, already used or overtaken by another change: always this.</summary>
    public static readonly Error ResetLinkInvalid = Error.Validation(
        "auth.reset_link_invalid",
        "This reset link has expired or has already been used. Ask for a new one.",
        new Dictionary<string, string[]>());

    public static Error CurrentPasswordIncorrect { get; } = Error.Validation(
        "auth.current_password_incorrect",
        "The current password is incorrect.",
        new Dictionary<string, string[]> { ["currentPassword"] = ["The current password is incorrect."] });

    public static Error PasswordUnacceptable(IReadOnlyList<string> problems) => Error.Validation(
        "auth.password_unacceptable",
        "The new password is not acceptable.",
        new Dictionary<string, string[]> { ["newPassword"] = [.. problems] });
}

/// <summary>How long a session and its refresh tokens last, from the settings.</summary>
internal static class SessionLifetimes
{
    public static TimeSpan Absolute(AuthSettings settings, bool persistent) =>
        persistent ? settings.RememberMeAbsoluteLifetime : settings.SessionAbsoluteLifetime;

    /// <summary>A refresh token lasts one sliding window, but never past the end of its session.</summary>
    public static DateTimeOffset TokenExpiry(AuthSettings settings, bool persistent, DateTimeOffset sessionEnd, DateTimeOffset now)
    {
        var window = persistent ? settings.RememberMeWindow : settings.SessionIdleTimeout;
        var end = now + window;
        return end < sessionEnd ? end : sessionEnd;
    }
}
