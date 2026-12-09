using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Contracts.Organization;

namespace CompanyERP.Administration.Application.Organization;

/// <summary>What happened to a row of a table, as far as the question "which change is this?" needs to know.</summary>
public enum RowChange
{
    /// <summary>Nothing that is worth an event: the row is unchanged, or is not one of ours.</summary>
    None = 0,

    /// <summary>A new row.</summary>
    Added,

    /// <summary>An existing row with at least one column changed.</summary>
    Modified,

    /// <summary>The row was removed (the platform makes that a soft delete).</summary>
    Removed,
}

/// <summary>
/// Turns what happened to a company, branch, financial year or financial period row into the event its subscribers are sent, written once and tested on its own. The database context only looks at its
/// change tracker and passes the facts here, so which kind a transition is, and what the event says, is not decided anywhere else.
/// </summary>
public static class OrgEventFactory
{
    /// <summary>
    /// Which kind of change a row went through, or null when it needs no event. A soft delete is a row that became deleted, whether it was removed or flagged;
    /// a restore is a deleted row that became live. Anything else that touched a column is an update. A row only read, or saved with nothing changed, is not news.
    /// </summary>
    public static OrgChangeKind? KindOf(RowChange change, bool wasDeleted, bool isDeleted) => change switch
    {
        RowChange.Added => OrgChangeKind.Created,
        RowChange.Removed => OrgChangeKind.Deleted,
        RowChange.Modified when !wasDeleted && isDeleted => OrgChangeKind.Deleted,
        RowChange.Modified when wasDeleted && !isDeleted => OrgChangeKind.Restored,
        RowChange.Modified => OrgChangeKind.Updated,
        _ => null,
    };

    /// <summary>The event for a company, with the state it has after the change (a removed row is deleted, whatever its flag still says).</summary>
    public static OrgChangedEvent ForCompany(Company company, OrgChangeKind kind, long changedBy, DateTimeOffset occurredAt) => new(
        Guid.CreateVersion7(),
        occurredAt,
        OrgEntities.Company,
        kind,
        company.Id,
        company.Id,
        company.Code,
        company.Name,
        company.IsActive,
        IsDeleted: company.IsDeleted || kind == OrgChangeKind.Deleted,
        changedBy);

    /// <summary>
    /// The event for a branch. A new branch has not been stamped with its company yet when the event is made, so the company it is being made in is given;
    /// for a branch that already has one, the one it has wins.
    /// </summary>
    public static OrgChangedEvent ForBranch(Branch branch, long workingCompanyId, OrgChangeKind kind, long changedBy, DateTimeOffset occurredAt) => new(
        Guid.CreateVersion7(),
        occurredAt,
        OrgEntities.Branch,
        kind,
        branch.Id,
        branch.CompanyId != 0 ? branch.CompanyId : workingCompanyId,
        branch.Code,
        branch.Name,
        branch.IsActive,
        IsDeleted: branch.IsDeleted || kind == OrgChangeKind.Deleted,
        changedBy);

    /// <summary>
    /// The event for a financial year, with its days and its status as they are after the change. Like a branch, a new year has not been stamped with its company yet when the
    /// event is made, so the company it is being made in is given.
    /// </summary>
    public static OrgChangedEvent ForFinancialYear(FinancialYear year, long workingCompanyId, OrgChangeKind kind, long changedBy, DateTimeOffset occurredAt) => new(
        Guid.CreateVersion7(),
        occurredAt,
        OrgEntities.FinancialYear,
        kind,
        year.Id,
        year.CompanyId != 0 ? year.CompanyId : workingCompanyId,
        year.Code,
        year.Name,
        year.IsActive,
        IsDeleted: year.IsDeleted || kind == OrgChangeKind.Deleted,
        changedBy)
    {
        StartDate = year.StartDate,
        EndDate = year.EndDate,
        Status = year.Status.ToString(),
    };

    /// <summary>The event for a financial period: its days, its status, its number and the year it belongs to, as they are after the change.</summary>
    public static OrgChangedEvent ForFinancialPeriod(FinancialPeriod period, long workingCompanyId, OrgChangeKind kind, long changedBy, DateTimeOffset occurredAt) => new(
        Guid.CreateVersion7(),
        occurredAt,
        OrgEntities.FinancialPeriod,
        kind,
        period.Id,
        period.CompanyId != 0 ? period.CompanyId : workingCompanyId,
        period.Code,
        period.Name,
        period.IsActive,
        IsDeleted: period.IsDeleted || kind == OrgChangeKind.Deleted,
        changedBy)
    {
        StartDate = period.StartDate,
        EndDate = period.EndDate,
        Status = period.Status.ToString(),
        SequenceNumber = period.SequenceNumber,
        FinancialYearId = period.FinancialYearId,
    };
}
