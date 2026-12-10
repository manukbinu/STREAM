using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>
/// The credential in an emailed "reset your password" link. Only a hash of it is stored, so a copy of the database cannot be used to take an account
/// over. It works once, for a short while, and only while the account is as it was when the link was made (<see cref="AccountStamp"/>): changing the
/// password or the email address by any route makes every earlier link useless.
/// Operational data: asking for a link and using it are recorded as activity events of their own.
/// </summary>
[NotAudited]
public sealed class PasswordResetToken : AuditableEntity
{
    private PasswordResetToken()
    {
    }

    public long UserId { get; private set; }

    /// <summary>SHA-256 of the token, as 64 lower-case hexadecimal characters. Unique.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>A fingerprint of the password hash and email address the link was made for.</summary>
    public string AccountStamp { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>When the link was spent, or withdrawn because a newer one replaced it.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;

    public static PasswordResetToken Issue(long userId, string tokenHash, string accountStamp, DateTimeOffset expiresAt) => new()
    {
        UserId = userId,
        TokenHash = tokenHash,
        AccountStamp = accountStamp,
        ExpiresAt = expiresAt,
    };

    public void MarkUsed(DateTimeOffset now) => UsedAt ??= now;
}
