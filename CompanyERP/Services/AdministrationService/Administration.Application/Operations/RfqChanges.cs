using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Makes an RFQ from what a form says, for the RFQ's own form and for whatever else makes RFQs on a person's behalf (the reading of a customer's files). It saves as it goes, because the rows
/// that belong to an RFQ need the RFQ to have its company and branch first; the caller's transaction is what makes it all one.
/// </summary>
internal sealed class RfqCreator(IAdministrationDb db, BranchReach reach, RfqRows rows, DocumentNumberService numbers, ICallerSecurity caller, TimeProvider time)
{
    public async Task<Result<Rfq>> CreateAsync(RfqInput input, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is null)
        {
            return OperationsErrors.BranchRequired;
        }

        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        input = await rows.WithProposedItemDetailsAsync(input, cancellationToken);
        if (await rows.RefusalAsync(input, null, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        // The number is taken under the lock of its kind and year and saved with the RFQ, in this transaction: a request that fails gives its number back.
        var number = await numbers.NextRfqNumberAsync(cancellationToken);
        var rfq = Rfq.Create(number, input.ToProfile(), FinancialSupport.ChangeBy(snapshot, time).ByName);
        db.Rfqs.Add(rfq);
        await db.SaveChangesAsync(cancellationToken);

        // The RFQ has its company and branch now, which the rows that belong to it take.
        var added = await rows.ApplyAsync(rfq, input, cancellationToken);
        if (added.IsFailure)
        {
            return added.Error;
        }

        if (added.Value.Parts.Count > 0)
        {
            rfq.RecordRelatedChange($"Added the {string.Join(", ", added.Value.Parts)} of RFQ '{rfq.Number}'", null, added.Value.After);
        }

        await db.SaveChangesAsync(cancellationToken);
        return rfq;
    }
}

internal sealed class CreateRfqHandler(IAdministrationDb db, RfqCreator creator, RfqDetails details) : IHandler<CreateRfqCommand, RfqDetail>
{
    public async Task<Result<RfqDetail>> HandleAsync(CreateRfqCommand command, CancellationToken cancellationToken)
    {
        var made = await creator.CreateAsync(command, cancellationToken);
        return made.IsFailure
            ? made.Error
            : await details.OfAsync(made.Value, db.VersionOf(made.Value), cancellationToken);
    }
}

internal sealed class UpdateRfqHandler(IAdministrationDb db, RfqRows rows, RfqDetails details) : IHandler<UpdateRfqCommand, RfqDetail>
{
    public async Task<Result<RfqDetail>> HandleAsync(UpdateRfqCommand command, CancellationToken cancellationToken)
    {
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

        // Whoever is waited for, or has been told, is relying on what the RFQ says: it cannot be changed under them.
        if (!rfq.IsChangeable)
        {
            return RfqErrors.NotChangeable(rfq.Number, rfq.Status);
        }

        var input = await rows.WithProposedItemDetailsAsync(command, cancellationToken);
        if (await rows.RefusalAsync(input, rfq, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var updated = rfq.Update(input.ToProfile());
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var changed = await rows.ApplyAsync(rfq, input, cancellationToken);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value.Parts.Count > 0)
        {
            rfq.RecordRelatedChange($"Updated the {string.Join(", ", changed.Value.Parts)} of RFQ '{rfq.Number}'", changed.Value.Before, changed.Value.After);
        }

        await db.SaveChangesAsync(cancellationToken);

        return await details.OfAsync(rfq, db.VersionOf(rfq), cancellationToken);
    }
}

internal sealed class DeleteRfqHandler(IAdministrationDb db) : IHandler<DeleteRfqCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteRfqCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var rfq = await db.RfqsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            if (!rfq.IsDeleted)
            {
                var allowed = rfq.CanBeDeleted();
                if (allowed.IsFailure)
                {
                    return allowed.Error;
                }

                db.Rfqs.Remove(rfq);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreRfqHandler(IAdministrationDb db, RfqDetails details) : IHandler<RestoreRfqCommand, RfqDetail>
{
    public Task<Result<RfqDetail>> HandleAsync(RestoreRfqCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqDetail>(db, async () =>
        {
            var rfq = await db.RfqsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            if (rfq.IsDeleted)
            {
                var restored = rfq.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            return await details.OfAsync(rfq, db.VersionOf(rfq), cancellationToken);
        });
}
