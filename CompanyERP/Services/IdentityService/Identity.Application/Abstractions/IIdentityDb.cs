using CompanyERP.Common.Application.Persistence;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Domain.Organization;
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

    /// <summary>The tracking entry of an entity: how a handler reads a record's row version and marks a row as touched.</summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    DbSet<User> Users { get; }

    DbSet<UserSession> UserSessions { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<PasswordResetToken> PasswordResetTokens { get; }

    DbSet<MailConfiguration> MailConfigurations { get; }

    DbSet<UserMailAccount> UserMailAccounts { get; }

    DbSet<MailDispatch> MailDispatches { get; }

    DbSet<Role> Roles { get; }

    DbSet<UserRole> UserRoles { get; }

    DbSet<PermissionAction> PermissionActions { get; }

    DbSet<PermissionNode> PermissionNodes { get; }

    DbSet<PermissionEntry> PermissionEntries { get; }

    DbSet<RoleGrant> RoleGrants { get; }

    DbSet<UserPermissionRule> UserPermissionRules { get; }

    /// <summary>Identity's copy of the companies Administration owns.</summary>
    DbSet<OrgCompany> OrgCompanies { get; }

    /// <summary>Identity's copy of the branches Administration owns.</summary>
    DbSet<OrgBranch> OrgBranches { get; }

    /// <summary>The companies and branches each person may work in.</summary>
    DbSet<UserOrgAccess> UserOrgAccess { get; }
}
