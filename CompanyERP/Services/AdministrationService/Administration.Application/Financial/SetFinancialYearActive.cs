using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Switches a financial year on or off, which a year that is Open cannot be. It needs no version: it states the end it wants, so asking for what already is
/// changes nothing (no entry in the activity log, no event).
/// </summary>
public sealed record SetFinancialYearActiveCommand(long Id, bool Active) : ICommand<FinancialYearDetail>;

internal sealed class SetFinancialYearActiveHandler(IAdministrationDb db, IOrgContext org) : IHandler<SetFinancialYearActiveCommand, FinancialYearDetail>
{
    public async Task<Result<FinancialYearDetail>> HandleAsync(SetFinancialYearActiveCommand command, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var year = await FinancialSupport.LockAndLoadYearAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (year is null)
        {
            return FinancialYearErrors.NotFound;
        }

        var changed = command.Active ? year.Activate() : year.Deactivate();
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
    }
}
