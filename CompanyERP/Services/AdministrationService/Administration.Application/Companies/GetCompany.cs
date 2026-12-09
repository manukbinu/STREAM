using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>One company, if the caller may see it. One they may not see is answered exactly as one that does not exist.</summary>
public sealed record GetCompanyQuery(long Id) : IQuery<CompanyDetail>;

internal sealed class GetCompanyHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<GetCompanyQuery, CompanyDetail>
{
    public async Task<Result<CompanyDetail>> HandleAsync(GetCompanyQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        var row = await db.Companies.AsNoTracking()
            .VisibleTo(snapshot)
            .Where(company => company.Id == query.Id)
            .Select(company => new { Company = company, Version = EF.Property<uint>(company, CompanyMapping.VersionProperty) })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return CompanyErrors.NotFound;
        }

        return CompanyMapping.DetailOf(row.Company, row.Version, await db.BranchesOf(row.Company.Id).CountAsync(cancellationToken));
    }
}
