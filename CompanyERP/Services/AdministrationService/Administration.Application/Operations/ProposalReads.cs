using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ListProposalsHandler(IAdministrationDb db) : IHandler<ListProposalsQuery, PagedResult<ProposalSummary>>
{
    private sealed record Row(Proposal Proposal, uint Version);

    public async Task<Result<PagedResult<ProposalSummary>>> HandleAsync(ListProposalsQuery query, CancellationToken cancellationToken)
    {
        var status = ProposalStatusFilters.Of(query.Status);
        var rows = (status == ProposalStatusFilter.Deleted ? db.ProposalsIncludingDeleted() : db.Proposals).AsNoTracking();
        rows = status switch
        {
            ProposalStatusFilter.Draft => rows.Where(row => row.Status == ProposalStatus.Draft),
            ProposalStatusFilter.Sent => rows.Where(row => row.Status == ProposalStatus.Sent),
            ProposalStatusFilter.Finalised => rows.Where(row => row.Status == ProposalStatus.Finalised),
            ProposalStatusFilter.NotAccepted => rows.Where(row => row.Status == ProposalStatus.NotAccepted),
            ProposalStatusFilter.Deleted => rows.Where(row => row.IsDeleted),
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
            // The customers are looked up apart: reading them across the branches lifts a filter for the whole query, which must not reach the proposals.
            var pattern = ListSupport.ContainsPattern(term);
            var customerIds = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
                .Where(customer => EF.Functions.Like(SqlText.Lower(customer.Code), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(customer.Name), pattern, ListSupport.LikeEscape))
                .Select(customer => customer.Id)
                .ToListAsync(cancellationToken);

            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Number), pattern, ListSupport.LikeEscape)
                || (row.CustomerOrderNumber != null && EF.Functions.Like(SqlText.Lower(row.CustomerOrderNumber), pattern, ListSupport.LikeEscape))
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
            "customerrfqnumber" => rows.OrderedBy(row => db.Rfqs.Where(rfq => rfq.Id == row.RfqId).Select(rfq => rfq.CustomerRfqNumber).FirstOrDefault(), descending),
            "status" => rows.OrderedBy(row => row.Status, descending),

            // One that has not been sent, or not been answered, is last, whichever way the days go.
            "sentat" => descending
                ? rows.OrderBy(row => row.SentAt == null).ThenByDescending(row => row.SentAt).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.SentAt == null).ThenBy(row => row.SentAt).ThenBy(row => row.Id),
            "repliedat" => descending
                ? rows.OrderBy(row => row.RepliedAt == null).ThenByDescending(row => row.RepliedAt).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.RepliedAt == null).ThenBy(row => row.RepliedAt).ThenBy(row => row.Id),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.Number, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.Number, descending),

            // The number is the year and a running number to five digits; a longer one (after 99999 in a year) is the later one, so the length comes first.
            _ => descending
                ? rows.OrderByDescending(row => row.Number.Length).ThenByDescending(row => row.Number).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.Number.Length).ThenBy(row => row.Number).ThenBy(row => row.Id),
        };

        var page = await ListSupport.PageAsync(ordered.Select(row => new Row(row, EF.Property<uint>(row, OperationsReads.VersionColumn))), query.Page, cancellationToken);

        // What the rows say beyond their own columns is read apart, for the rows of this page only.
        var proposals = page.Items.Select(item => item.Proposal).ToList();
        var rfqIds = proposals.Select(proposal => proposal.RfqId).Distinct().ToList();
        var rfqs = await db.RfqsIncludingDeleted().AsNoTracking()
            .Where(rfq => rfqIds.Contains(rfq.Id))
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId, rfq.CustomerRfqNumber })
            .ToDictionaryAsync(rfq => rfq.Id, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rfqs.Values.Select(rfq => rfq.CustomerId), cancellationToken);
        var branches = await db.BranchNamesAsync(proposals.Select(proposal => proposal.BranchId), cancellationToken);
        var latest = await LatestAsync(proposals, cancellationToken);
        var approved = await ApprovedTotalsAsync([.. proposals.Where(proposal => !latest[proposal.Id].WasSent).Select(proposal => proposal.CostSheetId)], cancellationToken);

        var items = page.Items
            .Select(item =>
            {
                var proposal = item.Proposal;
                var rfq = rfqs[proposal.RfqId];
                var customer = customers.GetValueOrDefault(rfq.CustomerId);
                var revision = latest[proposal.Id];
                var (total, currency) = revision.WasSent ? (revision.Total, revision.Currency) : approved.GetValueOrDefault(proposal.CostSheetId);
                return new ProposalSummary(
                    proposal.Id,
                    proposal.Number,
                    proposal.LatestRevision,
                    proposal.RfqId,
                    rfq.Number,
                    rfq.Title,
                    rfq.CustomerId,
                    customer?.Code ?? string.Empty,
                    customer?.Name ?? string.Empty,
                    rfq.CustomerRfqNumber,
                    ProposalWire.Of(proposal.Status),
                    ProposalWire.Of(revision.Sending),
                    total,
                    currency,
                    Currencies.DecimalsOf(currency),
                    proposal.SentAt,
                    proposal.RepliedAt,
                    proposal.CreatedAt,
                    proposal.CreatedByName,
                    proposal.BranchId,
                    branches.GetValueOrDefault(proposal.BranchId, string.Empty),
                    proposal.IsDeleted,
                    item.Version);
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }

    private async Task<IReadOnlyDictionary<long, ProposalRevision>> LatestAsync(List<Proposal> proposals, CancellationToken cancellationToken)
    {
        var latest = proposals.ToDictionary(proposal => proposal.Id, proposal => proposal.LatestRevision);
        var ids = latest.Keys.ToList();
        var revisions = await db.ProposalRevisions.AsNoTracking().Where(revision => ids.Contains(revision.ProposalId)).ToListAsync(cancellationToken);
        return revisions.Where(revision => revision.Number == latest[revision.ProposalId]).ToDictionary(revision => revision.ProposalId);
    }

    /// <summary>What these cost sheets came to when they were approved, by their ids. One that is being changed is not in the answer: its total is nobody's to read here.</summary>
    private async Task<IReadOnlyDictionary<long, (decimal? Total, string? Currency)>> ApprovedTotalsAsync(List<long> costSheetIds, CancellationToken cancellationToken)
    {
        var found = await db.CostSheetsIncludingDeleted().AsNoTracking()
            .Where(sheet => costSheetIds.Contains(sheet.Id) && sheet.Status == CostSheetStatus.Approved)
            .Join(
                db.CostSheetRevisions,
                sheet => new { sheet.Id, Number = sheet.LatestRevision },
                revision => new { Id = revision.CostSheetId, revision.Number },
                (sheet, revision) => new { sheet.Id, revision.Total, revision.Currency })
            .ToListAsync(cancellationToken);
        return found.ToDictionary(sheet => sheet.Id, sheet => (sheet.Total, sheet.Currency));
    }
}

