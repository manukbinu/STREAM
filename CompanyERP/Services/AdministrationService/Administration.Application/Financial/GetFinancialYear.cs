using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>One financial year of the working company, with its periods in order. One of another company, or one that is deleted, is answered as one that does not exist, unless a deleted one is asked for (<c>includeDeleted</c>); its periods were deleted with it and are not listed.</summary>
public sealed record GetFinancialYearQuery(long Id, bool IncludeDeleted = false) : IQuery<FinancialYearDetail>;

internal sealed class GetFinancialYearHandler(IAdministrationDb db, IOrgContext org) : IHandler<GetFinancialYearQuery, FinancialYearDetail>
{
    public async Task<Result<FinancialYearDetail>> HandleAsync(GetFinancialYearQuery query, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var row = await (query.IncludeDeleted ? db.FinancialYearsIncludingDeleted() : db.FinancialYears).AsNoTracking()
            .Where(year => year.CompanyId == companyId && year.Id == query.Id)
            .Select(year => new { Year = year, Version = EF.Property<uint>(year, FinancialMapping.VersionProperty) })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return FinancialYearErrors.NotFound;
        }

        var periods = await FinancialMapping.PeriodsOfYearAsync(db, row.Year.Id, row.Year.Code, cancellationToken);
        return FinancialMapping.YearDetailOf(row.Year, row.Version, periods);
    }
}
