using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>
/// Notices, on every save, which changes can alter someone's permissions and writes a change-feed entry for each affected user or role in the
/// same transaction. Nothing has to remember to do this: a new handler that assigns a role, changes a grant or revokes a session is covered
/// because the change itself is what is observed. The feed is how every other service learns to drop what it has cached.
/// </summary>
public static class AuthzChangeRecorder
{
    private static readonly Dictionary<Type, Action<EntityEntry, Subjects>> Handlers = new()
    {
        // A user's own state: whether they may act, what they are called (the snapshot carries it), whether a password change is pending, and where they may
        // work (every company, or where they start: both are part of the scope in the snapshot).
        [typeof(User)] = (entry, subjects) =>
        {
            if (Touches(
                entry,
                nameof(User.IsActive),
                nameof(User.MustChangePassword),
                nameof(User.Username),
                nameof(User.DisplayName),
                nameof(User.IsDeleted),
                nameof(User.HasAllCompaniesAccess),
                nameof(User.DefaultCompanyId),
                nameof(User.DefaultBranchId)))
            {
                subjects.Users.Add(((User)entry.Entity).Id);
            }
        },
        [typeof(Role)] = (entry, subjects) =>
        {
            if (Touches(entry, nameof(Role.IsActive), nameof(Role.IsDeleted)))
            {
                subjects.Roles.Add(((Role)entry.Entity).Id);
            }
        },
        [typeof(UserRole)] = (entry, subjects) => subjects.Users.Add(((UserRole)entry.Entity).UserId),
        [typeof(RoleGrant)] = (entry, subjects) => subjects.Roles.Add(((RoleGrant)entry.Entity).RoleId),
        [typeof(UserPermissionRule)] = (entry, subjects) => subjects.Users.Add(((UserPermissionRule)entry.Entity).UserId),

        // Ending a session is what kills its access tokens within seconds. Starting or touching one changes nothing.
        [typeof(UserSession)] = (entry, subjects) =>
        {
            if (entry.State == EntityState.Modified && entry.Property(nameof(UserSession.RevokedAt)).IsModified)
            {
                subjects.Users.Add(((UserSession)entry.Entity).UserId);
            }
        },

        // The companies and branches a person may work in are part of their snapshot (its scope).
        [typeof(UserOrgAccess)] = (entry, subjects) => subjects.Users.Add(((UserOrgAccess)entry.Entity).UserId),

        // A company or branch that is switched on or off, deleted or restored, or new, changes the scope of everyone assigned to it, and a new one the scope of
        // everyone who may use every company; so the copy of either makes everyone's snapshot stale.
        [typeof(OrgCompany)] = (_, subjects) => subjects.Everyone = true,
        [typeof(OrgBranch)] = (_, subjects) => subjects.Everyone = true,

        // The catalog is shared by everyone: a page enabled, a module switched off, a new action.
        [typeof(PermissionNode)] = (_, subjects) => subjects.Everyone = true,
        [typeof(PermissionEntry)] = (_, subjects) => subjects.Everyone = true,
        [typeof(PermissionAction)] = (_, subjects) => subjects.Everyone = true,
    };

    /// <summary>The entity types whose changes feed the change feed. A test requires every entity of the model to be here or in <see cref="IgnoredTypes"/>.</summary>
    public static IReadOnlyCollection<Type> TrackedTypes => Handlers.Keys;

    /// <summary>Entity types that cannot affect anyone's permissions, each for a stated reason.</summary>
    public static IReadOnlyCollection<Type> IgnoredTypes { get; } =
    [
        typeof(RefreshToken), // rotating a token changes no permission; ending the session (UserSession) does
        typeof(PasswordResetToken), // a reset link changes no permission; using one ends sessions (UserSession)
        typeof(AuthzChange), // the feed itself
        typeof(MailConfiguration), // how email is sent changes nobody's permissions
        typeof(UserMailAccount), // the address a person sends mail from changes nobody's permissions
        typeof(MailDispatch), // the memory of which sends were made changes nobody's permissions
        typeof(OutboxMessage), // activity events
    ];

    public static void Record(DbContext context)
    {
        var subjects = new Subjects();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && Handlers.TryGetValue(entry.Entity.GetType(), out var handler))
            {
                handler(entry, subjects);
            }
        }

        if (subjects.Everyone)
        {
            // Everyone includes every user and role, so naming them as well would only repeat it.
            context.Set<AuthzChange>().Add(AuthzChange.ForEveryone());
            return;
        }

        foreach (var userId in subjects.Users)
        {
            context.Set<AuthzChange>().Add(AuthzChange.ForUser(userId));
        }

        foreach (var roleId in subjects.Roles)
        {
            context.Set<AuthzChange>().Add(AuthzChange.ForRole(roleId));
        }
    }

    /// <summary>A new or removed row always counts; a modified one only if one of the named properties changed.</summary>
    private static bool Touches(EntityEntry entry, params string[] properties) =>
        entry.State != EntityState.Modified || properties.Any(name => entry.Property(name).IsModified);

    private sealed class Subjects
    {
        public HashSet<long> Users { get; } = [];

        public HashSet<long> Roles { get; } = [];

        public bool Everyone { get; set; }
    }
}
