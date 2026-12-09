using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>
/// What the person may choose within one company: the branches they may use there, and its financial years and periods that are switched on and are not drafts (a
/// Closed or Locked period too: it can be chosen, to read). Every period names its year, so a header can offer the periods of the year chosen.
/// </summary>
public sealed record GetContextOptionsQuery(long CompanyId) : IQuery<ContextOptions>;

internal sealed class GetContextOptionsQueryValidator : AbstractValidator<GetContextOptionsQuery>
{
    public GetContextOptionsQueryValidator() => RuleFor(query => query.CompanyId).GreaterThan(0).WithMessage("Choose a company.");
}

internal sealed class GetContextOptionsHandler(IAdministrationDb db, ICallerSecurity caller, OrgContext org) : IHandler<GetContextOptionsQuery, ContextOptions>
{
    public async Task<Result<ContextOptions>> HandleAsync(GetContextOptionsQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        // A company they may not use, one that is switched off, one that is deleted and one that does not exist are all the same answer.
        var scope = snapshot.Scope.FindCompany(query.CompanyId);
        if (scope is not { IsUsable: true })
        {
            return WorkingContextSupport.CompanyNotAuthorized;
        }

        var company = await db.Companies.AsNoTracking()
            .Where(candidate => candidate.Id == query.CompanyId && candidate.IsActive)
            .Select(candidate => new ContextRef(candidate.Id, candidate.Code, candidate.Name))
            .FirstOrDefaultAsync(cancellationToken);
        if (company is null)
        {
            return WorkingContextSupport.CompanyNotAuthorized;
        }

        // The branches of this one company, through the platform's own company filter, and only the ones the person may use.
        WorkingContextSupport.WorkIn(org, scope);
        var usable = scope.Branches.Where(branch => branch.IsUsable).Select(branch => branch.BranchId).ToArray();

        var branches = usable.Length == 0
            ? []
            : await db.Branches.AsNoTracking()
                .Where(branch => branch.CompanyId == company.Id && usable.Contains(branch.Id) && branch.IsActive)
                .OrderBy(branch => SqlText.Lower(branch.Name))
                .ThenBy(branch => branch.Id)
                .Select(branch => new ContextRef(branch.Id, branch.Code, branch.Name))
                .ToListAsync(cancellationToken);

        var years = await WorkingContextSupport.LoadSelectableYearsAsync(db, company.Id, cancellationToken);
        var periods = await WorkingContextSupport.LoadSelectablePeriodsAsync(db, company.Id, cancellationToken);

        return new ContextOptions(company, branches, years, [.. periods.Select(WorkingContextSupport.ToRef)]);
    }
}
