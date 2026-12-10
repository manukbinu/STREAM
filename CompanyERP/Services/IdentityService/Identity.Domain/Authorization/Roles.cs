using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Domain.Authorization;

/// <summary>
/// A named bundle of permissions that users inherit. Roles only grant; denying is something done to one user. The System Administrator role is
/// the platform's own and cannot be changed or switched off, so there is always a way back in.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class Role : AuditableEntity, IHasAuditLabel
{
    private Role()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Whether the role grants anything. Changed by <see cref="Activate"/> and <see cref="Deactivate"/>, each of which records the change as an activity of its own.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public bool IsSystem { get; private set; }

    public string AuditLabel => Name;

    public static Role Create(string code, string name, string? description, bool isSystem = false) => new()
    {
        Code = code,
        Name = name,
        Description = description,
        IsActive = true,
        IsSystem = isSystem,
    };

    public Result Edit(string name, string? description)
    {
        if (IsSystem)
        {
            return Result.Failure(SystemRoleImmutable);
        }

        Name = name;
        Description = description;
        return Result.Success();
    }

    /// <summary>Switches the role off: everyone who holds it stops getting what it grants. Nothing changes (and nothing is recorded) if it already is off.</summary>
    public Result Deactivate()
    {
        if (IsSystem)
        {
            return Result.Failure(SystemRoleImmutable);
        }

        if (IsActive)
        {
            IsActive = false;
            Raise(RoleActivities.ChangeStatus, $"Deactivated role '{Name}'", new { isActive = true }, new { isActive = false });
        }

        return Result.Success();
    }

    /// <summary>Switches the role on. Nothing changes (and nothing is recorded) if it already is on.</summary>
    public Result Activate()
    {
        if (IsSystem)
        {
            return Result.Failure(SystemRoleImmutable);
        }

        if (!IsActive)
        {
            IsActive = true;
            Raise(RoleActivities.ChangeStatus, $"Activated role '{Name}'", new { isActive = false }, new { isActive = true });
        }

        return Result.Success();
    }

    /// <summary>
    /// Records that one permission was given to the role or taken from it, as one activity against the role's record. What a role grants is rows of its own
    /// (<see cref="RoleGrant"/>); the entry is written in the same save as they are, so a grant and its record commit together or not at all.
    /// </summary>
    /// <param name="activityType"><see cref="RoleActivities.GrantPermission"/> or <see cref="RoleActivities.RevokePermission"/>.</param>
    public void RecordGrantChange(string activityType, string description, object before, object after, object? details = null) =>
        Raise(activityType, description, before, after, details);

    private static Error SystemRoleImmutable => Error.Conflict("role.system_immutable", "A system role cannot be changed.");
}

/// <summary>The names of the activities a role raises (the values of <c>ActivityTypes</c> in Contracts, which the domain does not reference; a test requires them to agree).</summary>
public static class RoleActivities
{
    public const string ChangeStatus = "ChangeStatus";
    public const string GrantPermission = "GrantPermission";
    public const string RevokePermission = "RevokePermission";
}

/// <summary>Roles the platform itself relies on. They are created by the migrator, marked as system roles, and cannot be changed or removed.</summary>
public static class SystemRoles
{
    /// <summary>Granted every action on every module root. There is no super-user flag: this role is how the first administrator can do everything.</summary>
    public const string SystemAdministrator = "system-administrator";
}

/// <summary>A user holds a role. The change is recorded as an explicit activity event by whoever makes it, not as a row change.</summary>
[NotAudited]
public sealed class UserRole : AuditableEntity
{
    private UserRole()
    {
    }

    public long UserId { get; private set; }

    public long RoleId { get; private set; }

    public static UserRole Create(long userId, long roleId) => new() { UserId = userId, RoleId = roleId };
}

/// <summary>
/// A role grants an action on a node (the <c>role_permissions</c> table). The node may be at any level: granting on a module covers every section, menu and page beneath it,
/// including pages added later. <see cref="ActionId"/> may be the built-in "all" action.
/// </summary>
[NotAudited]
public sealed class RoleGrant : AuditableEntity
{
    private RoleGrant()
    {
    }

    public long RoleId { get; private set; }

    public long NodeId { get; private set; }

    public long ActionId { get; private set; }

    public static RoleGrant Create(long roleId, long nodeId, long actionId) => new() { RoleId = roleId, NodeId = nodeId, ActionId = actionId };
}

/// <summary>
/// A permission given or taken from one user directly, apart from their roles (the <c>user_permissions</c> table). A denial beats every grant, whatever its source; a grant
/// extends what the roles give. At most one effect exists per user, node and action. Stored separately from role permissions on purpose.
/// </summary>
[NotAudited]
public sealed class UserPermissionRule : AuditableEntity
{
    private UserPermissionRule()
    {
    }

    public long UserId { get; private set; }

    public long NodeId { get; private set; }

    public long ActionId { get; private set; }

    public PermissionEffect Effect { get; private set; }

    /// <summary>Why an administrator did this; shown beside the permission.</summary>
    public string? Reason { get; private set; }

    public static UserPermissionRule Create(long userId, long nodeId, long actionId, PermissionEffect effect, string? reason) => new()
    {
        UserId = userId,
        NodeId = nodeId,
        ActionId = actionId,
        Effect = effect,
        Reason = reason,
    };

    public void Change(PermissionEffect effect, string? reason)
    {
        Effect = effect;
        Reason = reason;
    }
}

/// <summary>Whose security snapshot a change affects.</summary>
public enum AuthzSubjectKind
{
    /// <summary>One user (their roles, direct permissions, status or sessions changed).</summary>
    User = 0,

    /// <summary>Everyone who holds one role (the role's permissions or status changed).</summary>
    Role = 1,

    /// <summary>Everyone (the permission catalog changed).</summary>
    Everyone = 2,
}

/// <summary>
/// One entry of the change feed: "something that affects this subject's permissions changed". It is written in the same transaction as the
/// change itself, automatically, and other services poll the feed to drop whatever they have cached. Rows are purged after a day: the feed
/// only needs to cover the time a service might be away.
/// </summary>
[NotAudited]
public sealed class AuthzChange : AuditableEntity
{
    private AuthzChange()
    {
    }

    public AuthzSubjectKind Kind { get; private set; }

    /// <summary>The user or role id; null for <see cref="AuthzSubjectKind.Everyone"/>.</summary>
    public long? SubjectId { get; private set; }

    /// <summary>
    /// The id of the database transaction that made the change, filled in by PostgreSQL itself when the row is inserted. Because a transaction's
    /// rows become visible all at once, "everything below the oldest running transaction" is a cursor that can never skip a change.
    /// </summary>
    public long TransactionId { get; private set; }

    public static AuthzChange ForUser(long userId) => new() { Kind = AuthzSubjectKind.User, SubjectId = userId };

    public static AuthzChange ForRole(long roleId) => new() { Kind = AuthzSubjectKind.Role, SubjectId = roleId };

    public static AuthzChange ForEveryone() => new() { Kind = AuthzSubjectKind.Everyone };
}
