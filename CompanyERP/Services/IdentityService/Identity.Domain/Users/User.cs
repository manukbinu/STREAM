using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Domain.Users;

/// <summary>
/// A person (or the platform itself) known to the system. Holds who they are, how they prove it, the state that decides whether they may sign in,
/// and where they start working (the default company and branch). Which companies and branches they may use are rows of their own
/// (<see cref="Organization.UserOrgAccess"/>), unless <see cref="HasAllCompaniesAccess"/> says every company is theirs.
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

    /// <summary>Whether the person may sign in. Changed by <see cref="Activate"/> and <see cref="Deactivate"/>, each of which records the change as an activity of its own.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    /// <summary>True only for the platform's own identity. It owns seeded and background rows and can never sign in.</summary>
    public bool IsSystem { get; private set; }

    /// <summary>Set for a new account and after an administrator's reset: the person may do nothing but change the password.</summary>
    [RecordedByActivity]
    public bool MustChangePassword { get; private set; }

    /// <summary>
    /// The person may use every company, present and future (the bootstrap administrator). Set only by the seed and the migrator, never by the
    /// application: <see cref="GrantAllCompaniesAccess"/> is visible to the Infrastructure project and to nobody above it, so no request can reach it.
    /// </summary>
    public bool HasAllCompaniesAccess { get; private set; }

    /// <summary>The company the person starts in at a first sign-in, if it is still one of theirs. Changed only with the rest of their access (<see cref="ChangeAccess"/>).</summary>
    [RecordedByActivity]
    public long? DefaultCompanyId { get; private set; }

    /// <summary>The branch the person starts in, within <see cref="DefaultCompanyId"/>.</summary>
    [RecordedByActivity]
    public long? DefaultBranchId { get; private set; }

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

    /// <summary>
    /// The person chose a new password themselves, having given the current one: it is stored (hashed), any lockout ends, and they no longer have to choose another. Recorded
    /// as one activity, filed with the other things a person does to sign in rather than with the administration of people, and never with a password or its hash. The change of
    /// the flag that says they must choose a password is part of it, so it is not recorded a second time.
    /// </summary>
    public void ChangePassword(string passwordHash)
    {
        SetPassword(passwordHash, mustChange: false);
        Raise(UserActivities.ChangePassword, $"'{Username}' changed their password", module: "Authentication", section: null);
    }

    /// <summary>
    /// The person chose a new password from the link emailed to them. The same as <see cref="ChangePassword"/>, except that the proof was the link and
    /// not the current password, and the entry says so.
    /// </summary>
    public void ChangePasswordByResetLink(string passwordHash)
    {
        SetPassword(passwordHash, mustChange: false);
        Raise(UserActivities.ChangePassword, $"'{Username}' chose a new password from an emailed reset link", module: "Authentication", section: null);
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

    /// <summary>Switches the person off. Nothing changes (and nothing is recorded) if they already are off.</summary>
    public Result Deactivate()
    {
        if (IsSystem)
        {
            return Result.Failure(SystemImmutable);
        }

        if (IsActive)
        {
            IsActive = false;
            Raise(UserActivities.ChangeStatus, $"Deactivated user '{Username}'", new { isActive = true }, new { isActive = false });
        }

        return Result.Success();
    }

    /// <summary>Switches the person on. Nothing changes (and nothing is recorded) if they already are on.</summary>
    public Result Activate()
    {
        if (IsSystem)
        {
            return Result.Failure(SystemImmutable);
        }

        if (!IsActive)
        {
            IsActive = true;
            Raise(UserActivities.ChangeStatus, $"Activated user '{Username}'", new { isActive = false }, new { isActive = true });
        }

        return Result.Success();
    }

    /// <summary>
    /// An administrator sets the person's password: the person must choose their own at the next sign-in, and any lockout ends. Recorded as one
    /// activity (never with the password or its hash); the sessions are ended by whoever calls this.
    /// </summary>
    public Result ResetPassword(string passwordHash)
    {
        if (IsSystem)
        {
            return Result.Failure(SystemImmutable);
        }

        SetPassword(passwordHash, mustChange: true);
        Raise(UserActivities.ResetPassword, $"An administrator reset the password of '{Username}'");
        return Result.Success();
    }

    /// <summary>
    /// Gives the person every company. Only the seed and the migrator do this (the bootstrap administrator, and the people the development and test command
    /// makes), which is why it is not public: the Application project, and so every request, cannot call it.
    /// </summary>
    internal void GrantAllCompaniesAccess() => HasAllCompaniesAccess = true;

    /// <summary>
    /// Records that the person's roles changed. The roles are rows of their own; the change is written with the same save as them, as one activity
    /// against the person's record.
    /// </summary>
    public void RecordRoleChange(string description, object before, object after) =>
        Raise(UserActivities.ChangeRoles, description, before, after);

    /// <summary>
    /// Records that one permission was given to the person directly, or taken from them (or a direct rule was lifted), as one activity against their record. The rules
    /// are rows of their own (<see cref="Authorization.UserPermissionRule"/>); the entry is written in the same save as they are.
    /// </summary>
    /// <param name="activityType"><see cref="UserActivities.GrantPermission"/> or <see cref="UserActivities.RevokePermission"/>.</param>
    public void RecordRuleChange(string activityType, string description, object before, object after, object? details = null) =>
        Raise(activityType, description, before, after, details);

    /// <summary>
    /// Changes where the person starts working, and records the change of their companies and branches (the rows are saved by the caller, in the same
    /// save) as one activity against their record. A branch needs a company.
    /// </summary>
    public Result ChangeAccess(long? defaultCompanyId, long? defaultBranchId, string description, object before, object after)
    {
        if (IsSystem)
        {
            return Result.Failure(SystemImmutable);
        }

        if (defaultBranchId is not null && defaultCompanyId is null)
        {
            return Result.Failure(Error.BusinessRule("access.invalid_default", "A default branch needs a default company."));
        }

        DefaultCompanyId = defaultCompanyId;
        DefaultBranchId = defaultBranchId;
        Raise(UserActivities.ChangeAccess, description, before, after);
        return Result.Success();
    }

    private static Error SystemImmutable => Error.Conflict("user.system_immutable", "The system identity cannot be changed.");
}

/// <summary>
/// The names of the activities a user raises. The activity log filters on these exact strings; they are the values of <c>ActivityTypes</c> in
/// Contracts, which the domain does not reference, and a test requires the two to agree.
/// </summary>
public static class UserActivities
{
    public const string ChangeStatus = "ChangeUserStatus";
    public const string ResetPassword = "ResetPassword";
    public const string ChangePassword = "ChangePassword";
    public const string ChangeRoles = "ChangeUserRole";
    public const string ChangeAccess = "ChangeUserAccess";
    public const string GrantPermission = "GrantPermission";
    public const string RevokePermission = "RevokePermission";
}
