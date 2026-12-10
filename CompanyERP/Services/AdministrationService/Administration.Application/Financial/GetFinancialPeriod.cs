using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>One financial period of the working company. One of another company, or one that is deleted, is answered as one that does not exist, unless a deleted one is asked for (<c>includeDeleted</c>).</summary>
public sealed record GetFinancialPeriodQuery(long Id, bool IncludeDeleted = false) : IQuery<FinancialPeriodDetail>;

internal sealed class GetFinancialPeriodHandler(IAdministrationDb db, IOrgContext org) : IHandler<GetFinancialPeriodQuery, FinancialPeriodDetail>
{
    public async Task<Result<FinancialPeriodDetail>> HandleAsync(GetFinancialPeriodQuery query, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var row = await (query.IncludeDeleted ? db.FinancialPeriodsIncludingDeleted() : db.FinancialPeriods).AsNoTracking()
            .Where(period => period.CompanyId == companyId && period.Id == query.Id)
            .Select(period => new { Period = period, Version = EF.Property<uint>(period, FinancialMapping.VersionProperty) })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return FinancialPeriodErrors.NotFound;
        }

        var yearCode = await db.FinancialYearsIncludingDeleted()
            .Where(year => year.Id == row.Period.FinancialYearId)
            .Select(year => year.Code)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        return FinancialMapping.PeriodDetailOf(row.Period, yearCode, row.Version);
    }
}
