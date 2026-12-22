using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What the prices of a version come to, in one place for the list and the window.</summary>
internal static class QuotationTotals
{
    /// <summary>One amount for each currency, by its letters, and last what has a price but no currency. An item without a price adds nothing: how many there are is said beside the total.</summary>
    public static IReadOnlyList<QuotationTotal> Of(IEnumerable<(decimal Quantity, decimal? UnitPrice, string? Currency)> lines)
    {
        var totals = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (quantity, unitPrice, currency) in lines)
        {
            if (unitPrice is not { } price)
            {
                continue;
            }

            var key = currency ?? string.Empty;
            var amount = quantity * price;
            var soFar = totals.GetValueOrDefault(key);

            // The largest price times the largest quantity still fits in a decimal; a sum of many of them might not, and nobody's list may stop working for it.
            totals[key] = soFar > decimal.MaxValue - amount ? decimal.MaxValue : soFar + amount;
        }

        return
        [
            .. totals
                .OrderBy(total => total.Key.Length == 0)
                .ThenBy(total => total.Key, StringComparer.Ordinal)
                .Select(total => new QuotationTotal(total.Key.Length == 0 ? null : total.Key, decimal.Round(total.Value, 4, MidpointRounding.AwayFromZero))),
        ];
    }
}

/// <summary>What the list reads of a quotation itself, before the names and totals that are read apart are added.</summary>
internal sealed record QuotationRow(
    long Id,
    string Number,
    long RfqId,
    long? SupplierId,
    SupplierQuotationStatus Status,
    int LatestRevision,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    long BranchId,
    bool IsDeleted,
    uint Version);

internal sealed class ListSupplierQuotationsHandler(IAdministrationDb db) : IHandler<ListSupplierQuotationsQuery, PagedResult<SupplierQuotationSummary>>
{
    public async Task<Result<PagedResult<SupplierQuotationSummary>>> HandleAsync(ListSupplierQuotationsQuery query, CancellationToken cancellationToken)
    {
        var status = QuotationStatusFilters.Of(query.Status);
        var rows = (status == QuotationStatusFilter.Deleted ? db.SupplierQuotationsIncludingDeleted() : db.SupplierQuotations).AsNoTracking();
        rows = status switch
        {
            QuotationStatusFilter.New => rows.Where(row => row.Status == SupplierQuotationStatus.New),
            QuotationStatusFilter.Checked => rows.Where(row => row.Status == SupplierQuotationStatus.Checked),
            QuotationStatusFilter.RevisionAsked => rows.Where(row => row.Status == SupplierQuotationStatus.RevisionAsked),
            QuotationStatusFilter.SupplierToChoose => rows.Where(row => row.Status == SupplierQuotationStatus.SupplierToChoose),
            QuotationStatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (query.RfqId is { } rfqId)
        {
            rows = rows.Where(row => row.RfqId == rfqId);
        }

        if (query.SupplierId is { } supplierId)
        {
            rows = rows.Where(row => row.SupplierId == supplierId);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            // The suppliers are looked up apart: reading them across the branches lifts a filter for the whole query, which must not reach the quotations.
            var pattern = ListSupport.ContainsPattern(term);
            var supplierIds = await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
                .Where(supplier => EF.Functions.Like(SqlText.Lower(supplier.Code), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(supplier.Name), pattern, ListSupport.LikeEscape))
                .Select(supplier => (long?)supplier.Id)
                .ToListAsync(cancellationToken);

            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Number), pattern, ListSupport.LikeEscape)
                || db.Rfqs.Any(rfq => rfq.Id == row.RfqId && EF.Functions.Like(SqlText.Lower(rfq.Number), pattern, ListSupport.LikeEscape))
                || db.SupplierQuotationRevisions.Any(revision =>
                    revision.QuotationId == row.Id && revision.SupplierReference != null && EF.Functions.Like(SqlText.Lower(revision.SupplierReference), pattern, ListSupport.LikeEscape))
                || (row.SupplierId != null && supplierIds.Contains(row.SupplierId)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "rfq" => rows.OrderedBy(row => db.Rfqs.Where(rfq => rfq.Id == row.RfqId).Select(rfq => rfq.Number).FirstOrDefault(), descending),
            "status" => rows.OrderedBy(row => row.Status, descending),

            // One that nothing has come for yet is last, whichever way the days go.
            "receivedat" => descending
                ? rows.OrderBy(row => row.ReceivedAt == null).ThenByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.ReceivedAt == null).ThenBy(row => row.ReceivedAt).ThenBy(row => row.Id),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.Number, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.Number, descending),

