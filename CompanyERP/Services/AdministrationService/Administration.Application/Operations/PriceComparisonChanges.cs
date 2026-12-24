using System.Globalization;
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

/// <summary>Puts what a person has decided into the rows of a draft, and says in the log what that changes: which parts and which items, whose IDs were selected, and no amount, rate or reason.</summary>
internal sealed class ComparisonWriter(IAdministrationDb db)
{
    /// <summary>The draft with this id, to be changed by somebody who was looking at this version of it.</summary>
    public async Task<Result<PriceComparison>> OpenAsync(long id, uint version, CancellationToken cancellationToken)
    {
        var comparison = await db.PriceComparisons.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (comparison is null)
        {
            return ComparisonErrorsOf.NotFound;
        }

        // Not "change it again first": while its proposal is finalised or not accepted, nobody can.
        if (comparison.ClosedAs is { } outcome)
        {
            return PriceComparisonErrors.Closed(comparison.Number, outcome);
        }

        if (comparison.Status != PriceComparisonStatus.Draft)
        {
            return PriceComparisonErrors.AlreadyCompleted(comparison.Number);
        }

        if (db.VersionOf(comparison) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(comparison, version);
        return comparison;
    }

    /// <returns>The rows of the items by their keys, and whether anything changed: nothing is written for a save that says what is already there.</returns>
    public (IReadOnlyDictionary<string, PriceComparisonLine> Lines, bool Changed) Write(ComparisonBoard board, ComparisonState state)
    {
        var parts = board.Revision.Change(state.Currency, state.Rates, state.Remarks).ToList();
        var codes = board.Prices.Quotations.ToDictionary(quotation => quotation.SupplierId, quotation => quotation.SupplierCode);
        var lines = new Dictionary<string, PriceComparisonLine>(StringComparer.Ordinal);
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        List<int> added = [], quantities = [], chosen = [], reasons = [];
        foreach (var row in state.Rows)
        {
            var line = row.Saved;
            if (line is null)
            {
                line = PriceComparisonLine.Create(board.Revision, row.Number, row.Key, row.Asked);
                db.PriceComparisonLines.Add(line);
                added.Add(row.Number);
            }

            lines.Add(row.Key, line);
            var before = line.Decided();
            if (!line.Decide(row.Decision))
            {
                continue;
            }

            var now = line.Decided();
            if (before.Quantity != now.Quantity || before.UnitId != now.UnitId)
            {
                quantities.Add(row.Number);
            }

            if (before.Choice != now.Choice || before.ChosenSupplierId != now.ChosenSupplierId)
            {
                chosen.Add(row.Number);
                choices[row.Number.ToString(CultureInfo.InvariantCulture)] = now.Choice switch
                {
                    ComparisonChoice.Supplier => codes.GetValueOrDefault(now.ChosenSupplierId!.Value, string.Empty),
                    ComparisonChoice.NotQuoted => "not quoted",
                    ComparisonChoice.LeftOut => "left out",
                    _ => "the lowest price",
                };
            }

            if (before.Reason != now.Reason)
            {
                reasons.Add(row.Number);
            }
        }

        void Say(string what, List<int> numbers)
        {
            if (numbers.Count > 0)
            {
                parts.Add($"{what} {PriceComparing.Items(numbers)}");
            }
        }

        if (added.Count > 0)
        {
            parts.Add($"the list of items ({PriceComparing.Items(added)} added)");
        }

        Say("the quantity or unit of", quantities);
        Say("the choice for", chosen);
        Say("the reason for", reasons);
        if (parts.Count == 0)
        {
            return (lines, false);
        }

        board.Comparison.RecordSaved(parts, choices);
        return (lines, true);
    }
}

/// <summary>
/// Makes the comparison of an RFQ, in the RFQ's own branch: a draft with every item the RFQ and the suppliers' revisions ask for, in the RFQ's currency, at the day's rates. An RFQ has one, and it needs a price
/// from at least one supplier.
/// </summary>
internal sealed class CreatePriceComparisonHandler(
    IAdministrationDb db,
    OrgContext org,
    QuotationLoader quotations,
    SupplierQuotationMaker maker,
    IExchangeRates exchangeRates,
    DocumentNumberService numbers,
    PriceComparisonDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<CreatePriceComparisonCommand, PriceComparisonDetail>
{
    public async Task<Result<PriceComparisonDetail>> HandleAsync(CreatePriceComparisonCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == command.Input.RfqId, cancellationToken);
        if (rfq is not { IsOpenForEnquiries: true })
        {
            return ComparisonErrorsOf.RfqUnavailable;
        }

        var held = await db.PriceComparisons.AsNoTracking().Where(comparison => comparison.RfqId == rfq.Id).Select(comparison => comparison.Number).FirstOrDefaultAsync(cancellationToken);
        if (held is not null)
        {
            return ComparisonErrorsOf.AlreadyThere(rfq.Number, held);
        }

        var prices = (await quotations.PricesAsync([rfq.Id], cancellationToken)).GetValueOrDefault(rfq.Id, QuotedPrices.None);
        if (prices.Quotations.All(quotation => quotation.Counting is null))
        {
            return ComparisonErrorsOf.NoPrices;
        }

        // Asked before the number is taken: while that is held, nobody else gets one, and the source of the rates can take seconds.
        var todays = await exchangeRates.CurrentAsync(cancellationToken);
        var asked = await maker.LinesOfAsync(rfq.Id, cancellationToken);

        org.WorkInBranchOf(rfq);
        var comparison = PriceComparison.Create(await numbers.NextPriceComparisonNumberAsync(cancellationToken), rfq, FinancialSupport.ChangeBy(me, time));
        db.PriceComparisons.Add(comparison);
        var revision = PriceComparisonRevision.FirstOf(comparison, rfq.Currency);
        revision.Change(revision.Currency, ComparisonRates.Of(revision, revision.Currency, new ComparisonInput(), prices, todays), null);
        db.PriceComparisonRevisions.Add(revision);
        db.PriceComparisonLines.AddRange(PriceComparing.ItemsOf(asked, prices.Quotations).Select((item, position) => PriceComparisonLine.Create(revision, position + 1, item.Key, item.Asked)));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ComparisonErrorsOf.AlreadyThere();
        }

        return await details.OfAsync(comparison, cancellationToken);
    }
}

