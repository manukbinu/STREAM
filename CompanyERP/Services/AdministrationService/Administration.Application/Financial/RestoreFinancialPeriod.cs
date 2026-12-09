using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Brings a deleted financial period of the working company back, as it was. Only a Draft is ever deleted, so only a Draft comes back; its year must be there (live) and a
/// Draft or Open, and no live period may now overlap its days or have its code or number. Restoring what is not deleted is not an error.
/// </summary>
public sealed record RestoreFinancialPeriodCommand(long Id) : ICommand<FinancialPeriodDetail>;

internal sealed class RestoreFinancialPeriodHandler(IAdministrationDb db, IOrgContext org) : IHandler<RestoreFinancialPeriodCommand, FinancialPeriodDetail>
{
    public async Task<Result<FinancialPeriodDetail>> HandleAsync(RestoreFinancialPeriodCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var (period, year) = await FinancialSupport.LockAndLoadPeriodAsync(db, companyId, command.Id, includeDeleted: true, cancellationToken);
        if (period is null)
        {
            return FinancialPeriodErrors.NotFound;
        }

        if (!period.IsDeleted)
        {
            return await FinancialMapping.PeriodDetailAsync(db, period, cancellationToken);
        }

        if (year is null or { IsDeleted: true })
        {
            return FinancialErrors.YearDeleted(period.Name, year?.Name ?? string.Empty);
        }

        var frozen = year.CanHavePeriodsChanged();
        if (frozen.IsFailure)
        {
            return frozen.Error;
        }

        // FinancialPeriods hides the deleted ones, so a hit is a live period: another one that has taken the days, the code or the number in the meantime.
        if (await FinancialSupport.PeriodOverlapAsync(db, companyId, period.Id, period.StartDate, period.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == period.FinancialYearId && other.NormalizedCode == period.NormalizedCode, cancellationToken))
        {
            return FinancialErrors.PeriodCodeTaken();
        }

        if (await db.FinancialPeriods.AnyAsync(other => other.FinancialYearId == period.FinancialYearId && other.SequenceNumber == period.SequenceNumber, cancellationToken))
        {
            return FinancialErrors.SequenceTaken(period.SequenceNumber);
        }

        var restored = period.Restore();
        if (restored.IsFailure)
        {
            return restored.Error;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (FinancialSupport.RaceLostOn(exception) is not null)
        {
            return FinancialSupport.RaceLostOn(exception)!;
        }

        return FinancialMapping.PeriodDetailOf(period, year.Code, FinancialMapping.VersionOf(db, period));
    }
}
