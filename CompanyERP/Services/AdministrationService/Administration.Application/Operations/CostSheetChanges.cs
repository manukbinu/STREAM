using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Puts what a person has set into the rows of a cost sheet, and says in the log what that changes: which parts and which items, and no amount, percentage or rate.</summary>
internal sealed class CostSheetWriter(IAdministrationDb db)
{
    /// <summary>The cost sheet with this id, to be changed by somebody who was looking at this version of it.</summary>
    public async Task<Result<CostSheet>> OpenAsync(long id, uint version, CancellationToken cancellationToken)
    {
        var sheet = await db.CostSheets.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (sheet is null)
        {
            return CostSheetErrorsOf.NotFound;
        }

        // Not "change it again first": while its proposal is finalised or not accepted, nobody can.
        if (sheet.ClosedAs is { } outcome)
        {
            return CostSheetErrors.Closed(sheet.Number, outcome);
        }

        if (!sheet.IsChangeable)
        {
            return CostSheetErrors.NotChangeable(sheet.Number, sheet.Status);
        }

        if (db.VersionOf(sheet) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(sheet, version);
        return sheet;
    }

    /// <returns>The charges as they stand now, and whether anything changed: nothing is written for a save that says what is already there.</returns>
    public (IReadOnlyList<CostSheetCharge> Charges, bool Changed) Write(CostSheetBoard board, CostSheetState state)
    {
        var parts = board.Revision.Change(board.Basis.Currency, state.ProfitPercent, state.Rates, state.Remarks).ToList();
        var numbers = board.Basis.Items.ToDictionary(item => item.Key, item => item.What.Number, StringComparer.Ordinal);
        void Say(string what, IEnumerable<string> keys)
        {
            var which = keys.Where(numbers.ContainsKey).Select(key => numbers[key]).Order().ToList();
            if (which.Count > 0)
            {
                parts.Add($"{what} {PriceComparing.Items(which)}");
            }
        }

        Say("the profit percentage of", board.Revision.ChangeItemProfits([.. state.Items.Where(own => own.Value.ProfitPercent is not null).Select(own => new CostItemProfit(own.Key, own.Value.ProfitPercent!.Value))]));

        var held = board.Charges.ToLookup(charge => charge.ItemKey ?? string.Empty, StringComparer.Ordinal);
        var charges = new List<CostSheetCharge>();
        if (Put(board.Revision, null, held[string.Empty], state.Charges, charges))
        {
            parts.Add("the charges for the whole RFQ");
        }

        var changed = new List<string>();
        foreach (var key in held.Select(group => group.Key).Where(key => key.Length > 0).Concat(state.Items.Keys).Distinct(StringComparer.Ordinal))
        {
            if (Put(board.Revision, key, held[key], state.Items.TryGetValue(key, out var own) ? own.Charges : [], charges))
            {
                changed.Add(key);
            }
        }

        Say("the charges of", changed);
        if (parts.Count == 0)
        {
            return (charges, false);
        }

        board.Sheet.RecordSaved(parts);
        return (charges, true);
    }

    /// <summary>The charges of one item, or of the whole RFQ: the rows there are take what is wanted, in its order; more are made, and those that are left over go.</summary>
    /// <returns>Whether that changed anything.</returns>
    private bool Put(CostSheetRevision revision, string? itemKey, IEnumerable<CostSheetCharge> held, IReadOnlyList<CostCharge> wanted, List<CostSheetCharge> charges)
    {
        var rows = held.OrderBy(charge => charge.Position).ToList();
        var changed = rows.Count != wanted.Count;
        foreach (var (place, charge) in wanted.Index())
        {
            if (place < rows.Count)
            {
                changed |= rows[place].Change(charge);
                charges.Add(rows[place]);
                continue;
            }

            var made = CostSheetCharge.Create(revision, itemKey, place + 1, charge);
            db.CostSheetCharges.Add(made);
            charges.Add(made);
        }

        db.CostSheetCharges.RemoveRange(rows.Skip(wanted.Count));
        return changed;
    }

    /// <summary>
    /// The sheet can be worked on again, because it was sent back or taken back: what was kept of it goes, and it follows the comparison. What people have set stays.
    /// </summary>
    public async Task ReopenAsync(CostSheetRevision revision, CancellationToken cancellationToken)
    {
        revision.Reopen();
        db.CostSheetLines.RemoveRange(await db.CostSheetLines.Where(line => line.RevisionId == revision.Id).ToListAsync(cancellationToken));
        foreach (var charge in await db.CostSheetCharges.Where(charge => charge.RevisionId == revision.Id).ToListAsync(cancellationToken))
        {
            charge.Unsettle();
        }
    }
}

/// <summary>
/// Makes the cost sheet of an RFQ whose prices have been compared, in the RFQ's own branch: a draft with the selected suppliers' prices, no charges yet, and no profit until somebody enters it. An RFQ has one.
/// </summary>
internal sealed class CreateCostSheetHandler(
    IAdministrationDb db,
    OrgContext org,
    ComparisonLoader comparisons,
    DocumentNumberService numbers,
    CostSheetDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<CreateCostSheetCommand, CostSheetDetail>
{
    public async Task<Result<CostSheetDetail>> HandleAsync(CreateCostSheetCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == command.Input.RfqId, cancellationToken);
        if (rfq is null)
        {
            return CostSheetErrorsOf.RfqUnavailable;
        }

        // Taken before looking at what there is: whoever is making one in this company at this moment is waited for, and what they made is then seen. A refusal gives the number back.
        var number = await numbers.NextCostSheetNumberAsync(cancellationToken);
        var held = await db.CostSheets.AsNoTracking().Where(sheet => sheet.RfqId == rfq.Id).Select(sheet => sheet.Number).FirstOrDefaultAsync(cancellationToken);
        if (held is not null)
        {
            return CostSheetErrorsOf.AlreadyThere(rfq.Number, held);
        }

        var comparison = await db.PriceComparisons.FirstOrDefaultAsync(candidate => candidate.RfqId == rfq.Id, cancellationToken);
        if (comparison is null)
        {
            return CostSheetErrorsOf.RfqUnavailable;
        }

        if (comparison.Status != PriceComparisonStatus.Completed)
        {
            return CostSheetErrorsOf.ComparisonOpen(comparison.Number);
        }

        var currency = (await comparisons.LatestAsync([comparison], track: false, cancellationToken))[comparison.Id].Currency;
        org.WorkInBranchOf(rfq);
        var sheet = CostSheet.Create(number, comparison, FinancialSupport.ChangeBy(me, time));
        db.CostSheets.Add(sheet);
        db.CostSheetRevisions.Add(CostSheetRevision.FirstOf(sheet, currency));

        // The comparison's version moves with this save, so that nobody deletes it at the same moment without seeing the cost sheet.
        comparison.RecordCosted();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CostSheetErrorsOf.AlreadyThere();
        }

        return await details.OfAsync(sheet, cancellationToken);
    }
}