internal sealed class SavePriceComparisonHandler(IAdministrationDb db, ComparisonLoader loader, ComparisonWriter writer, PriceComparisonDetails details) : IHandler<SavePriceComparisonCommand, PriceComparisonDetail>
{
    public async Task<Result<PriceComparisonDetail>> HandleAsync(SavePriceComparisonCommand command, CancellationToken cancellationToken)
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
/// Completes a draft with what the person has put in: every item is settled, and what every supplier offers is written down as it stands. The person says which figures they were looking at; if a supplier has
/// changed a price since, nothing is completed. That holds to the last moment: the quotations' own versions move with this save, so a price that is changed while it runs makes it start over and see it.
/// </summary>
internal sealed class CompletePriceComparisonHandler(
    IAdministrationDb db,
    ComparisonLoader loader,
    ComparisonWriter writer,
    PriceComparisonDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<CompletePriceComparisonCommand, PriceComparisonDetail>
{
    public Task<Result<PriceComparisonDetail>> HandleAsync(CompletePriceComparisonCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<PriceComparisonDetail>(db, async () =>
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

            // The quotations are read before their prices, never after: what changes in between is then either seen in the prices or refused by the version.
            var comparison = opened.Value;
            var quotations = await db.SupplierQuotations.Where(quotation => quotation.RfqId == comparison.RfqId).ToListAsync(cancellationToken);
            var board = await loader.DraftAsync(comparison, track: true, cancellationToken);
            var state = await loader.WithAsync(board, input, cancellationToken);
            if (state.IsFailure)
            {
                return state.Error;
            }

            var result = board.Compare(state.Value);
            if (result.Stamp != input.Stamp)
            {
                return ComparisonErrorsOf.PricesChanged;
            }

            if (result.Problems.Count > 0)
            {
                return ComparisonErrorsOf.NotReady(result.Problems);
            }

            if (result.ToConfirm.Count > 0 && !input.Acknowledged)
            {
                return ComparisonErrorsOf.NeedsAcknowledgement(result.ToConfirm.Count);
            }

            var (lines, _) = writer.Write(board, state.Value);
            foreach (var item in result.Items)
            {
                var line = lines[item.Line.Key];
                line.Settle(item.Outcome ?? ComparisonOutcome.NotQuoted);
                db.PriceComparisonOffers.AddRange(item.Offers.Select(offer => PriceComparisonOffer.Create(line, offer, offer.SupplierId == item.SelectedSupplierId)));
            }

            foreach (var used in result.Suppliers)
            {
                quotations.Find(quotation => quotation.Id == used.QuotationId)?.RecordCompared();
            }

            board.Revision.Complete(result, FinancialSupport.ChangeBy(me, time));
            var completed = comparison.Complete(
                await db.Rfqs.AsNoTracking().Where(rfq => rfq.Id == comparison.RfqId).Select(rfq => rfq.Number).FirstAsync(cancellationToken),
                result.Suppliers
                    .Select(supplier => (supplier.Code, Items: Numbers(result.Items.Where(item => item.SelectedSupplierId == supplier.SupplierId))))
                    .Where(supplier => supplier.Items is not null)
                    .ToDictionary(supplier => supplier.Code, supplier => supplier.Items!),
                Numbers(result.Items.Where(item => item.Outcome == ComparisonOutcome.NotQuoted)),
                Numbers(result.Items.Where(item => item.Outcome == ComparisonOutcome.LeftOut)));
            if (completed.IsFailure)
            {
                return completed.Error;
            }

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(comparison, cancellationToken);
        });

    /// <summary>"1, 3", or nothing when there are none.</summary>
    private static string? Numbers(IEnumerable<ComparedItem> items)
    {
        var numbers = string.Join(", ", items.Select(item => item.Line.Number.ToString(CultureInfo.InvariantCulture)));
        return numbers.Length == 0 ? null : numbers;
    }
}

/// <summary>
/// Takes a completed comparison back: it is a draft again, with what was decided, and follows the quotations. What was kept of the offers goes. While its cost sheet is waiting for approval or approved it stays as
/// it is: that is what was approved. Submitting a cost sheet moves the comparison's version, so of two people who do the two at the same moment, one starts over and is told.
/// </summary>
internal sealed class ReopenPriceComparisonHandler(IAdministrationDb db, ComparisonLoader loader, PriceComparisonDetails details) : IHandler<ReopenPriceComparisonCommand, PriceComparisonDetail>
{
    public Task<Result<PriceComparisonDetail>> HandleAsync(ReopenPriceComparisonCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<PriceComparisonDetail>(db, async () =>
        {
            var comparison = await db.PriceComparisons.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (comparison is null)
            {
                return ComparisonErrorsOf.NotFound;
            }

            if (comparison.ClosedAs is { } outcome)
            {
                return PriceComparisonErrors.Closed(comparison.Number, outcome);
            }

            if (await db.CostSheetUsingAsync(comparison.Id, handedIn: true, cancellationToken) is { } costSheet)
            {
                return ComparisonErrorsOf.CostedAlready(comparison.Number, costSheet);
            }

            var reopened = comparison.Reopen();
            if (reopened.IsFailure)
            {
                return reopened.Error;
            }

            var revision = (await loader.LatestAsync([comparison], track: true, cancellationToken))[comparison.Id];
            revision.Reopen();
            var lines = await db.PriceComparisonLines.Where(line => line.RevisionId == revision.Id).ToListAsync(cancellationToken);
            lines.ForEach(line => line.Unsettle());
            var lineIds = lines.ConvertAll(line => line.Id);
            db.PriceComparisonOffers.RemoveRange(await db.PriceComparisonOffers.Where(offer => lineIds.Contains(offer.LineId)).ToListAsync(cancellationToken));

            await db.SaveChangesAsync(cancellationToken);
            return await details.OfAsync(comparison, cancellationToken);
        });
}

internal sealed class DeletePriceComparisonHandler(IAdministrationDb db) : IHandler<DeletePriceComparisonCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeletePriceComparisonCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var comparison = await db.PriceComparisonsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (comparison is null)
            {
                return ComparisonErrorsOf.NotFound;
            }

            // Its versions, items and offers stay as they are and come back with it.
            if (!comparison.IsDeleted)
            {
                if (await db.CostSheetUsingAsync(comparison.Id, handedIn: false, cancellationToken) is { } costSheet)
                {
                    return ComparisonErrorsOf.HasCostSheet(comparison.Number, costSheet);
                }

                db.PriceComparisons.Remove(comparison);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestorePriceComparisonHandler(IAdministrationDb db, PriceComparisonDetails details) : IHandler<RestorePriceComparisonCommand, PriceComparisonDetail>
{
    public Task<Result<PriceComparisonDetail>> HandleAsync(RestorePriceComparisonCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<PriceComparisonDetail>(db, async () =>
        {
            var comparison = await db.PriceComparisonsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (comparison is null)
            {
                return ComparisonErrorsOf.NotFound;
            }

            if (comparison.IsDeleted)
            {
                // An RFQ has one comparison: if another was made since, this one stays deleted.
                var other = await db.PriceComparisons.AsNoTracking().Where(candidate => candidate.RfqId == comparison.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                if (other is not null)
                {
                    var rfq = await db.Rfqs.AsNoTracking().Where(candidate => candidate.Id == comparison.RfqId).Select(candidate => candidate.Number).FirstOrDefaultAsync(cancellationToken);
                    return ComparisonErrorsOf.AlreadyThere(rfq ?? "The RFQ", other);
                }

                var restored = comparison.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return ComparisonErrorsOf.AlreadyThere();
                }
            }

            return await details.OfAsync(comparison, cancellationToken);
        });
}
