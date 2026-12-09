using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Switches a financial period on or off, which a period that is Open cannot be. It needs no version: it states the end it wants, so asking for what already is
/// changes nothing (no entry in the activity log, no event).
/// </summary>
public sealed record SetFinancialPeriodActiveCommand(long Id, bool Active) : ICommand<FinancialPeriodDetail>;

internal sealed class SetFinancialPeriodActiveHandler(IAdministrationDb db, IOrgContext org) : IHandler<SetFinancialPeriodActiveCommand, FinancialPeriodDetail>
{
    public async Task<Result<FinancialPeriodDetail>> HandleAsync(SetFinancialPeriodActiveCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var (period, _) = await FinancialSupport.LockAndLoadPeriodAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (period is null)
        {
            return FinancialPeriodErrors.NotFound;
        }

        var changed = command.Active ? period.Activate() : period.Deactivate();
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await FinancialMapping.PeriodDetailAsync(db, period, cancellationToken);
    }
}
