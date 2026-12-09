using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>
/// A person (or the platform itself) known to the system. Stage 2 holds the minimum the foundation needs: the system identity
/// that audit columns point to when nobody is signed in. Credentials, sessions and company access arrive with authentication.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class User : AuditableEntity, IHasAuditLabel
{
    private User()
    {
    }

    public string Username { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>True only for the platform's own identity. It owns seeded and background rows and can never sign in.</summary>
    public bool IsSystem { get; private set; }

    public string AuditLabel => Username;

    /// <summary>
    /// The system identity: id <see cref="SystemIdentity.SystemUserId"/>, no credentials, not active. Audit columns of rows that
    /// nobody owns (seeds, background work, migrations) point here instead of being null or ambiguous.
    /// </summary>
    public static User CreateSystem() => new()
    {
        Id = SystemIdentity.SystemUserId,
        Username = SystemIdentity.SystemUsername,
        DisplayName = "System",
        IsActive = false,
        IsSystem = true,
    };

    public static User Create(string username, string displayName) => new()
    {
        Username = username,
        DisplayName = displayName,
        IsActive = true,
    };

    public void ChangeDisplayName(string displayName) => DisplayName = displayName;

    public void Deactivate() => IsActive = false;
}