internal sealed class GetProposalHandler(IAdministrationDb db, ProposalDetails details) : IHandler<GetProposalQuery, ProposalDetail>
{
    public async Task<Result<ProposalDetail>> HandleAsync(GetProposalQuery query, CancellationToken cancellationToken)
    {
        // With its version in one question: what is shown and the version that guards it are then of the same moment.
        var rows = query.IncludeDeleted ? db.ProposalsIncludingDeleted() : db.Proposals;
        var found = await rows.AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new { Proposal = candidate, Version = EF.Property<uint>(candidate, OperationsReads.VersionColumn) })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? ProposalErrorsOf.NotFound : await details.OfAsync(found.Proposal, found.Version, query.Revision, cancellationToken);
    }
}

/// <summary>What would come of what a person is trying out. It saves nothing, so it can be asked as often as something is typed.</summary>
internal sealed class PreviewProposalHandler(IAdministrationDb db, ProposalLoader loader, ProposalDetails details) : IHandler<PreviewProposalQuery, ProposalFigures>
{
    public async Task<Result<ProposalFigures>> HandleAsync(PreviewProposalQuery query, CancellationToken cancellationToken)
    {
        var proposal = await db.Proposals.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (proposal is null)
        {
            return ProposalErrorsOf.NotFound;
        }

        var board = await loader.DraftAsync(proposal, track: false, cancellationToken);
        if (board.Revision.WasSent)
        {
            return proposal.IsClosed ? ProposalErrors.Closed(proposal.Number, proposal.Status) : ProposalErrors.NotChangeable(proposal.Number);
        }

        var state = board.With(query.Input);
        return state.IsFailure ? state.Error : await details.FiguresAsync(board, state.Value, cancellationToken);
    }
}

/// <summary>Puts one proposal together for whoever looks at it, or has just changed it.</summary>
internal sealed class ProposalDetails(IAdministrationDb db, ProposalLoader loader, ProposalScreening screening, RecordChain chain)
{
    /// <summary>The proposal as it now is, after a change of it that has been saved.</summary>
    public Task<Result<ProposalDetail>> OfAsync(Proposal changed, CancellationToken cancellationToken) => OfAsync(changed, db.VersionOf(changed), null, cancellationToken);

