using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Hands a cost sheet to the people who approve cost sheets, with what the person has put in: every figure is written down as it stands, the role that approves it is kept, and every holder of that role is told,
/// in one save. The person says which costs they were looking at; if the comparison says others by now, nothing is submitted. That holds to the last moment: the comparison's own version moves with this save, so
/// one that is taken back while it runs makes it start over and see that.
/// </summary>
internal sealed class SubmitCostSheetHandler(
    IAdministrationDb db,
    CostSheetLoader loader,
    CostSheetWriter writer,
    Notifier notifier,
    CostSheetDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<SubmitCostSheetCommand, CostSheetDetail>
{
    public Task<Result<CostSheetDetail>> HandleAsync(SubmitCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CostSheetDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var input = command.Input;
            var opened = await writer.OpenAsync(command.Id, input.Version!.Value, cancellationToken);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            if (settings?.CostSheetApproverRoleId is not { } roleId)
            {
                return CostSheetErrorsOf.NoApprover;
            }

            // The comparison is read before its prices, never after: what changes in between is then either seen in the prices or refused by the version.
            var sheet = opened.Value;
            var comparison = await db.PriceComparisons.FirstAsync(candidate => candidate.Id == sheet.ComparisonId, cancellationToken);
            var board = await loader.DraftAsync(sheet, track: true, cancellationToken);
            var state = await loader.WithAsync(board, input, cancellationToken);
            if (state.IsFailure)
            {
                return state.Error;
            }

            var result = board.Work(state.Value);
            if (result.Stamp != input.Stamp)
            {
                return CostSheetErrorsOf.CostsChanged;
            }

            if (result.Problems.Count > 0)
            {
                return CostSheetErrorsOf.NotReady(result.Problems);
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var (charges, _) = writer.Write(board, state.Value);
            await SettleAsync(charges, result, cancellationToken);
            db.CostSheetLines.AddRange(result.Items.Select(item => CostSheetLine.Create(board.Revision, item)));
            board.Revision.Submit(result, by);
            comparison.RecordCosted();

            var rfq = await db.Rfqs.AsNoTracking().FirstAsync(candidate => candidate.Id == sheet.RfqId, cancellationToken);
            var submitted = sheet.Submit(roleId, settings.CostSheetApproverRoleName ?? string.Empty, rfq.Number, by);
            if (submitted.IsFailure)
            {
                return submitted.Error;
            }

            var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
            notifier.ToRoleAboutCostSheet(
                roleId,
                sheet,
                NotificationKinds.CostSheetSubmitted,
                $"{sheet.Number} is waiting for your approval",
                $"For {rfq.Number} from {customer?.Name ?? "a customer"}{(rfq.Title is { } title ? $": {title}" : string.Empty)}. Submitted by {by.ByName}.");

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(sheet, cancellationToken);
        });

    /// <summary>Writes beside each charge what it comes to, at which rate and under which name. The charges are the ones that were reckoned, in the same order.</summary>
    private async Task SettleAsync(IReadOnlyList<CostSheetCharge> charges, CostingResult result, CancellationToken cancellationToken)
    {
        var typeIds = charges.Select(charge => charge.ChargeTypeId).Distinct().ToList();
        var names = await db.ChargeTypesIncludingDeleted().AsNoTracking().Where(type => typeIds.Contains(type.Id)).ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);
        var costed = result.Items.ToDictionary(item => item.Item.Key, item => item.Charges, StringComparer.Ordinal);
        foreach (var charge in charges)
        {
            // An item the comparison leaves out has none that count; what was set for it stays, in case it comes back.
            var reckoned = charge.ItemKey is null ? result.Charges : costed.GetValueOrDefault(charge.ItemKey, []);
            var worth = charge.Position <= reckoned.Count ? reckoned[charge.Position - 1] : null;
            charge.Settle(names[charge.ChargeTypeId], worth?.Rate, worth?.Amount);
        }
    }
}