internal sealed class SaveCostSheetHandler(IAdministrationDb db, CostSheetLoader loader, CostSheetWriter writer, CostSheetDetails details) : IHandler<SaveCostSheetCommand, CostSheetDetail>
{
    public async Task<Result<CostSheetDetail>> HandleAsync(SaveCostSheetCommand command, CancellationToken cancellationToken)
    {
        var opened = await writer.OpenAsync(command.Id, command.Input.Version!.Value, cancellationToken);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var board = await loader.DraftAsync(opened.Value, track: true, cancellationToken);
        var state = await loader.WithAsync(board, command.Input, cancellationToken);
        if (state.IsFailure)
        {
            return state.Error;
        }

        if (writer.Write(board, state.Value).Changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return await details.OfAsync(opened.Value, cancellationToken);
    }
}

/// <summary>
/// Takes a submitted or approved cost sheet back: it is a draft again, with what people set, and follows the comparison; the request to approve it leaves every list. Whoever does it says which version they were
/// looking at, so that nobody undoes an approval they have not seen. Once its proposal has gone to the customer it stays: then only a revision of the proposal changes a price. Sending moves the version of the
/// cost sheet, so of two people who do the two at the same moment, one is told.
/// </summary>
internal sealed class ReopenCostSheetHandler(
    IAdministrationDb db,
    CostSheetLoader loader,
    CostSheetWriter writer,
    Notifier notifier,
    CostSheetDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<ReopenCostSheetCommand, CostSheetDetail>
{
    public Task<Result<CostSheetDetail>> HandleAsync(ReopenCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CostSheetDetail>(db, async () =>
        {
            if (caller.Snapshot is not { } me)
            {
                return CommonErrors.NotSignedIn;
            }

            var sheet = await db.CostSheets.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (sheet is null)
            {
                return CostSheetErrorsOf.NotFound;
            }

            if (sheet.IsChangeable)
            {
                return CostSheetErrors.NotSubmitted(sheet.Number);
            }

            if (sheet.ClosedAs is null && await db.ProposalSentWithAsync(sheet.Id, cancellationToken) is { } proposal)
            {
                return CostSheetErrorsOf.ProposalSent(sheet.Number, proposal);
            }

            if (db.VersionOf(sheet) != command.Version)
            {
                return CommonErrors.StaleRecord;
            }

            var reopened = sheet.Reopen(FinancialSupport.ChangeBy(me, time));
            if (reopened.IsFailure)
            {
                return reopened.Error;
            }

            await writer.ReopenAsync((await loader.LatestAsync([sheet], track: true, cancellationToken))[sheet.Id], cancellationToken);
            await notifier.ResolveCostSheetRequestsAsync(sheet.Id, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(sheet, cancellationToken);
        });
}

internal sealed class DeleteCostSheetHandler(IAdministrationDb db) : IHandler<DeleteCostSheetCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var sheet = await db.CostSheetsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (sheet is null)
            {
                return CostSheetErrorsOf.NotFound;
            }

            // Its versions and charges stay as they are and come back with it.
            if (!sheet.IsDeleted)
            {
                // The proposal first: whoever took an approved one back in order to delete it would lose the approval for nothing.
                if (await db.ProposalUsingAsync(sheet.Id, cancellationToken) is { } proposal)
                {
                    return CostSheetErrorsOf.HasProposal(sheet.Number, proposal);
                }

                var allowed = sheet.CanBeDeleted();
                if (allowed.IsFailure)
                {
                    return allowed.Error;
                }

                db.CostSheets.Remove(sheet);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreCostSheetHandler(IAdministrationDb db, CostSheetDetails details) : IHandler<RestoreCostSheetCommand, CostSheetDetail>
{
    public Task<Result<CostSheetDetail>> HandleAsync(RestoreCostSheetCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CostSheetDetail>(db, async () =>
        {
            var sheet = await db.CostSheetsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (sheet is null)
            {
                return CostSheetErrorsOf.NotFound;
            }

            if (sheet.IsDeleted)
            {
                // An RFQ has one cost sheet: if another was made since, this one stays deleted. And its costs are the comparison's, so that one has to be there.
                var other = await db.CostSheets.AsNoTracking().Where(candidate => candidate.RfqId == sheet.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                if (other is not null)
                {
                    var rfq = await db.Rfqs.AsNoTracking().Where(candidate => candidate.Id == sheet.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                    return CostSheetErrorsOf.AlreadyThere(rfq ?? "The RFQ", other);
                }

                var comparison = await db.PriceComparisonsIncludingDeleted().FirstAsync(candidate => candidate.Id == sheet.ComparisonId, cancellationToken);
                if (comparison.IsDeleted)
                {
                    return CostSheetErrorsOf.ComparisonDeleted(comparison.Number);
                }

                var restored = sheet.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                comparison.RecordCosted();
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return CostSheetErrorsOf.AlreadyThere();
                }
            }

            return await details.OfAsync(sheet, cancellationToken);
        });
}
