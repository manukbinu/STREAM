using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Brings a deleted financial year of the working company back, as it was, together with the periods that were deleted with it (the ones that went in the same save;
/// a period deleted on its own earlier stays deleted). Refused if a live year of the company now has its code or overlaps its days. Restoring what is not deleted is
/// not an error.
/// </summary>
public sealed record RestoreFinancialYearCommand(long Id) : ICommand<FinancialYearDetail>;

internal sealed class RestoreFinancialYearHandler(IAdministrationDb db, IOrgContext org) : IHandler<RestoreFinancialYearCommand, FinancialYearDetail>
{
    public async Task<Result<FinancialYearDetail>> HandleAsync(RestoreFinancialYearCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var year = await FinancialSupport.LockAndLoadYearAsync(db, companyId, command.Id, includeDeleted: true, cancellationToken);
        if (year is null)
        {
            return FinancialYearErrors.NotFound;
        }

        if (!year.IsDeleted)
        {
            return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
        }

        // Only a Draft was ever deleted, and a Draft is what comes back.
        var deletedAt = year.DeletedAt;

        // FinancialYears hides the deleted ones, so a hit is a live year of this company: another one that has taken the code, or the days, in the meantime.
        if (await db.FinancialYears.AnyAsync(other => other.CompanyId == companyId && other.NormalizedCode == year.NormalizedCode, cancellationToken))
        {
            return FinancialErrors.YearCodeTaken();
        }

        if (await FinancialSupport.YearOverlapAsync(db, companyId, year.Id, year.StartDate, year.EndDate, cancellationToken) is { } overlap)
        {
            return overlap;
        }

        var restored = year.Restore();
        if (restored.IsFailure)
        {
            return restored.Error;
        }

        // The periods that went with it, which is to say those deleted at the very moment it was.
        var deletedWithIt = await db.FinancialPeriodsIncludingDeleted()
            .Where(period => period.FinancialYearId == year.Id && period.IsDeleted && period.DeletedAt == deletedAt)
            .ToListAsync(cancellationToken);

        foreach (var period in deletedWithIt)
        {
            var periodRestored = period.Restore();
            if (periodRestored.IsFailure)
            {
                return periodRestored.Error;
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (FinancialSupport.RaceLostOn(exception) is not null)
        {
            return FinancialSupport.RaceLostOn(exception)!;
        }

        return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
    }
}
