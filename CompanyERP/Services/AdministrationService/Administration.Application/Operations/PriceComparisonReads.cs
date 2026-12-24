using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ListPriceComparisonsHandler(IAdministrationDb db, ComparisonLoader loader) : IHandler<ListPriceComparisonsQuery, PagedResult<PriceComparisonSummary>>
{
    private sealed record Row(PriceComparison Comparison, uint Version);

    public async Task<Result<PagedResult<PriceComparisonSummary>>> HandleAsync(ListPriceComparisonsQuery query, CancellationToken cancellationToken)
    {
        var status = ComparisonStatusFilters.Of(query.Status);
        var rows = (status == ComparisonStatusFilter.Deleted ? db.PriceComparisonsIncludingDeleted() : db.PriceComparisons).AsNoTracking();
        rows = status switch
        {
            ComparisonStatusFilter.Draft => rows.Where(row => row.Status == PriceComparisonStatus.Draft),
            ComparisonStatusFilter.Completed => rows.Where(row => row.Status == PriceComparisonStatus.Completed && row.ClosedAs == null),
            ComparisonStatusFilter.Finalised => rows.Where(row => row.ClosedAs == ProposalOutcome.Finalised),
            ComparisonStatusFilter.NotAccepted => rows.Where(row => row.ClosedAs == ProposalOutcome.NotAccepted),
            ComparisonStatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (query.RfqId is { } rfqId)
        {
            rows = rows.Where(row => row.RfqId == rfqId);
        }

        if (query.CustomerId is { } customerId)
        {
            rows = rows.Where(row => db.Rfqs.Any(rfq => rfq.Id == row.RfqId && rfq.CustomerId == customerId));
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            // The customers are looked up apart: reading them across the branches lifts a filter for the whole query, which must not reach the comparisons.
            var pattern = ListSupport.ContainsPattern(term);
            var customerIds = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
                .Where(customer => EF.Functions.Like(SqlText.Lower(customer.Code), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(customer.Name), pattern, ListSupport.LikeEscape))
                .Select(customer => customer.Id)
                .ToListAsync(cancellationToken);

            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Number), pattern, ListSupport.LikeEscape)
                || db.Rfqs.Any(rfq => rfq.Id == row.RfqId
                    && (EF.Functions.Like(SqlText.Lower(rfq.Number), pattern, ListSupport.LikeEscape)
                        || (rfq.Title != null && EF.Functions.Like(SqlText.Lower(rfq.Title), pattern, ListSupport.LikeEscape))
                        || (rfq.CustomerRfqNumber != null && EF.Functions.Like(SqlText.Lower(rfq.CustomerRfqNumber), pattern, ListSupport.LikeEscape))
                        || customerIds.Contains(rfq.CustomerId))));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "rfq" => rows.OrderedBy(row => db.Rfqs.Where(rfq => rfq.Id == row.RfqId).Select(rfq => rfq.Number).FirstOrDefault(), descending),
            "status" => rows.OrderedBy(row => row.Status, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.Number, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.Number, descending),

            // The number is the year and a running number to five digits; a longer one (after 99999 in a year) is the later one, so the length comes first.
            _ => descending
                ? rows.OrderByDescending(row => row.Number.Length).ThenByDescending(row => row.Number).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.Number.Length).ThenBy(row => row.Number).ThenBy(row => row.Id),
        };

        var page = await ListSupport.PageAsync(ordered.Select(row => new Row(row, EF.Property<uint>(row, OperationsReads.VersionColumn))), query.Page, cancellationToken);

        // What the rows say beyond their own columns is read apart, for the rows of this page only. A draft says what the quotations say now, a completed one what was kept.
        var comparisons = page.Items.Select(item => item.Comparison).ToList();
        var rfqIds = comparisons.Select(comparison => comparison.RfqId).Distinct().ToList();
        var rfqs = await db.RfqsIncludingDeleted().AsNoTracking()
            .Where(rfq => rfqIds.Contains(rfq.Id))
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId })
            .ToDictionaryAsync(rfq => rfq.Id, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rfqs.Values.Select(rfq => rfq.CustomerId), cancellationToken);
        var branches = await db.BranchNamesAsync(comparisons.Select(comparison => comparison.BranchId), cancellationToken);
        var drafts = await loader.DraftsAsync(comparisons.FindAll(comparison => comparison.Status == PriceComparisonStatus.Draft), track: false, cancellationToken);
        var kept = await loader.LatestAsync(comparisons.FindAll(comparison => comparison.Status == PriceComparisonStatus.Completed), track: false, cancellationToken);

        var items = page.Items
            .Select(item =>
            {
                var comparison = item.Comparison;
                var rfq = rfqs[comparison.RfqId];
                var customer = customers.GetValueOrDefault(rfq.CustomerId);
                var revision = kept.GetValueOrDefault(comparison.Id);
                var board = drafts.GetValueOrDefault(comparison.Id);
                var now = board?.Compare(board.Saved());
                var currency = revision?.Currency ?? board?.Revision.Currency;
                return new PriceComparisonSummary(
                    comparison.Id,
                    comparison.Number,
                    comparison.LatestRevision,
                    comparison.RfqId,
                    rfq.Number,
                    rfq.Title,
                    rfq.CustomerId,
                    customer?.Code ?? string.Empty,
                    customer?.Name ?? string.Empty,
                    ComparisonWire.Of(comparison.Status, comparison.ClosedAs),
                    now?.ItemCount ?? revision?.ItemCount ?? 0,
                    now?.OfferedCount ?? revision?.OfferedCount ?? 0,
                    now is null ? revision?.SelectedTotal : now.SelectedTotal,
                    currency,
                    Currencies.DecimalsOf(currency),
                    comparison.CreatedAt,
                    comparison.CreatedByName,
                    revision?.CompletedAt,
                    revision?.CompletedByName,
                    comparison.BranchId,
                    branches.GetValueOrDefault(comparison.BranchId, string.Empty),
                    comparison.IsDeleted,
                    item.Version);
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetPriceComparisonHandler(IAdministrationDb db, PriceComparisonDetails details) : IHandler<GetPriceComparisonQuery, PriceComparisonDetail>
{
    public async Task<Result<PriceComparisonDetail>> HandleAsync(GetPriceComparisonQuery query, CancellationToken cancellationToken)
    {
        // With its version in one question: what is shown and the version that guards it are then of the same moment.
        var rows = query.IncludeDeleted ? db.PriceComparisonsIncludingDeleted() : db.PriceComparisons;
        var found = await rows.AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new { Comparison = candidate, Version = EF.Property<uint>(candidate, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? ComparisonErrorsOf.NotFound : await details.OfAsync(found.Comparison, found.Version, query.Revision, cancellationToken);
    }
}

/// <summary>What would come of what a person is trying out. It saves nothing, so it can be asked as often as something is clicked.</summary>
internal sealed class PreviewPriceComparisonHandler(IAdministrationDb db, ComparisonLoader loader, PriceComparisonDetails details) : IHandler<PreviewPriceComparisonQuery, ComparisonFigures>
{
    public async Task<Result<ComparisonFigures>> HandleAsync(PreviewPriceComparisonQuery query, CancellationToken cancellationToken)
    {
        var comparison = await db.PriceComparisons.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (comparison is null)
        {
            return ComparisonErrorsOf.NotFound;
        }

        if (comparison.Status != PriceComparisonStatus.Draft)
        {
            return PriceComparisonErrors.AlreadyCompleted(comparison.Number);
        }

        var board = await loader.DraftAsync(comparison, track: false, cancellationToken);
        var state = await loader.WithAsync(board, query.Input, cancellationToken);
        return state.IsFailure ? state.Error : await details.FiguresAsync(board, state.Value, cancellationToken);
    }
}

/// <summary>Puts one comparison together for whoever looks at it, or has just changed it.</summary>
internal sealed class PriceComparisonDetails(IAdministrationDb db, ComparisonLoader loader, RecordChain chain)
{
    /// <summary>The comparison as it now is, after a change of it that has been saved.</summary>
    public Task<Result<PriceComparisonDetail>> OfAsync(PriceComparison changed, CancellationToken cancellationToken) => OfAsync(changed, db.VersionOf(changed), null, cancellationToken);

    /// <param name="number">The version to show; the latest when nobody says which.</param>
    public async Task<Result<PriceComparisonDetail>> OfAsync(PriceComparison comparison, uint version, int? number, CancellationToken cancellationToken)
    {
        var revisions = await db.PriceComparisonRevisions.AsNoTracking().Where(candidate => candidate.ComparisonId == comparison.Id).OrderByDescending(candidate => candidate.Number).ToListAsync(cancellationToken);
        var shown = number ?? comparison.LatestRevision;
        var isEarlier = shown != comparison.LatestRevision;
        if (revisions.Find(candidate => candidate.Number == shown) is not { } revision)
        {
            return ComparisonErrorsOf.VersionNotFound;
        }

        ComparisonFigures figures;
        if (isEarlier || comparison.Status == PriceComparisonStatus.Completed)
        {
            var (_, rows, result) = await loader.KeptAsync(revision, cancellationToken);
            figures = await FiguresAsync(revision.Currency, ComparisonRates.Kept(revision.Rates()), rows, result, silent: null, cancellationToken);
        }
        else
        {
            var board = await loader.DraftAsync(comparison, track: false, cancellationToken);
            figures = await FiguresAsync(board, board.Saved(), cancellationToken);
        }

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstAsync(candidate => candidate.Id == comparison.RfqId, cancellationToken);
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
        var branches = await db.BranchNamesAsync([comparison.BranchId], cancellationToken);
        return new PriceComparisonDetail(
            comparison.Id,
            comparison.Number,
            revision.Number,
            isEarlier ? ComparisonWire.Completed : ComparisonWire.Of(comparison.Status, comparison.ClosedAs),
            comparison.LatestRevision,
            [.. revisions.Select(candidate => new RecordVersion(candidate.Number, candidate.CompletedAt, candidate.CompletedByName))],
            rfq.Id,
            rfq.Number,
            rfq.Title,
            rfq.CustomerId,
            customer?.Code ?? string.Empty,
            customer?.Name ?? string.Empty,
            rfq.CustomerRfqNumber,
            revision.Remarks,
            figures,
            comparison.CreatedAt,
            comparison.CreatedByName,
            revision.CompletedAt,
            revision.CompletedByName,
            await chain.OfAsync(comparison.RfqId, cancellationToken),
            comparison.BranchId,
            branches.GetValueOrDefault(comparison.BranchId, string.Empty),
            comparison.IsDeleted,
            version);
    }

    /// <summary>The figures of a draft: as it is saved, or with what a person is trying out.</summary>
    public async Task<ComparisonFigures> FiguresAsync(ComparisonBoard board, ComparisonState state, CancellationToken cancellationToken)
    {
        var rates = ComparisonRates.Shown(ComparisonRates.Foreign(board.Prices, state.Currency), state.Currency, state.Rates, board.Todays);

        // Who was asked and has not answered is only for the eye: it stops nothing.
        var rfqId = board.Comparison.RfqId;
        var priced = board.Prices.Quotations.Where(quotation => quotation.Counting is not null).Select(quotation => quotation.SupplierId).ToHashSet();
        var asked = await db.RfqEnquiries.AsNoTracking().Where(RfqEnquiry.HasLeft).Where(enquiry => enquiry.RfqId == rfqId).Select(enquiry => enquiry.SupplierId).ToListAsync(cancellationToken);
        var quoted = board.Prices.Quotations.ToDictionary(quotation => quotation.SupplierId);
        var silent = asked.Concat(quoted.Keys).Distinct().Where(supplier => !priced.Contains(supplier)).ToDictionary(supplier => supplier, supplier => quoted.GetValueOrDefault(supplier));
        return await FiguresAsync(state.Currency, rates, state.Rows, board.Compare(state), silent, cancellationToken);
    }

    private async Task<ComparisonFigures> FiguresAsync(
        string? currency,
        IReadOnlyList<ComparisonRateDetail> rates,
        IReadOnlyList<ComparisonRow> rows,
        ComparisonResult result,
        Dictionary<long, QuotedBy?>? silent,
        CancellationToken cancellationToken)
    {
        var names = await RfqReads.SuppliersAsync(db, result.Suppliers.Select(supplier => supplier.SupplierId).Concat(silent?.Keys.AsEnumerable() ?? []), cancellationToken);
        var lineIds = rows.Select(row => row.Asked.RfqLineId).OfType<long>().ToList();
        var references = await db.RfqLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.CustomerLineReference, line.CustomerMaterialNumber })
            .ToDictionaryAsync(line => line.Id, cancellationToken);

        return new ComparisonFigures(
            currency,
            Currencies.DecimalsOf(currency),
            rates,
            [.. result.Suppliers.Select(supplier => new ComparisonSupplierDetail(
                supplier.SupplierId,
                names.GetValueOrDefault(supplier.SupplierId)?.Code ?? supplier.Code,
                names.GetValueOrDefault(supplier.SupplierId)?.Name ?? string.Empty,
                supplier.QuotationId,
                supplier.QuotationNumber,
                supplier.Version,
                supplier.ValidUntil,
                supplier.DeliveryTerms,
                supplier.Remarks,
                supplier.ItemsPriced,
                supplier.Total,
                supplier.Notes))],
            [.. (silent ?? [])
                .Select(pair => new ComparisonSilentSupplier(
                    pair.Key,
                    names.GetValueOrDefault(pair.Key)?.Code ?? string.Empty,
                    names.GetValueOrDefault(pair.Key)?.Name ?? string.Empty,
                    pair.Value?.QuotationId,
                    pair.Value?.QuotationNumber))
                .OrderBy(supplier => supplier.Code, StringComparer.OrdinalIgnoreCase)],
            [.. result.Items.Zip(rows, (item, row) =>
            {
                var reference = row.Asked.RfqLineId is { } lineId ? references.GetValueOrDefault(lineId) : null;
                return new ComparisonItemDetail(
                    row.Key,
                    row.Number,
                    reference?.CustomerLineReference,
                    reference?.CustomerMaterialNumber,
                    row.Asked.ItemId,
                    row.Asked.ItemCode,
                    row.Asked.Description,
                    row.Asked.Specification,
                    row.Asked.ManufacturerName,
                    row.Asked.PartNumber,
                    row.Asked.RequiredDate,
                    row.Decision.Quantity,
                    row.Decision.UnitId,
                    row.Decision.UnitCode,
                    ComparisonWire.Of(row.Decision.Choice),
                    row.Decision.ChosenSupplierId,
                    row.Decision.Reason,
                    item.LowestSupplierId,
                    item.SelectedSupplierId,
                    ComparisonWire.Of(item.Outcome),
                    item.NeedsReason,
                    row.Asked.RfqLineId is null,
                    [.. item.Offers.Select(offer => new ComparisonOfferDetail(
                        offer.SupplierId,
                        offer.Version,
                        offer.UnitPrice,
                        offer.Currency,
                        Currencies.DecimalsOf(offer.Currency),
                        offer.Rate,
                        offer.Price,
                        offer.Amount,
                        offer.DeliveryDays,
                        offer.ValidUntil,
                        offer.CountryOfOrigin,
                        offer.OfferedManufacturer,
                        offer.OfferedPartNumber,
                        offer.Remarks,
                        offer.IsLowest,
                        offer.CanBeSelected,
                        offer.Notes))]);
            })],
            result.ItemCount,
            result.OfferedCount,
            result.SelectedTotal,
            result.Problems,
            result.ToConfirm,
            result.Stamp);
    }
}

/// <summary>
/// The RFQs whose prices can be compared, for the box that searches them: approved or sent, with a price from at least one supplier, and without a comparison yet; the newest first. The filter of the list
/// searches the others: those that have one. An RFQ that is asked for by its id is answered whatever it is, with the comparison it has: that is how the RFQ's own window finds it.
/// </summary>
internal sealed class ListComparisonRfqOptionsHandler(IAdministrationDb db) : IHandler<ListComparisonRfqOptionsQuery, IReadOnlyList<ComparisonRfqOption>>
{
    public const int MaxTake = 50;

    public async Task<Result<IReadOnlyList<ComparisonRfqOption>>> HandleAsync(ListComparisonRfqOptionsQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<ComparisonRfqOption>();

        if (ids.Count > 0)
        {
            found.AddRange(await OptionsAsync(db.Rfqs.AsNoTracking().Where(rfq => ids.Contains(rfq.Id)), ids.Count, cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var priced = Priced();
            var open = query.Compared
                ? db.Rfqs.AsNoTracking().Where(rfq => db.PriceComparisons.Any(comparison => comparison.RfqId == rfq.Id))
                : db.Rfqs.AsNoTracking().Where(rfq =>
                    (rfq.Status == RfqStatus.Approved || rfq.Status == RfqStatus.Sent)
                    && priced.Any(quotation => quotation.RfqId == rfq.Id)
                    && !db.PriceComparisons.Any(comparison => comparison.RfqId == rfq.Id));
            if (term is not null)
            {
                var pattern = ListSupport.ContainsPattern(term);
                open = open.Where(rfq =>
                    EF.Functions.Like(SqlText.Lower(rfq.Number), pattern, ListSupport.LikeEscape)
                    || (rfq.Title != null && EF.Functions.Like(SqlText.Lower(rfq.Title), pattern, ListSupport.LikeEscape)));
            }

            var matched = await OptionsAsync(open, take, cancellationToken);
            found.AddRange(matched.Where(option => found.TrueForAll(held => held.Id != option.Id)));
        }

        return found;
    }

    /// <summary>The quotations of a known supplier that have a price in one of their versions.</summary>
    private IQueryable<SupplierQuotation> Priced() => db.SupplierQuotations.Where(quotation =>
        quotation.SupplierId != null
        && db.SupplierQuotationRevisions.Any(revision => revision.QuotationId == quotation.Id && db.SupplierQuotationLines.Any(line => line.RevisionId == revision.Id && line.UnitPrice != null)));

    private async Task<List<ComparisonRfqOption>> OptionsAsync(IQueryable<Rfq> rfqs, int take, CancellationToken cancellationToken)
    {
        var rows = await rfqs
            .OrderByDescending(rfq => rfq.Number.Length).ThenByDescending(rfq => rfq.Number).ThenByDescending(rfq => rfq.Id)
            .Take(take)
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId })
            .ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(row => row.Id);
        var suppliers = await Priced().Where(quotation => ids.Contains(quotation.RfqId)).GroupBy(quotation => quotation.RfqId).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var comparisons = await db.PriceComparisons.AsNoTracking().Where(comparison => ids.Contains(comparison.RfqId)).Select(comparison => new { comparison.RfqId, comparison.Id, comparison.Number, comparison.Status, comparison.ClosedAs }).ToDictionaryAsync(comparison => comparison.RfqId, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rows.Select(row => row.CustomerId), cancellationToken);
        return rows.ConvertAll(row => new ComparisonRfqOption(
            row.Id,
            row.Number,
            row.Title,
            customers.GetValueOrDefault(row.CustomerId)?.Code ?? string.Empty,
            customers.GetValueOrDefault(row.CustomerId)?.Name ?? string.Empty,
            suppliers.GetValueOrDefault(row.Id),
            comparisons.GetValueOrDefault(row.Id)?.Id,
            comparisons.GetValueOrDefault(row.Id)?.Number,
            comparisons.GetValueOrDefault(row.Id) is { } comparison ? ComparisonWire.Of(comparison.Status, comparison.ClosedAs) : null));
    }
}
