using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>
/// What the signed-in person works in, settled from what they last chose and what they may use now (see <see cref="WorkingContextResolver"/>). It only reads:
/// restoring the remembered choice is not a change, so nothing is written and nothing is logged. A person who may use no company gets none, and is told so. The
/// financial period is settled within the company by the same kind of rule (the one they used there, else the Open one that holds today in the company's time zone, else the
/// latest Open one, else the latest that can be chosen); a company with none to choose has nothing missing.
/// </summary>
public sealed record GetWorkingContextQuery : IQuery<WorkingContext>;

internal sealed class GetWorkingContextHandler(IAdministrationDb db, ICallerSecurity caller, OrgContext org, TimeProvider time) : IHandler<GetWorkingContextQuery, WorkingContext>
{
    public async Task<Result<WorkingContext>> HandleAsync(GetWorkingContextQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        var companies = await WorkingContextSupport.LoadChoosableCompaniesAsync(db, snapshot.Scope, cancellationToken);
        var scope = WorkingContextSupport.Confirmed(snapshot.Scope, companies);
        var rememberedRows = await WorkingContextSupport.LoadRememberedAsync(db, snapshot.UserId, cancellationToken);

        var resolved = WorkingContextResolver.Resolve(scope, rememberedRows);
        if (resolved.CompanyId is not { } companyId)
        {
            return new WorkingContext(new CurrentContext(null, null, null, null), resolved.Missing, companies);
        }

        var company = companies.First(candidate => candidate.Id == companyId);

        // Everything below is read through the platform's company filter, set to the one company the person is about to work in.
        WorkingContextSupport.WorkIn(org, scope.FindCompany(companyId)!);

        ContextRef? branch = null;
        if (resolved.BranchId is { } branchId)
        {
            branch = await WorkingContextSupport.FindBranchAsync(db, companyId, branchId, cancellationToken);
        }

        var selectable = await WorkingContextSupport.LoadSelectablePeriodsAsync(db, companyId, cancellationToken);
        var remembered = rememberedRows.FirstOrDefault(row => row.CompanyId == companyId)?.FinancialPeriodId;
        var today = selectable.Count == 0 ? default : await WorkingContextSupport.TodayAsync(db, companyId, time, cancellationToken);
        var period = WorkingContextResolver.ResolvePeriod(selectable, remembered, today) is { } periodId ? selectable.First(candidate => candidate.Id == periodId) : null;

        var settled = new ResolvedContext(companyId, branch?.Id, period?.Id, PeriodsAvailable: selectable.Count > 0);
        var current = new CurrentContext(
            company,
            branch,
            period is null ? null : WorkingContextSupport.YearRefOf(period),
            period is null ? null : WorkingContextSupport.ToRef(period));

        return new WorkingContext(current, settled.Missing, companies);
    }
}
