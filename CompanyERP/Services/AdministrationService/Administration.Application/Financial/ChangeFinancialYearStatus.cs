using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Opens, closes, locks or reopens a financial year of the working company. The year is locked first, so nothing that depends on its periods runs beside it, and
/// then what is judged is what is there: the rules of the life cycle are the entity's, and the activity it raises is written in the same save as the change. A reopening
/// says why (<see cref="Reason"/>), and which permission it needs depends on the status of the year, so the handler asks for it (Closed needs <c>reopen</c>, Locked needs
/// <c>reopen-locked</c>) once it has read the year; the endpoint only asks for one or the other. Asking for an action the year's status does not allow, as another person's
/// action has just made it, is answered as a stale record.
/// </summary>
public sealed record ChangeFinancialYearStatusCommand(long Id, FinancialAction Action, string? Reason = null) : ICommand<FinancialYearDetail>;

internal sealed class ChangeFinancialYearStatusHandler(IAdministrationDb db, IOrgContext org, ICallerSecurity caller, TimeProvider time)
    : IHandler<ChangeFinancialYearStatusCommand, FinancialYearDetail>
{
    private const string MayNotReopen = "You may not reopen financial years.";
    private const string MayNotReopenClosed = "You may not reopen a closed financial year.";
    private const string MayNotReopenLocked = "You may not reopen a locked financial year.";

    public async Task<Result<FinancialYearDetail>> HandleAsync(ChangeFinancialYearStatusCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        // Reopening has no permission of its own at the endpoint (which one depends on the status), so somebody who holds neither is refused before anything is read:
        // what a year's status is, or whether it exists, is not for them to learn from the answer.
        if (command.Action == FinancialAction.Reopen
            && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Reopen)
            && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked))
        {
            return FinancialErrorsOf.PermissionDenied(MayNotReopen);
        }

        var year = await FinancialSupport.LockAndLoadYearAsync(db, companyId, command.Id, includeDeleted: false, cancellationToken);
        if (year is null)
        {
            return FinancialYearErrors.NotFound;
        }

        var change = FinancialSupport.ChangeBy(snapshot, time);
        var outcome = command.Action switch
        {
            FinancialAction.Open => year.Open(change, await FinancialSupport.PeriodsOfAsync(db, year.Id, cancellationToken)),
            FinancialAction.Close => year.Close(change, await FinancialSupport.PeriodsOfAsync(db, year.Id, cancellationToken)),
            FinancialAction.Lock => year.Lock(change, await FinancialSupport.PeriodsOfAsync(db, year.Id, cancellationToken)),
            _ => Reopen(year, command.Reason, change),
        };

        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await FinancialMapping.YearDetailAsync(db, year, cancellationToken);
    }

    private Result Reopen(FinancialYear year, string? reason, StatusChange change)
    {
        if (year.Status == FinancialPeriodStatus.Locked)
        {
            return caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked)
                ? year.ReopenLocked(reason, change)
                : Result.Failure(FinancialErrorsOf.PermissionDenied(MayNotReopenLocked));
        }

        if (year.Status == FinancialPeriodStatus.Closed && !caller.Allows(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Reopen))
        {
            return Result.Failure(FinancialErrorsOf.PermissionDenied(MayNotReopenClosed));
        }

        // A Closed year is reopened; any other (Draft or Open) is not in a status that can be, and the entity says so.
        return year.Reopen(reason, change);
    }
}
