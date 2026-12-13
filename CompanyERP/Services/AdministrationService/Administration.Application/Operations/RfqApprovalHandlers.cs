using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal static class RfqApprovalErrors
{
    public static readonly Error NotAnApprover = Error.Forbidden("rfq.not_an_approver", "Only people in the role that approves RFQs can approve or return this RFQ.");

    public static readonly Error NoApprover = Error.BusinessRule(
        "rfq.no_approver",
        "No role has been chosen to approve RFQs yet. Ask an administrator to choose one in Operations, RFQ Settings.");

    public static Error NotReady(IReadOnlyList<string> problems) =>
        Error.Validation(
            "rfq.not_ready",
            problems.Count == 1 ? $"The RFQ cannot be submitted yet. {problems[0]}" : $"The RFQ cannot be submitted yet. {problems[0]} ({problems.Count - 1} more to put right.)",
            new Dictionary<string, string[]> { ["rfq"] = [.. problems] });
}

/// <summary>
/// Hands an RFQ to the people who approve RFQs. It is judged complete (every line has its item and its unit, and what the reading of the customer's files asked to be looked at has been),
/// somebody has to be chosen to approve it, and then, in one save: it is Submitted, keeping the role that approves it, and every holder of that role is told. What the person sent is the
/// version they looked at.
/// </summary>
internal sealed class SubmitRfqHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time, Notifier notifier, RfqDetails details) : IHandler<SubmitRfqCommand, RfqDetail>
{
    public Task<Result<RfqDetail>> HandleAsync(SubmitRfqCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            var version = command.Version!.Value;
            if (db.VersionOf(rfq) != version)
            {
                return CommonErrors.StaleRecord;
            }

            db.ExpectVersion(rfq, version);

            if (!rfq.IsChangeable)
            {
                return RfqErrors.NotChangeable(rfq.Number, rfq.Status);
            }

            var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            if (settings?.ApproverRoleId is not { } roleId)
            {
                return RfqApprovalErrors.NoApprover;
            }

            var problems = await RfqReadiness.ProblemsAsync(db, rfq, cancellationToken);
            if (problems.Count > 0)
            {
                return RfqApprovalErrors.NotReady(problems);
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var submitted = rfq.Submit(roleId, settings.ApproverRoleName ?? string.Empty, by);
            if (submitted.IsFailure)
            {
                return submitted.Error;
            }

            var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
            notifier.ToRole(
                roleId,
                rfq.CompanyId,
                rfq.BranchId,
                NotificationKinds.RfqSubmitted,
                $"{rfq.Number} is waiting for your approval",
                $"From {customer?.Name ?? "a customer"}{(rfq.Title is { } title ? $": {title}" : string.Empty)}. Submitted by {by.ByName}.",
                Notifier.LinkTo(rfq.Id),
                rfq.Id);

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(rfq, db.VersionOf(rfq), cancellationToken);
        });
}

/// <summary>One of those who hold the role that approves the RFQ accepts it: it is Approved, every request for approval of it leaves every list at once, and the person who made it is told.</summary>
internal sealed class ApproveRfqHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time, Notifier notifier, RfqDetails details) : IHandler<ApproveRfqCommand, RfqDetail>
{
    public Task<Result<RfqDetail>> HandleAsync(ApproveRfqCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            // Another approver may have decided first: what the second one reads is the RFQ as it now is, and it is not waiting.
            if (rfq.Status != RfqStatus.Submitted)
            {
                return RfqErrors.NotWaiting(rfq.Number, rfq.Status);
            }

            if (rfq.ApproverRoleId is not { } role || !me.HoldsRole(role))
            {
                return RfqApprovalErrors.NotAnApprover;
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var approved = rfq.Approve(by);
            if (approved.IsFailure)
            {
                return approved.Error;
            }

            await notifier.ResolveRequestsAsync(rfq.Id, cancellationToken);
            notifier.ToUser(
                rfq.CreatedBy,
                rfq.CompanyId,
                rfq.BranchId,
                NotificationKinds.RfqApproved,
                $"{rfq.Number} was approved",
                $"{by.ByName} approved it. It is ready for supplier quotation.",
                Notifier.LinkTo(rfq.Id),
                rfq.Id);

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(rfq, db.VersionOf(rfq), cancellationToken);
        });
}

/// <summary>One of the approvers sends the RFQ back, saying why: it is Returned and can be changed again, the requests leave every list, and the person who made it is told, with the reason.</summary>
internal sealed class ReturnRfqHandler(IAdministrationDb db, ICallerSecurity caller, TimeProvider time, Notifier notifier, RfqDetails details) : IHandler<ReturnRfqCommand, RfqDetail>
{
    public Task<Result<RfqDetail>> HandleAsync(ReturnRfqCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            if (rfq.Status != RfqStatus.Submitted)
            {
                return RfqErrors.NotWaiting(rfq.Number, rfq.Status);
            }

            if (rfq.ApproverRoleId is not { } role || !me.HoldsRole(role))
            {
                return RfqApprovalErrors.NotAnApprover;
            }

            var by = FinancialSupport.ChangeBy(me, time);
            var returned = rfq.Return(command.Reason, by);
            if (returned.IsFailure)
            {
                return returned.Error;
            }

            await notifier.ResolveRequestsAsync(rfq.Id, cancellationToken);
            notifier.ToUser(
                rfq.CreatedBy,
                rfq.CompanyId,
                rfq.BranchId,
                NotificationKinds.RfqReturned,
                $"{rfq.Number} was returned",
                $"{by.ByName}: {rfq.ReturnReason}",
                Notifier.LinkTo(rfq.Id),
                rfq.Id);

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(rfq, db.VersionOf(rfq), cancellationToken);
        });
}

internal sealed class SubmitRfqCommandValidator : AbstractValidator<SubmitRfqCommand>
{
    public SubmitRfqCommandValidator() =>
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the RFQ you are submitting.");
}

internal sealed class ReturnRfqCommandValidator : AbstractValidator<ReturnRfqCommand>
{
    public ReturnRfqCommandValidator() =>
        RuleFor(command => command.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => OrgText.CleanRequired(reason).Length > 0).WithMessage("Say why the RFQ is sent back.")
            .Must(reason => OrgText.CleanRequired(reason).Length <= Rfq.MaxReturnReason).WithMessage($"The reason can have at most {Rfq.MaxReturnReason} characters.");
}
