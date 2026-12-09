using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Deletes a financial year of the working company, which is a soft delete: the row stays, hidden, and can be restored. Only a Draft can be deleted, one that was
/// never opened. Its periods (all Draft too) are deleted with it, in the same save, so none of them is left to block the days of a year made in its place.
/// Deleting what is already deleted is not an error.
/// </summary>
public sealed record DeleteFinancialYearCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteFinancialYearHandler(IAdministrationDb db, IOrgContext org) : IHandler<DeleteFinancialYearCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteFinancialYearCommand command, CancellationToken cancellationToken)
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

        if (year.IsDeleted)
        {
            return Unit.Value;
        }

        var allowed = year.CanBeDeleted();
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var periods = await FinancialSupport.PeriodsOfAsync(db, year.Id, cancellationToken);
        foreach (var period in periods)
        {
            // A Draft year has only Draft periods (a period opens only in an Open year), so this cannot refuse; it is here so that it can never delete an opened one.
            var periodAllowed = period.CanBeDeleted();
            if (periodAllowed.IsFailure)
            {
                return periodAllowed.Error;
            }
        }

        db.FinancialPeriods.RemoveRange(periods);
        db.FinancialYears.Remove(year);
        await db.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
