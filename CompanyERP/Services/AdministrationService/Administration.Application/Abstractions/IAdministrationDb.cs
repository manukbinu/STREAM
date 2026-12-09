using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.Common.Application.Persistence;
using CompanyERP.Contracts.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>
/// What Administration's handlers may do with the database: query its tables and save. Handlers depend on this interface, not on the
/// DbContext, so the Application layer stays free of the database provider.
/// </summary>
public interface IAdministrationDb : IUnitOfWork
{
    /// <summary>Lets a handler throw away unsaved work, for example before trying again after a concurrent change.</summary>
    ChangeTracker ChangeTracker { get; }

    DbSet<UserPreference> UserPreferences { get; }

    /// <summary>The companies not deleted. Global master data: there is no company filter, and who may <em>see</em> a company is decided by the handler.</summary>
    DbSet<Company> Companies { get; }

    /// <summary>The branches of the working company, not deleted. Reading it with no working company is refused by the platform.</summary>
    DbSet<Branch> Branches { get; }

    /// <summary>What people last chose to work in. Never company-filtered: it is read across companies to find the one used last.</summary>
    DbSet<UserWorkingContext> UserWorkingContexts { get; }

    /// <summary>The tracker's entry for an entity, for what a handler must say about a row that is not a column of its own: the version it was read at.</summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;

    /// <summary>Every company, deleted ones included. Only the soft-delete filter is lifted.</summary>
    IQueryable<Company> CompaniesIncludingDeleted();

    /// <summary>Every branch of the working company, deleted ones included. Only the soft-delete filter is lifted: another company's branches stay out of reach.</summary>
    IQueryable<Branch> BranchesIncludingDeleted();

    /// <summary>
    /// The branches, not deleted, of one named company, whichever company the request is working in. Only the company filter is lifted, by name, and the
    /// company is named in the query itself, so no other company's rows can come back.
    /// </summary>
    IQueryable<Branch> BranchesOf(long companyId);

    /// <summary>Adds a company or branch change to the outbox, to be delivered to Identity. It is saved, or not, with whatever else the unit of work saves.</summary>
    void StageOrgEvent(OrgChangedEvent change);
}
