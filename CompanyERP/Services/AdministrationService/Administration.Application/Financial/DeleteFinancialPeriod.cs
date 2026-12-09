using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Deletes a financial period of the working company, which is a soft delete: the row stays, hidden, and can be restored. Only a Draft can be deleted, one that was
/// never opened, and only while its year is a Draft or Open. Deleting what is already deleted is not an error.
/// </summary>
public sealed record DeleteFinancialPeriodCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteFinancialPeriodHandler(IAdministrationDb db, IOrgContext org) : IHandler<DeleteFinancialPeriodCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteFinancialPeriodCommand command, CancellationToken cancellationToken)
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

        if (period.IsDeleted)
        {
            return Unit.Value;
        }

        var allowed = period.CanBeDeleted();
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var frozen = year?.CanHavePeriodsChanged();
        if (frozen is { IsFailure: true })
        {
            return frozen.Error;
        }

        db.FinancialPeriods.Remove(period);
        await db.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
