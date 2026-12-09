using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Opens, closes, locks or reopens a financial period of the working company. Its year is locked (shared) first, so the year is not opened, closed or locked beneath it,
/// and the period is read after that; the rules of the life cycle are the entity's, and the activity it raises is written in the same save as the change. A reopening says
/// why (<see cref="Reason"/>), and which permission it needs depends on the status of the period, so the handler asks for it (Closed needs <c>reopen</c>, Locked needs
/// <c>reopen-locked</c>) once it has read the period; the endpoint only asks for one or the other.
/// </summary>
public sealed record ChangeFinancialPeriodStatusCommand(long Id, FinancialAction Action, string? Reason = null) : ICommand<FinancialPeriodDetail>;

internal sealed class ChangeFinancialPeriodStatusHandler(IAdministrationDb db, IOrgContext org, ICallerSecurity caller, TimeProvider time)
    : IHandler<ChangeFinancialPeriodStatusCommand, FinancialPeriodDetail>
{
    private const string MayNotReopen = "You may not reopen financial periods.";
    private const string MayNotReopenClosed = "You may not reopen a closed financial period.";
    private const string MayNotReopenLocked = "You may not reopen a locked financial period.";

    public async Task<Result<FinancialPeriodDetail>> HandleAsync(ChangeFinancialPeriodStatusCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        if (command.Action == FinancialAction.Reopen
            && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Reopen)
            && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.ReopenLocked))
        {
            return FinancialErrorsOf.PermissionDenied(MayNotReopen);
        }

        var (period, year) = await FinancialSupport.LockAndLoadPeriodAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (period is null)
        {
            return FinancialPeriodErrors.NotFound;
        }

        if (year is null or { IsDeleted: true })
        {
            return FinancialErrors.YearDeleted(period.Name, year?.Name ?? string.Empty);
        }

        var change = FinancialSupport.ChangeBy(snapshot, time);
        var outcome = command.Action switch
        {
            FinancialAction.Open => period.Open(change, year),
            FinancialAction.Close => period.Close(change),
            FinancialAction.Lock => period.Lock(change),
            _ => Reopen(period, year, command.Reason, change),
        };

        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return FinancialMapping.PeriodDetailOf(period, year.Code, FinancialMapping.VersionOf(db, period));
    }

    private Result Reopen(FinancialPeriod period, FinancialYear year, string? reason, StatusChange change)
    {
        if (period.Status == FinancialPeriodStatus.Locked)
        {
            return caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.ReopenLocked)
                ? period.ReopenLocked(reason, change, year)
                : Result.Failure(FinancialErrorsOf.PermissionDenied(MayNotReopenLocked));
        }

        if (period.Status == FinancialPeriodStatus.Closed && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Reopen))
        {
            return Result.Failure(FinancialErrorsOf.PermissionDenied(MayNotReopenClosed));
        }

        // A Closed period is reopened; any other (Draft or Open) is not in a status that can be, and the entity says so.
        return period.Reopen(reason, change, year);
    }
}
