using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>One branch of the working company, if the caller may see it. One of another company, or one they may not see, is answered as one that does not exist. A deleted one only when it is asked for (<c>includeDeleted</c>).</summary>
public sealed record GetBranchQuery(long Id, bool IncludeDeleted = false) : IQuery<BranchDetail>;

internal sealed class GetBranchHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<GetBranchQuery, BranchDetail>
{
    public async Task<Result<BranchDetail>> HandleAsync(GetBranchQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        var row = await (query.IncludeDeleted ? db.BranchesIncludingDeleted() : db.Branches).AsNoTracking()
            .Where(branch => branch.CompanyId == companyId && branch.Id == query.Id)
            .VisibleTo(snapshot, companyId)
            .Select(branch => new { Branch = branch, Version = EF.Property<uint>(branch, BranchMapping.VersionProperty) })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? BranchErrors.NotFound : BranchMapping.DetailOf(row.Branch, row.Version);
    }
}
