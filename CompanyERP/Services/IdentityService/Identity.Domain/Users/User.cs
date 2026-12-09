using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>
/// A person (or the platform itself) known to the system. Holds who they are, how they prove it, and the state that decides whether they
/// may sign in. Company and branch access arrive with the Administration module.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class User : AuditableEntity, IHasAuditLabel
{
    private User()
    {
    }

    public string Username { get; private set; } = string.Empty;

    /// <summary>The username in the form used for lookups and uniqueness: trimmed and upper-cased, so "Ada" and "ADA" are one person.</summary>
    [OperationalData]
    public string NormalizedUsername { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    [OperationalData]
    public string? NormalizedEmail { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>The salted, slow hash of the password; never the password. Null for the system identity, which cannot sign in.</summary>
    [SensitiveData]
    public string? PasswordHash { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>True only for the platform's own identity. It owns seeded and background rows and can never sign in.</summary>
    public bool IsSystem { get; private set; }

    /// <summary>Set for a new account and after an administrator's reset: the person may do nothing but change the password.</summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>Wrong passwords since the last success or lockout. Operational noise, not an event.</summary>
    [OperationalData]
    public int FailedLoginCount { get; private set; }

    [OperationalData]
    public DateTimeOffset? LockoutEndAt { get; private set; }

    [OperationalData]
    public DateTimeOffset? LastLoginAt { get; private set; }

    public string AuditLabel => Username;

    /// <summary>Whether this account may start a session at all (before the password is even checked).</summary>
    public bool CanSignIn => IsActive && !IsSystem && !IsDeleted && PasswordHash is not null;

    public bool IsLockedOut(DateTimeOffset now) => LockoutEndAt is { } end && end > now;

    /// <summary>The form of a username or email used for lookups.</summary>
    public static string Normalize(string value) => value.Trim().ToUpperInvariant();

    /// <summary>
    /// The system identity: id <see cref="SystemIdentity.SystemUserId"/>, no credentials, not active. Audit columns of rows that
    /// nobody owns (seeds, background work, migrations) point here instead of being null or ambiguous.
    /// </summary>
    public static User CreateSystem() => new()
    {
        Id = SystemIdentity.SystemUserId,
        Username = SystemIdentity.SystemUsername,
        NormalizedUsername = Normalize(SystemIdentity.SystemUsername),
        DisplayName = "System",
        IsActive = false,
        IsSystem = true,
    };

    public static User Create(string username, string displayName, string? email = null, string? passwordHash = null, bool mustChangePassword = false) => new()
    {
        Username = username.Trim(),
        NormalizedUsername = Normalize(username),
        DisplayName = displayName,
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
        NormalizedEmail = string.IsNullOrWhiteSpace(email) ? null : Normalize(email),
        PasswordHash = passwordHash,
        MustChangePassword = mustChangePassword,
        IsActive = true,
    };

    public void ChangeDisplayName(string displayName) => DisplayName = displayName;

    public void ChangeEmail(string? email)
    {
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        NormalizedEmail = Email is null ? null : Normalize(Email);
    }

    /// <summary>Stores a new password hash, ends any lockout, and says whether the person must choose their own at next sign-in.</summary>
    public void SetPassword(string passwordHash, bool mustChange)
    {
        PasswordHash = passwordHash;
        MustChangePassword = mustChange;
        FailedLoginCount = 0;
        LockoutEndAt = null;
    }

    /// <summary>Replaces the hash after a successful sign-in because the hashing parameters have been strengthened since it was made.</summary>
    public void RehashPassword(string passwordHash) => PasswordHash = passwordHash;

    /// <summary>Counts a wrong password. At <paramref name="maxFailures"/> the account is locked for <paramref name="lockoutDuration"/> and the count restarts.</summary>
    /// <returns>True if this failure locked the account.</returns>
    public bool RegisterFailedLogin(DateTimeOffset now, int maxFailures, TimeSpan lockoutDuration)
    {
        FailedLoginCount++;
        if (FailedLoginCount < maxFailures)
        {
            return false;
        }

        LockoutEndAt = now + lockoutDuration;
        FailedLoginCount = 0;
        return true;
    }

    public void RegisterSuccessfulLogin(DateTimeOffset now)
    {
        FailedLoginCount = 0;
        LockoutEndAt = null;
        LastLoginAt = now;
    }

    public Result Deactivate()
    {
        if (IsSystem)
        {
            return Result.Failure(Error.Conflict("user.system_immutable", "The system identity cannot be changed."));
        }

        IsActive = false;
        return Result.Success();
    }

    public Result Activate()
    {
        if (IsSystem)
        {
            return Result.Failure(Error.Conflict("user.system_immutable", "The system identity cannot be changed."));
        }

        IsActive = true;
        return Result.Success();
    }
}
