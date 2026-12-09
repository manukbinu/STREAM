using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Organization;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Organization;

/// <summary>What was sent again, by kind.</summary>
public sealed record RepublishResult(int Companies, int Branches);

/// <summary>
/// Sends every company and every branch again, deleted ones included, as <see cref="OrgChangeKind.Synced"/>: the current state of each, which is how a copy that
/// has gone wrong, or was never made, is rebuilt. A <c>Synced</c> event only brings a copy up to date; it never gives anyone access. Nothing changes here: the
/// events are queued, and delivered like any other.
/// </summary>
public sealed record RepublishOrgCommand : ICommand<RepublishResult>;

internal sealed class RepublishOrgHandler(IAdministrationDb db, OrgContext org, ICurrentUser currentUser, TimeProvider time) : IHandler<RepublishOrgCommand, RepublishResult>
{
    public async Task<Result<RepublishResult>> HandleAsync(RepublishOrgCommand command, CancellationToken cancellationToken)
    {
        // A service call, not a person's request, so there is no working company: this reads the branches of every company, which only system scope may.
        org.SetSystem(SystemScopeReasons.Maintenance);

        var now = time.GetUtcNow();
        var changedBy = currentUser.UserId ?? SystemIdentity.SystemUserId;

        var companies = await db.CompaniesIncludingDeleted().AsNoTracking().OrderBy(company => company.Id).ToListAsync(cancellationToken);
        var branches = await db.BranchesIncludingDeleted().AsNoTracking().OrderBy(branch => branch.Id).ToListAsync(cancellationToken);

        foreach (var company in companies)
        {
            db.StageOrgEvent(OrgEventFactory.ForCompany(company, OrgChangeKind.Synced, changedBy, now));
        }

        foreach (var branch in branches)
        {
            db.StageOrgEvent(OrgEventFactory.ForBranch(branch, branch.CompanyId, OrgChangeKind.Synced, changedBy, now));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new RepublishResult(companies.Count, branches.Count);
    }
}
