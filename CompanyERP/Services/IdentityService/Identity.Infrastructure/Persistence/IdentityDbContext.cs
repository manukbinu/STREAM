using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace CompanyERP.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext), IIdentityDb
{
    protected override string Schema => DatabaseSchemas.Identity;

    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<MailConfiguration> MailConfigurations => Set<MailConfiguration>();

    public DbSet<UserMailAccount> UserMailAccounts => Set<UserMailAccount>();

    public DbSet<MailDispatch> MailDispatches => Set<MailDispatch>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<PermissionAction> PermissionActions => Set<PermissionAction>();

    public DbSet<PermissionNode> PermissionNodes => Set<PermissionNode>();

    public DbSet<PermissionEntry> PermissionEntries => Set<PermissionEntry>();

    public DbSet<RoleGrant> RoleGrants => Set<RoleGrant>();

    public DbSet<UserPermissionRule> UserPermissionRules => Set<UserPermissionRule>();

    public DbSet<AuthzChange> AuthzChanges => Set<AuthzChange>();

    public DbSet<OrgCompany> OrgCompanies => Set<OrgCompany>();

    public DbSet<OrgBranch> OrgBranches => Set<OrgBranch>();

    public DbSet<UserOrgAccess> UserOrgAccess => Set<UserOrgAccess>();

    // Every save notes, in the same transaction, which users and roles it may have changed the permissions of (see AuthzChangeRecorder).
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AuthzChangeRecorder.Record(this);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AuthzChangeRecorder.Record(this);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);

        base.OnModelCreating(modelBuilder);

        // Inside this schema the "who" columns are real references: created_by, modified_by and deleted_by point at identity.users
        // for every table, the outbox included. (Other services keep them as plain values; no key crosses a service boundary.)
        var auditable = modelBuilder.Model.GetEntityTypes()
            .Where(entityType => typeof(AuditableEntity).IsAssignableFrom(entityType.ClrType))
            .Select(entityType => entityType.ClrType)
            .ToList();

        foreach (var clrType in auditable)
        {
            var entity = modelBuilder.Entity(clrType);

            foreach (var column in new[] { nameof(AuditableEntity.CreatedBy), nameof(AuditableEntity.ModifiedBy), nameof(AuditableEntity.DeletedBy) })
            {
                entity.HasOne(typeof(User)).WithMany().HasForeignKey(column).OnDelete(DeleteBehavior.Restrict);
            }
        }

        // The copies of Administration's companies and branches keep the id of the company or branch they copy: it is given, never generated here. The platform
        // gives every table an id from the schema's sequence, which is right for everything Identity owns and wrong for these two, so it is switched off for them.
        foreach (var copy in new[] { typeof(OrgCompany), typeof(OrgBranch) })
        {
            var id = modelBuilder.Entity(copy).Property(nameof(Entity.Id));
            id.ValueGeneratedNever();
            id.Metadata.SetValueGenerationStrategy(NpgsqlValueGenerationStrategy.None);
            id.Metadata.SetHiLoSequenceName(null);
            id.Metadata.SetHiLoSequenceSchema(null);
        }
    }
}