            // The number is the year and a running number to five digits; a longer one (after 99999 in a year) is the later one, so the length comes first.
            _ => descending
                ? rows.OrderByDescending(row => row.Number.Length).ThenByDescending(row => row.Number).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.Number.Length).ThenBy(row => row.Number).ThenBy(row => row.Id),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new QuotationRow(
                row.Id,
                row.Number,
                row.RfqId,
                row.SupplierId,
                row.Status,
                row.LatestRevision,
                row.ReceivedAt,
                row.CreatedAt,
                row.CreatedByName,
                row.BranchId,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);

        // What the rows say beyond their own columns is read apart, for the rows of this page only.
        var rfqIds = page.Items.Select(item => item.RfqId).Distinct().ToList();
        var rfqs = await db.RfqsIncludingDeleted().AsNoTracking().Where(rfq => rfqIds.Contains(rfq.Id)).ToDictionaryAsync(rfq => rfq.Id, rfq => rfq.Number, cancellationToken);
        var suppliers = await RfqReads.SuppliersAsync(db, page.Items.Select(item => item.SupplierId).OfType<long>(), cancellationToken);
        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var lines = await LatestLinesAsync(page.Items, cancellationToken);

        var items = page.Items
            .Select(item =>
            {
                var supplier = item.SupplierId is { } id ? suppliers.GetValueOrDefault(id) : null;
                var own = lines[item.Id].ToList();
                return new SupplierQuotationSummary(
                    item.Id,
                    item.Number,
                    item.RfqId,
                    rfqs.GetValueOrDefault(item.RfqId, string.Empty),
                    item.SupplierId,
                    supplier?.Code,
                    supplier?.Name,
                    QuotationWire.Of(item.Status),
                    item.LatestRevision,
                    item.ReceivedAt,
                    own.Count,
                    own.Count(line => line.UnitPrice is not null),
                    QuotationTotals.Of(own),
                    item.CreatedAt,
                    item.CreatedByName,
                    item.BranchId,
                    branches.GetValueOrDefault(item.BranchId, string.Empty),
                    item.IsDeleted,
                    item.Version);
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }

    /// <summary>What the latest version of each of these asks and what it costs, by quotation.</summary>
    private async Task<ILookup<long, (decimal Quantity, decimal? UnitPrice, string? Currency)>> LatestLinesAsync(IReadOnlyList<QuotationRow> rows, CancellationToken cancellationToken)
    {
        var latest = rows.ToDictionary(row => row.Id, row => row.LatestRevision);
        var ids = latest.Keys.ToList();
        var revisions = (await db.SupplierQuotationRevisions.AsNoTracking()
                .Where(revision => ids.Contains(revision.QuotationId))
                .Select(revision => new { revision.Id, revision.QuotationId, revision.Number })
                .ToListAsync(cancellationToken))
            .Where(revision => revision.Number == latest[revision.QuotationId])
            .ToDictionary(revision => revision.Id, revision => revision.QuotationId);
        var revisionIds = revisions.Keys.ToList();
        var lines = await db.SupplierQuotationLines.AsNoTracking()
            .Where(line => revisionIds.Contains(line.RevisionId))
            .Select(line => new { line.RevisionId, line.Quantity, line.UnitPrice, line.Currency })
            .ToListAsync(cancellationToken);
        return lines.ToLookup(line => revisions[line.RevisionId], line => (line.Quantity, line.UnitPrice, line.Currency));
    }
}

