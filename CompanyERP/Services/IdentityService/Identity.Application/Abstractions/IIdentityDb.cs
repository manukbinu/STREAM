using CompanyERP.Common.Application.Persistence;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>
/// What Identity's handlers may do with the database: query its tables and save. Handlers depend on this interface, not on the
/// DbContext, so the Application layer stays free of the database provider.
/// </summary>
public interface IIdentityDb : IUnitOfWork
{
    /// <summary>Lets a handler throw away unsaved work, for example before trying again after a concurrent change.</summary>
    ChangeTracker ChangeTracker { get; }

    DbSet<User> Users { get; }

    DbSet<UserSession> UserSessions { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<Role> Roles { get; }

    DbSet<UserRole> UserRoles { get; }

    DbSet<PermissionAction> PermissionActions { get; }

    DbSet<PermissionNode> PermissionNodes { get; }

    DbSet<PermissionEntry> PermissionEntries { get; }

    DbSet<RoleGrant> RoleGrants { get; }

    DbSet<UserPermissionRule> UserPermissionRules { get; }
}