/// <summary>
/// One of those who hold the role that approves the cost sheet accepts it: it is Approved, the request leaves every list at once, and the person who submitted it is told. The approver says which version they
/// were looking at: a sheet can be taken back, changed and submitted again while it is open on somebody's screen, and nobody approves prices they have not seen.
/// </summary>
internal sealed class ApproveCostSheetHandler(
    IAdministrationDb db,
    CostSheetLoader loader,
    Notifier notifier,
    CostSheetDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<ApproveCostSheetCommand, CostSheetDetail>
{
    public Task<Result<CostSheetDetail>> HandleAsync(ApproveCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CostSheetDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var sheet = await db.CostSheets.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (CostSheetApproval.Refusal(sheet, sheet is null ? 0 : db.VersionOf(sheet), command.Version, me) is { } refusal)
            {
                return refusal;
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var approved = sheet!.Approve(by);
            if (approved.IsFailure)
            {
                return approved.Error;
            }

            var revision = (await loader.LatestAsync([sheet], track: true, cancellationToken))[sheet.Id];
            revision.Approve(by);
            await notifier.ResolveCostSheetRequestsAsync(sheet.Id, cancellationToken);
            notifier.ToUserAboutCostSheet(
                revision.SubmittedBy ?? sheet.CreatedBy,
                sheet,
                NotificationKinds.CostSheetApproved,
                $"{sheet.Number} was approved",
                $"{by.ByName} approved it.");

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(sheet, cancellationToken);
        });
}

/// <summary>
/// One of the approvers sends the cost sheet back, saying why: it is Returned and can be changed again, the request leaves every list, and the person who submitted it is told. The reason can speak of costs and of
/// the profit, so the notification does not repeat it: it is read in the cost sheet, by whoever may see that.
/// </summary>
internal sealed class ReturnCostSheetHandler(
    IAdministrationDb db,
    CostSheetLoader loader,
    CostSheetWriter writer,
    Notifier notifier,
    CostSheetDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<ReturnCostSheetCommand, CostSheetDetail>
{
    public Task<Result<CostSheetDetail>> HandleAsync(ReturnCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CostSheetDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var sheet = await db.CostSheets.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (CostSheetApproval.Refusal(sheet, sheet is null ? 0 : db.VersionOf(sheet), command.Version, me) is { } refusal)
            {
                return refusal;
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var returned = sheet!.Return(command.Reason, by);
            if (returned.IsFailure)
            {
                return returned.Error;
            }

            var revision = (await loader.LatestAsync([sheet], track: true, cancellationToken))[sheet.Id];
            var submittedBy = revision.SubmittedBy ?? sheet.CreatedBy;
            await writer.ReopenAsync(revision, cancellationToken);
            await notifier.ResolveCostSheetRequestsAsync(sheet.Id, cancellationToken);
            notifier.ToUserAboutCostSheet(
                submittedBy,
                sheet,
                NotificationKinds.CostSheetReturned,
                $"{sheet.Number} was returned",
                $"{by.ByName} returned it with a reason. Open it to read why.");

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(sheet, cancellationToken);
        });
}

internal static class CostSheetApproval
{
    /// <summary>
    /// Why this person cannot decide about this cost sheet now, if they cannot. Another approver may have decided first: then the second one is told so, and not that they are too late with a version.
    /// </summary>
    public static Error? Refusal(CostSheet? sheet, uint version, uint? seen, SecuritySnapshot me)
    {
        if (sheet is null)
        {
            return CostSheetErrorsOf.NotFound;
        }

        if (sheet.Status != CostSheetStatus.Submitted)
        {
            return CostSheetErrors.NotWaiting(sheet.Number, sheet.Status);
        }

        if (sheet.ApproverRoleId is not { } role || !me.HoldsRole(role))
        {
            return CostSheetErrorsOf.NotAnApprover;
        }

        return version == seen ? null : CommonErrors.StaleRecord;
    }
}