    /// <param name="number">The version to show; the latest when nobody says which.</param>
    public async Task<Result<ProposalDetail>> OfAsync(Proposal proposal, uint version, int? number, CancellationToken cancellationToken)
    {
        if (await loader.ViewAsync(proposal, number ?? proposal.LatestRevision, cancellationToken) is not { } view)
        {
            return ProposalErrorsOf.VersionNotFound;
        }

        var revisions = await db.ProposalRevisions.AsNoTracking().Where(revision => revision.ProposalId == proposal.Id).OrderByDescending(revision => revision.Number).ToListAsync(cancellationToken);
        var latest = revisions[0];
        var numbers = revisions.ToDictionary(revision => revision.Id, revision => revision.Number);
        var mails = await db.ProposalMails.AsNoTracking().Where(mail => mail.ProposalId == proposal.Id).OrderBy(mail => mail.At).ThenBy(mail => mail.Id).ToListAsync(cancellationToken);
        var files = (await db.ProposalFiles.AsNoTracking().Where(file => file.ProposalId == proposal.Id).OrderBy(file => file.Id).ToListAsync(cancellationToken))
            .ConvertAll(file => FileOf(file, file.RevisionId is { } revisionId ? numbers.GetValueOrDefault(revisionId) : null, canRemove: file.Kind == ProposalFileKind.Person && !proposal.IsClosed && !proposal.IsDeleted));
        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstAsync(candidate => candidate.Id == proposal.RfqId, cancellationToken);
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);
        var branches = await db.BranchNamesAsync([proposal.BranchId], cancellationToken);
        var figures = view.Board is { } board ? await FiguresAsync(board, view.State, cancellationToken) : Shown(view.Result, null, []);

        return new ProposalDetail(
            proposal.Id,
            proposal.Number,
            ProposalWire.Of(proposal.Status),
            proposal.LatestRevision,
            rfq.Id,
            rfq.Number,
            rfq.Title,
            rfq.CustomerId,
            customer?.Code ?? string.Empty,
            customer?.Name ?? string.Empty,
            rfq.CustomerRfqNumber,
            VersionOf(proposal, view, figures),
            revisions.ConvertAll(revision => new ProposalVersionSummary(
                revision.Number,
                revision.ChangeNote,
                revision.MadeByName,
                revision.CreatedAt,
                ProposalWire.Of(revision.Sending),
                revision.SentWay,
                revision.SentAt,
                revision.SentByName,
                revision.Total,
                revision.Currency,
                Currencies.DecimalsOf(revision.Currency))),
            mails.ConvertAll(mail => new ProposalMailDetail(
                mail.Id,
                numbers.GetValueOrDefault(mail.RevisionId),
                ProposalWire.Of(mail.Direction),
                mail.At,
                mail.SenderName,
                mail.SenderAddress,
                mail.Subject,
                mail.Text,
                mail.TextIsCut,
                mail.SenderIsUnknown,
                mail.SenderCheckFailed,
                mail.Notes(),
                files.FindAll(file => file.MailId == mail.Id))),
            files,
            proposal.SentAt,
            proposal.RepliedAt,
            proposal.CustomerOrderNumber,
            proposal.CustomerOrderDate,
            proposal.NotAcceptedReason,
            proposal.ReopenReason,
            proposal.DecidedAt,
            proposal.DecidedByName,
            !proposal.IsDeleted && proposal.Status == ProposalStatus.Draft && latest is { Number: > SupplierQuotationRevision.Original, WasSent: false },
            await chain.OfAsync(proposal.RfqId, cancellationToken),
            proposal.CreatedAt,
            proposal.CreatedByName,
            proposal.BranchId,
            branches.GetValueOrDefault(proposal.BranchId, string.Empty),
            proposal.IsDeleted,
            version);
    }

    /// <summary>What a version that has not gone to the customer comes to: as it is saved, or with what a person is trying out.</summary>
    public async Task<ProposalFigures> FiguresAsync(ProposalBoard board, ProposalState state, CancellationToken cancellationToken)
    {
        var result = board.Work(state);
        return Shown(result, board.Basis, await WarningsAsync(board, state, result, cancellationToken));
    }

    /// <summary>Everything somebody has to have read before the version goes to the customer.</summary>
    public async Task<IReadOnlyList<ProposalNote>> WarningsAsync(ProposalBoard board, ProposalState state, ProposalResult result, CancellationToken cancellationToken) =>
        [.. result.Warnings, .. await screening.FindAsync(board.Proposal, state, result, board.OwnItems, mailOnly: false, cancellationToken)];

    public static ProposalFileDetail FileOf(ProposalFile file, int? revision, bool canRemove) =>
        new(file.Id, file.FileName, file.ContentType, file.SizeBytes, ProposalWire.Of(file.Kind), revision, file.MailId, file.CreatedAt, canRemove);

    private static ProposalVersionDetail VersionOf(Proposal proposal, ProposalView view, ProposalFigures figures)
    {
        var (revision, state, _, _) = view;
        var isOpen = !proposal.IsDeleted && !proposal.IsClosed && revision.Number == proposal.LatestRevision;
        return new ProposalVersionDetail(
            revision.Number,
            revision.ChangeNote,
            revision.MadeByName,
            revision.CreatedAt,
            ProposalWire.Of(revision.Sending),
            revision.SentWay,
            revision.SentAt,
            revision.SentByName,
            revision.Attempts,
            revision.LastError,
            isOpen && !revision.WasSent,
            isOpen && revision.MailCanChange,
            isOpen && revision.CanBeSent,
            state.Content.ValidityDays,
            state.Content.VatPercent,
            state.Content.PaymentTerms,
            state.Content.DeliveryTerms,
            state.Content.ContactName,
            state.Content.Recipient,
            state.Content.Cc,
            state.Content.Subject,
            state.Content.Body,
            state.Terms,
            [.. state.Words.Select(word => new ProposalWordsDetail(word.Key, ProposalWire.Of(word.Field), word.Value, word.Instead))],
            figures);
    }

    private static ProposalFigures Shown(ProposalResult result, ProposalBasis? basis, IReadOnlyList<ProposalNote> warnings)
    {
        var offered = basis?.Items.ToDictionary(item => item.Key, StringComparer.Ordinal);
        return new ProposalFigures(
            result.Currency,
            Currencies.DecimalsOf(result.Currency),
            [.. result.Items.Select(item => new ProposalItemDetail(
                item.Key,
                item.Number,
                item.CustomerLineReference,
                item.MaterialNumber,
                item.Description,
                item.Specification,
                item.Manufacturer,
                item.PartNumber,
                item.Quantity,
                item.UnitCode,
                item.DeliveryDays,
                item.IsOffered,
                item.UnitPrice,
                item.Amount,
                offered?.GetValueOrDefault(item.Key) is { } stands ? new ProposalWording(stands.Description, stands.Specification, stands.Manufacturer, stands.PartNumber, stands.DeliveryDays) : null))],
            result.Items.Count,
            result.OfferedCount,
            result.Total,
            result.VatPercent,
            result.VatAmount,
            result.TotalWithVat,
            result.Day,
            result.ValidityDays,
            result.ValidUntil,
            result.Problems,
            warnings,
            result.Notes,
            result.Stamp);
    }
}

