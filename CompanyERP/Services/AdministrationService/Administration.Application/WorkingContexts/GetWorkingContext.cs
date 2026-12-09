using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>
/// What the signed-in person works in, settled from what they last chose and what they may use now (see <see cref="WorkingContextResolver"/>). It only reads:
/// restoring the remembered choice is not a change, so nothing is written and nothing is logged. A person who may use no company gets none, and is told so.
/// </summary>
public sealed record GetWorkingContextQuery : IQuery<WorkingContext>;

internal sealed class GetWorkingContextHandler(IAdministrationDb db, ICallerSecurity caller, OrgContext org) : IHandler<GetWorkingContextQuery, WorkingContext>
{
    public async Task<Result<WorkingContext>> HandleAsync(GetWorkingContextQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        var companies = await WorkingContextSupport.LoadChoosableCompaniesAsync(db, snapshot.Scope, cancellationToken);
        var scope = WorkingContextSupport.Confirmed(snapshot.Scope, companies);
        var remembered = await WorkingContextSupport.LoadRememberedAsync(db, snapshot.UserId, cancellationToken);

        var resolved = WorkingContextResolver.Resolve(scope, remembered);
        if (resolved.CompanyId is not { } companyId)
        {
            return new WorkingContext(new CurrentContext(null, null, null, null), resolved.Missing, companies);
        }

        var company = companies.First(candidate => candidate.Id == companyId);

        ContextRef? branch = null;
        if (resolved.BranchId is { } branchId)
        {
            // The branches are read through the platform's company filter, set to the one company the person is about to work in.
            WorkingContextSupport.WorkIn(org, scope.FindCompany(companyId)!);
            branch = await WorkingContextSupport.FindBranchAsync(db, companyId, branchId, cancellationToken);
        }

        var missing = branch is null ? new[] { MissingContext.Branch } : [];
        return new WorkingContext(new CurrentContext(company, branch, null, null), missing, companies);
    }
}
