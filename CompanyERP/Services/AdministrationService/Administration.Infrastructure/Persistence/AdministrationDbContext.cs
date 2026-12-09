using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>
/// Administration's database: the platform tables every context gets (the outbox), each person's appearance choices, the companies and their branches, and what
/// each person last chose to work in. The branch table is the one branch-scoped rows of this service will refer to.
/// Every save notes, in the same transaction, which companies and branches it changes and queues the event that tells Identity (see <see cref="OrgChangeTracking"/>).
/// </summary>
public sealed class AdministrationDbContext(
    DbContextOptions<AdministrationDbContext> options,
    IOrgContext orgContext,
    TimeProvider timeProvider,
    ICurrentUser currentUser)
    : ErpDbContext(options, orgContext), IAdministrationDb
{
    // Kept in a field of their own: the base class takes the organizational context too, and capturing the parameter would be a second claim on it.
    private readonly IOrgContext _org = orgContext;

    protected override string Schema => DatabaseSchemas.Administration;

    /// <summary>The platform adds the key <c>(id, company_id)</c> to it, which the composite foreign keys of branch-scoped tables refer to.</summary>
    protected override Type BranchEntityType => typeof(Branch);

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<UserWorkingContext> UserWorkingContexts => Set<UserWorkingContext>();

    public IQueryable<Company> CompaniesIncludingDeleted() => Companies.IncludeDeleted();

    public IQueryable<Branch> BranchesIncludingDeleted() => Branches.IncludeDeleted();

    public IQueryable<Branch> BranchesOf(long companyId) =>
        Branches.IgnoreQueryFilters([ErpFilters.Company]).Where(branch => branch.CompanyId == companyId);

    public void StageOrgEvent(OrgChangedEvent change) =>
        Set<OutboxMessage>().Add(OutboxMessage.Create(
            change.EventId,
            OutboxDestinations.Identity,
            OutboxMessageTypes.OrgChanged,
            JsonSerializer.Serialize(change, ActivityJson.Options),
            change.OccurredAt));

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        OrgChangeTracking.Stage(this, _org.CompanyId, timeProvider, currentUser);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        OrgChangeTracking.Stage(this, _org.CompanyId, timeProvider, currentUser);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AdministrationDbContext).Assembly);

        // The text function the queries compare and sort with: the database's own lower(), which is built in and so is never created by a migration.
        modelBuilder.HasDbFunction(typeof(SqlText).GetMethod(nameof(SqlText.Lower), [typeof(string)])!).HasName("lower").IsBuiltIn();

        base.OnModelCreating(modelBuilder);
    }
}