internal sealed class GetSupplierQuotationHandler(IAdministrationDb db, SupplierQuotationDetails details) : IHandler<GetSupplierQuotationQuery, SupplierQuotationDetail>
{
    public async Task<Result<SupplierQuotationDetail>> HandleAsync(GetSupplierQuotationQuery query, CancellationToken cancellationToken)
    {
        // With its version in one question: what is shown and the version that guards it are then of the same moment.
        var rows = query.IncludeDeleted ? db.SupplierQuotationsIncludingDeleted() : db.SupplierQuotations;
        var found = await rows.AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new { Quotation = candidate, Version = EF.Property<uint>(candidate, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? QuotationErrorsOf.NotFound : await details.OfAsync(found.Quotation, found.Version, cancellationToken);
    }
}

/// <summary>Puts one quotation together for whoever looks at it, or has just changed it.</summary>
internal sealed class SupplierQuotationDetails(IAdministrationDb db, QuotationLoader loader, EnquiryPlanner planner, ICallerSecurity caller, TimeProvider time)
{
    /// <summary>The quotation as it now is, after a change of it that has been saved.</summary>
    public Task<SupplierQuotationDetail> OfAsync(SupplierQuotation changed, CancellationToken cancellationToken) => OfAsync(changed, db.VersionOf(changed), cancellationToken);

    public async Task<SupplierQuotationDetail> OfAsync(SupplierQuotation quotation, uint version, CancellationToken cancellationToken)
    {
        var context = await loader.LoadAsync(quotation, track: false, cancellationToken);
        var rfq = context.Rfq;
        var lineIds = context.Lines.Select(line => line.RfqLineId).OfType<long>().Distinct().ToList();
        var certificates = await RfqReads.LineCertificatesAsync(db, lineIds, cancellationToken);
        var branches = await db.BranchNamesAsync([quotation.BranchId], cancellationToken);
        var maySend = caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send);

        // What is still to be sent is looked at as it would go: whether its supplier can be written to, and whether it names the customer.
        var toBeSent = context.Revisions.Exists(revision => revision.CanBeSent) && !quotation.IsDeleted && quotation.SupplierId is not null;
        SupplierFacts? facts = null;
        RevisionScreen? screen = null;
        if (toBeSent)
        {
            facts = (await planner.SuppliersAsync([quotation.SupplierId!.Value], cancellationToken)).GetValueOrDefault(quotation.SupplierId.Value);
            screen = await RevisionScreen.ForAsync(db, planner, rfq, lineIds, cancellationToken);
        }

        var versions = context.Revisions.Select(revision => VersionOf(revision)).ToList();
        var files = context.Files.ToDictionary(file => file.Id, file => FileOf(context, file));
        var numbers = context.Revisions.ToDictionary(revision => revision.Id, revision => revision.Number);

        return new SupplierQuotationDetail(
            quotation.Id,
            quotation.Number,
            rfq.Id,
            rfq.Number,
            rfq.Title,
            RfqErrorsOf.Wire(rfq.Status),
            quotation.SupplierId,
            context.Supplier?.Code,
            context.Supplier?.Name,
            QuotationWire.Of(quotation.Status),
            QuotationWire.Of(quotation.Source),
            quotation.ReceivedAt,
            quotation.CreatedByName,
            quotation.CreatedAt,
            quotation.CheckedAt,
            quotation.CheckedByName,
            quotation.LatestRevision,
            versions,
            [.. context.Mails.Select(mail => new QuotationMailDetail(
                mail.Id,
                numbers.GetValueOrDefault(mail.RevisionId),
                QuotationWire.Of(mail.Direction),
                mail.At,
                mail.SenderName,
                mail.SenderAddress,
                mail.Subject,
                mail.Text,
                mail.TextIsCut,
                mail.SenderIsUnknown,
                mail.SenderCheckFailed,
                mail.Notes(),
                [.. context.Files.Where(file => file.MailId == mail.Id).Select(file => files[file.Id])]))],
            [.. context.Files.Select(file => files[file.Id])],
            quotation.BranchId,
            branches.GetValueOrDefault(quotation.BranchId, string.Empty),
            quotation.IsDeleted,
            maySend,
            version);

        QuotationVersionDetail VersionOf(SupplierQuotationRevision revision)
        {
            var before = context.Version(revision.Number - 1);
            var asked = context.AskedOf(revision);
            var askedBefore = before is null ? [] : context.AskedOf(before);
            var changes = before is null ? new Dictionary<int, QuotationLineChange>() : QuotationChanges.Between(askedBefore, asked);
            var lines = context.LinesOf(revision);
            var isOriginal = revision.Number == SupplierQuotationRevision.Original;
            var enquiry = isOriginal && context.Enquiry is { IsLocked: true } sent ? sent : null;
            var waits = !isOriginal && toBeSent && revision.CanBeSent && revision.Number == quotation.LatestRevision;
            var cannot = waits ? EnquiryPlanner.WhyItCannotBeAsked(facts) : null;

            return new QuotationVersionDetail(
                revision.Number,
                revision.Subject,
                revision.Body,
                revision.ReplyBy,
                revision.Currency,
                revision.DeliveryTerms,
                revision.MadeByName,
                revision.CreatedAt,
                isOriginal ? QuotationWire.OfOriginal(enquiry) : QuotationWire.Of(revision.Sending),
                isOriginal ? enquiry?.SentAt : revision.SentAt,
                isOriginal ? enquiry?.SentByName : revision.SentByName,
                isOriginal ? enquiry?.Attempts ?? 0 : revision.Attempts,
                isOriginal ? enquiry?.LastError : revision.LastError,
                waits && maySend && cannot is null && !RevisionSending.IsOnItsWay(revision, time.GetUtcNow()),
                cannot,
                context.CanRemove(revision),
                context.CanAnswer(revision),
                context.IsAnswered(revision),
                revision.SupplierReference,
                revision.ValidUntil,
                revision.Remarks,
                revision.AnsweredAt,
                revision.AnsweredByName,
                revision.PricesFileId,
                revision.Notes(),
                before is null ? [] : QuotationChanges.Terms(before.Asked(), revision.Asked()),
                before is null ? [] : QuotationChanges.LeftOut(askedBefore, asked),
                waits && screen is not null ? screen.WarningsOf(revision.Asked(), asked) : [],
                [.. lines.Select(line => QuotationLines.DetailOf(
                    line.Asked(),
                    line.Answered(),
                    line.RfqLineId is { } rfqLine ? certificates.GetValueOrDefault(rfqLine, []) : [],
                    changes.GetValueOrDefault(line.Number)?.Words ?? [],
                    QuotationLines.LastPrice(context, line.Number, before: revision.Number)))],
                QuotationTotals.Of(lines.Select(line => (line.Quantity, line.UnitPrice, line.Currency))),
                context.RowVersions.GetValueOrDefault(revision.Id));
        }
    }

    public static QuotationFileDetail FileOf(QuotationContext context, SupplierQuotationFile file) => new(
        file.Id,
        file.FileName,
        file.ContentType,
        file.SizeBytes,
        QuotationWire.Of(file.Kind),
        context.Revisions.Find(revision => revision.Id == file.RevisionId)?.Number,
        file.MailId,
        file.AnswersRevision,
        context.CanUsePrices(file),
        context.FilledBy(file)?.Number,
        context.CanRecordAsRevision(file));
}

internal static class QuotationLines
{
    public static QuotationLineDetail DetailOf(
        QuotationLineAsked asked,
        QuotationLineAnswer answer,
        IReadOnlyList<RfqLineCertificateDetail> certificates,
        IReadOnlyList<string> changes,
        (decimal UnitPrice, string? Currency)? previous) => new(
        asked.Number,
        asked.RfqLineId,
        asked.ItemId,
        asked.ItemCode,
        asked.Description,
        asked.Specification,
        asked.ManufacturerName,
        asked.PartNumber,
        asked.Quantity,
        asked.UnitId,
        asked.UnitCode,
        asked.RequiredDate,
        certificates,
        changes,
        answer.UnitPrice,
        answer.Currency,
        answer.DeliveryDays,
        answer.CountryOfOrigin,
        answer.OfferedManufacturer,
        answer.OfferedPartNumber,
        answer.Remarks,
        previous?.UnitPrice,
        previous?.Currency);