/// <summary>
/// The RFQs a proposal can be made for, for the box that searches them: those whose cost sheet is approved and that have no proposal yet, the newest first. The filter of the list searches the others: those that
/// have one. An RFQ that is asked for by its id is answered whatever it is, with the proposal it has.
/// </summary>
internal sealed class ListProposalRfqOptionsHandler(IAdministrationDb db) : IHandler<ListProposalRfqOptionsQuery, IReadOnlyList<ProposalRfqOption>>
{
    public const int MaxTake = 50;

    public async Task<Result<IReadOnlyList<ProposalRfqOption>>> HandleAsync(ListProposalRfqOptionsQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<ProposalRfqOption>();

        if (ids.Count > 0)
        {
            found.AddRange(await OptionsAsync(db.Rfqs.AsNoTracking().Where(rfq => ids.Contains(rfq.Id)), ids.Count, cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var open = query.Proposed
                ? db.Rfqs.AsNoTracking().Where(rfq => db.Proposals.Any(proposal => proposal.RfqId == rfq.Id))
                : db.Rfqs.AsNoTracking().Where(rfq =>
                    db.CostSheets.Any(sheet => sheet.RfqId == rfq.Id && sheet.Status == CostSheetStatus.Approved)
                    && !db.Proposals.Any(proposal => proposal.RfqId == rfq.Id));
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

    private async Task<List<ProposalRfqOption>> OptionsAsync(IQueryable<Rfq> rfqs, int take, CancellationToken cancellationToken)
    {
        var rows = await rfqs
            .OrderByDescending(rfq => rfq.Number.Length).ThenByDescending(rfq => rfq.Number).ThenByDescending(rfq => rfq.Id)
            .Take(take)
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Title, rfq.CustomerId })
            .ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(row => row.Id);
        var proposals = await db.Proposals.AsNoTracking()
            .Where(proposal => ids.Contains(proposal.RfqId))
            .Select(proposal => new { proposal.RfqId, proposal.Id, proposal.Number, proposal.Status })
            .ToDictionaryAsync(proposal => proposal.RfqId, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, rows.Select(row => row.CustomerId), cancellationToken);
        return rows.ConvertAll(row => new ProposalRfqOption(
            row.Id,
            row.Number,
            row.Title,
            customers.GetValueOrDefault(row.CustomerId)?.Code ?? string.Empty,
            customers.GetValueOrDefault(row.CustomerId)?.Name ?? string.Empty,
            proposals.GetValueOrDefault(row.Id)?.Id,
            proposals.GetValueOrDefault(row.Id)?.Number,
            proposals.GetValueOrDefault(row.Id) is { } proposal ? ProposalWire.Of(proposal.Status) : null));
    }
}
