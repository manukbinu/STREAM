using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ListCostSheetsHandler(IAdministrationDb db, CostSheetLoader loader) : IHandler<ListCostSheetsQuery, PagedResult<CostSheetSummary>>
{
    private sealed record Row(CostSheet Sheet, uint Version);

    public async Task<Result<PagedResult<CostSheetSummary>>> HandleAsync(ListCostSheetsQuery query, CancellationToken cancellationToken)
    {
        var status = CostSheetStatusFilters.Of(query.Status);
        var rows = (status == CostSheetStatusFilter.Deleted ? db.CostSheetsIncludingDeleted() : db.CostSheets).AsNoTracking();
        rows = status switch
        {
            CostSheetStatusFilter.Draft => rows.Where(row => row.Status == CostSheetStatus.Draft),
            CostSheetStatusFilter.Submitted => rows.Where(row => row.Status == CostSheetStatus.Submitted),
            CostSheetStatusFilter.Returned => rows.Where(row => row.Status == CostSheetStatus.Returned),
            CostSheetStatusFilter.Approved => rows.Where(row => row.Status == CostSheetStatus.Approved && row.ClosedAs == null),
            CostSheetStatusFilter.Finalised => rows.Where(row => row.ClosedAs == ProposalOutcome.Finalised),
            CostSheetStatusFilter.NotAccepted => rows.Where(row => row.ClosedAs == ProposalOutcome.NotAccepted),
            CostSheetStatusFilter.Deleted => rows.Where(row => row.IsDeleted),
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
            // The customers are looked up apart: reading them across the branches lifts a filter for the whole query, which must not reach the cost sheets.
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

        // What the rows say beyond their own columns is read apart, for the rows of this page only. One that can be changed says what the comparison says now, the others what was kept.
        var sheets = page.Items.Select(item => item.Sheet).ToList();
        var rfqIds = sheets.Select(sheet => sheet.RfqId).Distinct().ToList();
        var rfqs = await db.RfqsIncludingDeleted().AsNoTracking()
            .Where(rfq => rfqIds.Contains(rfq.Id))
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId })
            .ToDictionaryAsync(rfq => rfq.Id, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rfqs.Values.Select(rfq => rfq.CustomerId), cancellationToken);
        var branches = await db.BranchNamesAsync(sheets.Select(sheet => sheet.BranchId), cancellationToken);
        var drafts = await loader.DraftsAsync(sheets.FindAll(sheet => sheet.IsChangeable), track: false, cancellationToken);
        var kept = await loader.LatestAsync(sheets.FindAll(sheet => !sheet.IsChangeable), track: false, cancellationToken);

        var items = page.Items
            .Select(item =>
            {
                var sheet = item.Sheet;
                var rfq = rfqs[sheet.RfqId];
                var customer = customers.GetValueOrDefault(rfq.CustomerId);
                var revision = kept.GetValueOrDefault(sheet.Id);
                var board = drafts.GetValueOrDefault(sheet.Id);
                var now = board?.Work(board.Saved());
                var currency = revision?.Currency ?? board?.Basis.Currency;
                return new CostSheetSummary(
                    sheet.Id,
                    sheet.Number,
                    sheet.LatestRevision,
                    sheet.RfqId,
                    rfq.Number,
                    rfq.Title,
                    rfq.CustomerId,
                    customer?.Code ?? string.Empty,
                    customer?.Name ?? string.Empty,
                    CostSheetWire.Of(sheet.Status, sheet.ClosedAs),
                    now?.Items.Count ?? revision?.ItemCount ?? 0,
                    now?.OfferedCount ?? revision?.OfferedCount ?? 0,
                    now is null ? revision?.CostTotal : CostSheetDetails.CostOf(now),
                    now is null ? revision?.ChargesTotal : CostSheetDetails.ChargesOf(now),
                    now is null ? revision?.ProfitTotal : CostSheetDetails.ProfitOf(now),
                    now is null ? revision?.Total : CostSheetDetails.TotalOf(now),
                    currency,
                    Currencies.DecimalsOf(currency),
                    sheet.CreatedAt,
                    sheet.CreatedByName,
                    revision?.SubmittedAt,
                    revision?.SubmittedByName,
                    revision?.ApprovedAt,
                    revision?.ApprovedByName,
                    sheet.BranchId,
                    branches.GetValueOrDefault(sheet.BranchId, string.Empty),
                    sheet.IsDeleted,
                    item.Version);
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetCostSheetHandler(IAdministrationDb db, CostSheetDetails details) : IHandler<GetCostSheetQuery, CostSheetDetail>
{
    public async Task<Result<CostSheetDetail>> HandleAsync(GetCostSheetQuery query, CancellationToken cancellationToken)
    {
        // With its version in one question: what is shown and the version that guards it are then of the same moment.
        var rows = query.IncludeDeleted ? db.CostSheetsIncludingDeleted() : db.CostSheets;
        var found = await rows.AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new { Sheet = candidate, Version = EF.Property<uint>(candidate, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? CostSheetErrorsOf.NotFound : await details.OfAsync(found.Sheet, found.Version, query.Revision, cancellationToken);
    }
}

/// <summary>What would come of what a person is trying out. It saves nothing, so it can be asked as often as something is typed.</summary>
internal sealed class PreviewCostSheetHandler(IAdministrationDb db, CostSheetLoader loader, CostSheetDetails details) : IHandler<PreviewCostSheetQuery, CostSheetFigures>
{
    public async Task<Result<CostSheetFigures>> HandleAsync(PreviewCostSheetQuery query, CancellationToken cancellationToken)
    {
        var sheet = await db.CostSheets.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (sheet is null)
        {
            return CostSheetErrorsOf.NotFound;
        }

        if (!sheet.IsChangeable)
        {
            return CostSheetErrors.NotChangeable(sheet.Number, sheet.Status);
        }

        var board = await loader.DraftAsync(sheet, track: false, cancellationToken);
        var state = await loader.WithAsync(board, query.Input, cancellationToken);
        return state.IsFailure ? state.Error : await details.FiguresAsync(board, state.Value, cancellationToken);
    }
}

/// <summary>Puts one cost sheet together for whoever looks at it, or has just changed it.</summary>
internal sealed class CostSheetDetails(IAdministrationDb db, CostSheetLoader loader, RecordChain chain, ICallerSecurity caller)
{
    // A figure that cannot be told yet is left out, never shown as the part of it that is known.

    public static decimal? CostOf(CostingResult result) => result.OfferedCount > 0 ? result.Cost : null;

    public static decimal? ChargesOf(CostingResult result) => result.ChargesAreKnown ? result.ChargesTotal : null;

    public static decimal? ProfitOf(CostingResult result) => result.PricesAreKnown ? result.Profit : null;

    public static decimal? TotalOf(CostingResult result) => result.PricesAreKnown ? result.Total : null;

    /// <summary>The cost sheet as it now is, after a change of it that has been saved.</summary>
    public Task<Result<CostSheetDetail>> OfAsync(CostSheet changed, CancellationToken cancellationToken) => OfAsync(changed, db.VersionOf(changed), null, cancellationToken);

    /// <param name="number">The version to show; the latest when nobody says which.</param>
    public async Task<Result<CostSheetDetail>> OfAsync(CostSheet sheet, uint version, int? number, CancellationToken cancellationToken)
    {
        var revisions = await db.CostSheetRevisions.AsNoTracking().Where(candidate => candidate.CostSheetId == sheet.Id).OrderByDescending(candidate => candidate.Number).ToListAsync(cancellationToken);
        var shown = number ?? sheet.LatestRevision;
        var isEarlier = shown != sheet.LatestRevision;
        if (revisions.Find(candidate => candidate.Number == shown) is not { } revision)
        {
            return CostSheetErrorsOf.VersionNotFound;
        }

        CostSheetFigures figures;
        if (sheet.IsChangeable && !isEarlier)
        {
            var board = await loader.DraftAsync(sheet, track: false, cancellationToken);
            figures = await FiguresAsync(board, board.Saved(), cancellationToken);
        }
        else
        {
            var (result, typeNames) = await loader.KeptAsync(revision, cancellationToken);
            figures = await FiguresAsync(revision, revision.Currency, ComparisonRates.Kept(revision.Rates()), revision.ProfitPercent, result, typeNames, cancellationToken);
        }

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstAsync(candidate => candidate.Id == sheet.RfqId, cancellationToken);
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
        var comparison = await db.PriceComparisonsIncludingDeleted().AsNoTracking().Where(candidate => candidate.Id == sheet.ComparisonId).Select(candidate => candidate.Number).FirstAsync(cancellationToken);
        var branches = await db.BranchNamesAsync([sheet.BranchId], cancellationToken);
        return new CostSheetDetail(
            sheet.Id,
            sheet.Number,
            revision.Number,
            isEarlier ? CostSheetWire.Approved : CostSheetWire.Of(sheet.Status, sheet.ClosedAs),
            sheet.LatestRevision,
            [.. revisions.Select(candidate => new RecordVersion(candidate.Number, candidate.ApprovedAt, candidate.ApprovedByName))],
            sheet.IsChangeable && !isEarlier,
            rfq.Id,
            rfq.Number,
            rfq.Title,
            rfq.CustomerId,
            customer?.Code ?? string.Empty,
            customer?.Name ?? string.Empty,
            rfq.CustomerRfqNumber,
            comparison,
            revision.Remarks,
            figures,
            sheet.ApproverRoleName,
            !sheet.IsDeleted && !isEarlier && sheet.Status == CostSheetStatus.Submitted && sheet.ApproverRoleId is { } role && caller.Snapshot?.HoldsRole(role) == true,
            sheet.ReturnReason,
            sheet.StatusChangedAt,
            sheet.StatusChangedByName,
            revision.SubmittedAt,
            revision.SubmittedByName,
            revision.ApprovedAt,
            revision.ApprovedByName,
            await chain.OfAsync(sheet.RfqId, cancellationToken),
            sheet.CreatedAt,
            sheet.CreatedByName,
            sheet.BranchId,
            branches.GetValueOrDefault(sheet.BranchId, string.Empty),
            sheet.IsDeleted,
            version);
    }

    /// <summary>The figures of a cost sheet that can be changed: as it is saved, or with what a person is trying out.</summary>
    public async Task<CostSheetFigures> FiguresAsync(CostSheetBoard board, CostSheetState state, CancellationToken cancellationToken)
    {
        var typeIds = state.Charges.Concat(state.Items.Values.SelectMany(own => own.Charges)).Select(charge => charge.ChargeTypeId).Distinct().ToList();
        var typeNames = typeIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.ChargeTypesIncludingDeleted().AsNoTracking().Where(type => typeIds.Contains(type.Id)).ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);
        return await FiguresAsync(
            board.Revision,
            board.Basis.Currency,
            ComparisonRates.Shown(board.Foreign(state), board.Basis.Currency, state.Rates, board.Todays),
            state.ProfitPercent,
            board.Work(state),
            typeNames,
            cancellationToken);
    }

    private async Task<CostSheetFigures> FiguresAsync(
        CostSheetRevision revision,
        string? currency,
        IReadOnlyList<ComparisonRateDetail> rates,
        decimal? profitPercent,
        CostingResult result,
        IReadOnlyDictionary<long, string> typeNames,
        CancellationToken cancellationToken)
    {
        var suppliers = await RfqReads.SuppliersAsync(db, result.Items.Select(item => item.Item.SupplierId).OfType<long>(), cancellationToken);
        var lineIds = result.Items.Select(item => item.Item.What.RfqLineId).OfType<long>().ToList();
        var references = await db.RfqLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.CustomerLineReference, line.CustomerMaterialNumber })
            .ToDictionaryAsync(line => line.Id, cancellationToken);
        var before = await UnitPricesBeforeAsync(revision, currency, cancellationToken);

        CostChargeDetail Charge(CostedCharge costed) => new(
            costed.Charge.ChargeTypeId,
            typeNames.GetValueOrDefault(costed.Charge.ChargeTypeId, string.Empty),
            costed.Charge.Description,
            CostSheetWire.Of(costed.Charge.Basis),
            costed.Charge.Value,
            costed.Charge.Currency,
            Currencies.DecimalsOf(costed.Charge.Currency),
            costed.Amount);

        return new CostSheetFigures(
            currency,
            Currencies.DecimalsOf(currency),
            rates,
            profitPercent,
            [.. result.Charges.Select(Charge)],
            [.. result.Items.Select(costed =>
            {
                var (item, own, charges, price) = costed;
                var what = item.What;
                var reference = what.RfqLineId is { } lineId ? references.GetValueOrDefault(lineId) : null;
                var supplier = item.SupplierId is { } supplierId ? suppliers.GetValueOrDefault(supplierId) : null;
                var charged = result.ChargesAreKnown ? price : null;
                var priced = result.PricesAreKnown ? price : null;
                return new CostItemDetail(
                    item.Key,
                    what.Number,
                    reference?.CustomerLineReference,
                    reference?.CustomerMaterialNumber,
                    what.ItemId,
                    what.ItemCode,
                    what.Description,
                    what.Specification,
                    what.ManufacturerName,
                    what.PartNumber,
                    what.RequiredDate,
                    what.Quantity,
                    what.UnitCode,
                    ComparisonWire.Of(item.Outcome),
                    item.SupplierId,
                    supplier?.Code,
                    supplier?.Name,
                    item.UnitCost,
                    item.Cost,
                    item.NotLowest,
                    item.Reason,
                    item.DeliveryDays,
                    own.ProfitPercent,
                    [.. charges.Select(Charge)],
                    charged?.OwnCharges,
                    charged?.SharedCharges,
                    charged?.Charges,
                    priced?.ProfitPercent,
                    priced?.Profit,
                    priced?.UnitPrice,
                    priced?.Amount,
                    before.TryGetValue(item.Key, out var previous) ? previous : null);
            })],
            result.Items.Count,
            result.OfferedCount,
            CostOf(result),
            ChargesOf(result),
            ProfitOf(result),
            TotalOf(result),
            result.Problems,
            result.Notes,
            result.Stamp);
    }

    /// <summary>What the customer was asked for each item in the version before this one, if that was in the same currency.</summary>
    private async Task<IReadOnlyDictionary<string, decimal>> UnitPricesBeforeAsync(CostSheetRevision revision, string? currency, CancellationToken cancellationToken)
    {
        if (revision.Number == SupplierQuotationRevision.Original || currency is null)
        {
            return new Dictionary<string, decimal>();
        }

        var number = revision.Number - 1;
        return await db.CostSheetLines.AsNoTracking()
            .Where(line => line.UnitPrice != null
                && db.CostSheetRevisions.Any(before => before.Id == line.RevisionId && before.CostSheetId == revision.CostSheetId && before.Number == number && before.Currency == currency))
            .ToDictionaryAsync(line => line.Key, line => line.UnitPrice!.Value, StringComparer.Ordinal, cancellationToken);
    }
}

/// <summary>
/// The RFQs a cost sheet can be made for, for the box that searches them: those whose price comparison is completed and that have no cost sheet yet, the newest first. The filter of the list searches the others:
/// those that have one. An RFQ that is asked for by its id is answered whatever it is, with the cost sheet it has.
/// </summary>
internal sealed class ListCostSheetRfqOptionsHandler(IAdministrationDb db) : IHandler<ListCostSheetRfqOptionsQuery, IReadOnlyList<CostSheetRfqOption>>
{
    public const int MaxTake = 50;

    public async Task<Result<IReadOnlyList<CostSheetRfqOption>>> HandleAsync(ListCostSheetRfqOptionsQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<CostSheetRfqOption>();

        if (ids.Count > 0)
        {
            found.AddRange(await OptionsAsync(db.Rfqs.AsNoTracking().Where(rfq => ids.Contains(rfq.Id)), ids.Count, cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var open = query.Costed
                ? db.Rfqs.AsNoTracking().Where(rfq => db.CostSheets.Any(sheet => sheet.RfqId == rfq.Id))
                : db.Rfqs.AsNoTracking().Where(rfq =>
                    db.PriceComparisons.Any(comparison => comparison.RfqId == rfq.Id && comparison.Status == PriceComparisonStatus.Completed)
                    && !db.CostSheets.Any(sheet => sheet.RfqId == rfq.Id));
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

    private async Task<List<CostSheetRfqOption>> OptionsAsync(IQueryable<Rfq> rfqs, int take, CancellationToken cancellationToken)
    {
        var rows = await rfqs
            .OrderByDescending(rfq => rfq.Number.Length).ThenByDescending(rfq => rfq.Number).ThenByDescending(rfq => rfq.Id)
            .Take(take)
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId })
            .ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(row => row.Id);
        var sheets = await db.CostSheets.AsNoTracking().Where(sheet => ids.Contains(sheet.RfqId)).Select(sheet => new { sheet.RfqId, sheet.Id, sheet.Number, sheet.Status, sheet.ClosedAs }).ToDictionaryAsync(sheet => sheet.RfqId, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rows.Select(row => row.CustomerId), cancellationToken);
        return rows.ConvertAll(row => new CostSheetRfqOption(
            row.Id,
            row.Number,
            row.Title,
            customers.GetValueOrDefault(row.CustomerId)?.Code ?? string.Empty,
            customers.GetValueOrDefault(row.CustomerId)?.Name ?? string.Empty,
            sheets.GetValueOrDefault(row.Id)?.Id,
            sheets.GetValueOrDefault(row.Id)?.Number,
            sheets.GetValueOrDefault(row.Id) is { } sheet ? CostSheetWire.Of(sheet.Status, sheet.ClosedAs) : null));
    }
}