    /// <summary>The last price the supplier gave for an item in the versions before this one.</summary>
    public static (decimal UnitPrice, string? Currency)? LastPrice(QuotationContext context, int lineNumber, int before)
    {
        for (var number = before - 1; number >= SupplierQuotationRevision.Original; number--)
        {
            if (context.Version(number) is { } version && context.Lines.Find(line => line.RevisionId == version.Id && line.Number == lineNumber) is { UnitPrice: { } price } line)
            {
                return (price, line.Currency);
            }
        }

        return null;
    }
}

/// <summary>The RFQs a quotation can be added for, for the box that searches them: approved or sent ones the person may see, the newest first.</summary>
internal sealed class ListQuotationRfqOptionsHandler(IAdministrationDb db) : IHandler<ListQuotationRfqOptionsQuery, IReadOnlyList<QuotationRfqOption>>
{
    public const int MaxTake = 50;

    public async Task<Result<IReadOnlyList<QuotationRfqOption>>> HandleAsync(ListQuotationRfqOptionsQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<QuotationRfqOption>();

        if (ids.Count > 0)
        {
            found.AddRange(await OptionsAsync(db.Rfqs.AsNoTracking().Where(rfq => ids.Contains(rfq.Id)), ids.Count, cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var open = db.Rfqs.AsNoTracking().Where(rfq => rfq.Status == RfqStatus.Approved || rfq.Status == RfqStatus.Sent);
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

    private static async Task<List<QuotationRfqOption>> OptionsAsync(IQueryable<Rfq> rfqs, int take, CancellationToken cancellationToken) =>
        [.. (await rfqs
                .OrderByDescending(rfq => rfq.Number.Length).ThenByDescending(rfq => rfq.Number).ThenByDescending(rfq => rfq.Id)
                .Take(take)
                .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.Status })
                .ToListAsync(cancellationToken))
            .Select(rfq => new QuotationRfqOption(rfq.Id, rfq.Number, rfq.Title, RfqErrorsOf.Wire(rfq.Status)))];
}

/// <summary>
/// The suppliers a quotation can be added for, or given to when it came by mail and could not be told: the ones that were asked for the RFQ first, then every other that is switched on. By ID and name, never
/// an address.
/// </summary>
internal sealed class ListQuotationSupplierOptionsHandler(IAdministrationDb db, BranchReach reach) : IHandler<ListQuotationSupplierOptionsQuery, IReadOnlyList<QuotationSupplierOption>>
{
    public const int MaxTake = 50;

    private sealed record Row(long Id, string Code, string Name);

    public async Task<Result<IReadOnlyList<QuotationSupplierOption>>> HandleAsync(ListQuotationSupplierOptionsQuery query, CancellationToken cancellationToken)
    {
        var visible = (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking();
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);

        // The enquiries belong to the company, not to a branch: they are read only for an RFQ the person may see. And they are read apart from the suppliers, whose query has a filter lifted.
        var asked = new List<long>();
        var held = new Dictionary<long, (long Id, string Number)>();
        if (query.RfqId is { } rfqId && await db.Rfqs.AnyAsync(rfq => rfq.Id == rfqId, cancellationToken))
        {
            asked = await db.RfqEnquiries.AsNoTracking()
                .Where(RfqEnquiry.HasLeft)
                .Where(enquiry => enquiry.RfqId == rfqId)
                .Select(enquiry => enquiry.SupplierId)
                .ToListAsync(cancellationToken);
            held = await db.SupplierQuotations.AsNoTracking()
                .Where(quotation => quotation.RfqId == rfqId && quotation.SupplierId != null)
                .ToDictionaryAsync(quotation => quotation.SupplierId!.Value, quotation => (quotation.Id, quotation.Number), cancellationToken);
        }

        var found = new List<Row>();
        if (ids.Count > 0)
        {
            found.AddRange(await RowsAsync(visible.Where(supplier => ids.Contains(supplier.Id)), ids.Count, cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var active = visible.Where(supplier => supplier.IsActive);
            if (term is not null)
            {
                var pattern = ListSupport.ContainsPattern(term);
                active = active.Where(supplier =>
                    EF.Functions.Like(SqlText.Lower(supplier.Code), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(supplier.Name), pattern, ListSupport.LikeEscape));
            }

            var matched = asked.Count == 0 ? [] : await RowsAsync(active.Where(supplier => asked.Contains(supplier.Id)), take, cancellationToken);
            if (matched.Count < take)
            {
                matched.AddRange(await RowsAsync(active.Where(supplier => !asked.Contains(supplier.Id)), take - matched.Count, cancellationToken));
            }

            found.AddRange(matched.Where(option => found.TrueForAll(row => row.Id != option.Id)));
        }

        return Result.Success<IReadOnlyList<QuotationSupplierOption>>(
        [
            .. found.Select(row => new QuotationSupplierOption(
                row.Id,
                row.Code,
                row.Name,
                asked.Contains(row.Id),
                held.TryGetValue(row.Id, out var one) ? one.Id : null,
                held.TryGetValue(row.Id, out var same) ? same.Number : null)),
        ]);
    }

    private static Task<List<Row>> RowsAsync(IQueryable<Supplier> suppliers, int take, CancellationToken cancellationToken) =>
        suppliers.OrderBy(supplier => supplier.NormalizedCode).ThenBy(supplier => supplier.Id).Take(take).Select(supplier => new Row(supplier.Id, supplier.Code, supplier.Name)).ToListAsync(cancellationToken);
}

/// <summary>What the form for a new quotation starts from, once its RFQ and supplier are chosen.</summary>
internal sealed class GetSupplierQuotationDraftHandler(IAdministrationDb db, BranchReach reach, SupplierQuotationMaker maker) : IHandler<GetSupplierQuotationDraftQuery, SupplierQuotationDraft>
{
    public async Task<Result<SupplierQuotationDraft>> HandleAsync(GetSupplierQuotationDraftQuery query, CancellationToken cancellationToken)
    {
        var rfq = await db.Rfqs.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.RfqId, cancellationToken);
        if (rfq is not { IsOpenForEnquiries: true })
        {
            return QuotationErrorsOf.RfqUnavailable;
        }

        var supplier = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == query.SupplierId && candidate.IsActive)
            .Select(candidate => new { candidate.Id, candidate.Code, candidate.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (supplier is null)
        {
            return QuotationErrorsOf.SupplierUnavailable;
        }

        var existing = await db.SupplierQuotations.AsNoTracking()
            .Where(quotation => quotation.RfqId == rfq.Id && quotation.SupplierId == supplier.Id)
            .Select(quotation => new { quotation.Id, quotation.Number })
            .FirstOrDefaultAsync(cancellationToken);
        var original = await maker.OriginalAsync(rfq, supplier.Id, cancellationToken);
        var certificates = await RfqReads.LineCertificatesAsync(db, [.. original.Lines.Select(line => line.RfqLineId).OfType<long>()], cancellationToken);

        return new SupplierQuotationDraft(
            rfq.Id,
            rfq.Number,
            supplier.Id,
            supplier.Code,
            supplier.Name,
            original.Enquiry is not null,
            original.Asked.Currency,
            original.Asked.ReplyBy,
            original.Asked.DeliveryTerms,
            [.. original.Lines.Select(line => QuotationLines.DetailOf(line, QuotationLineAnswer.None, certificates.GetValueOrDefault(line.RfqLineId ?? 0, []), [], null))],
            existing?.Id,
            existing?.Number);
    }
}
