using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>Why a session ended early. Recorded with the revocation and shown in the activity log.</summary>
public static class SessionRevocationReasons
{
    public const string Logout = "logout";
    public const string PasswordChanged = "password_changed";
    public const string PasswordReset = "password_reset";
    public const string TokenReuse = "token_reuse";
    public const string AdministratorAction = "administrator_action";
    public const string AccountDeactivated = "account_deactivated";
}

/// <summary>
/// One sign-in, from login until logout, expiry or revocation. It owns a chain of refresh tokens; the access tokens it has issued carry
/// its id, so ending the session ends them within seconds (the revocation travels in the security snapshot).
/// Operational data: the sign-in and sign-out are recorded as activity events of their own, not as changes to this row.
/// </summary>
[NotAudited]
public sealed class UserSession : AuditableEntity
{
    private UserSession()
    {
    }

    public long UserId { get; private set; }

    /// <summary>"Remember me": the refresh cookie outlives the browser session, within a longer sliding window.</summary>
    public bool IsPersistent { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>The absolute end of the session, however active the person is.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevokedReason { get; private set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public static UserSession Start(long userId, bool persistent, string? ipAddress, string? userAgent, DateTimeOffset now, TimeSpan absoluteLifetime) => new()
    {
        UserId = userId,
        IsPersistent = persistent,
        IpAddress = Truncate(ipAddress, 64),
        UserAgent = Truncate(userAgent, 512),
        LastSeenAt = now,
        ExpiresAt = now + absoluteLifetime,
    };

    public void Touch(DateTimeOffset now) => LastSeenAt = now;

    /// <summary>Ends the session. Ending one that has already ended changes nothing, so the first reason stands.</summary>
    public void Revoke(DateTimeOffset now, string reason)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now;
        RevokedReason = reason;
    }

    private static string? Truncate(string? value, int length) => value is { Length: > 0 } && value.Length > length ? value[..length] : value;
}
