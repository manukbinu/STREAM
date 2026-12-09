using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>
/// The credential that renews a session. Only a hash of the opaque token is stored, so a copy of the database cannot be used to
/// sign in. Every use issues a successor (<see cref="ParentId"/> links the chain) and spends the token; presenting a spent token again
/// is how theft is detected.
/// </summary>
[NotAudited]
public sealed class RefreshToken : AuditableEntity
{
    private RefreshToken()
    {
    }

    public long SessionId { get; private set; }

    /// <summary>SHA-256 of the token, as 64 lower-case hexadecimal characters. Unique.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>The token this one replaced, or null for the first token of a session.</summary>
    public long? ParentId { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>When this token was spent to obtain its successor.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public static RefreshToken Issue(long sessionId, string tokenHash, long? parentId, DateTimeOffset expiresAt) => new()
    {
        SessionId = sessionId,
        TokenHash = tokenHash,
        ParentId = parentId,
        ExpiresAt = expiresAt,
    };

    public void MarkUsed(DateTimeOffset now) => UsedAt = now;

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
