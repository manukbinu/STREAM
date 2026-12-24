using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What people have put into a version of a proposal: as it is saved, or as somebody is trying it out.</summary>
/// <param name="Words">The wording of single items, whether or not it still holds.</param>
/// <param name="Terms">The terms and conditions, in their order.</param>
internal sealed record ProposalState(ProposalContent Content, IReadOnlyList<ProposalItemWords> Words, IReadOnlyList<ProposalTermText> Terms)
{
    public ProposalOffering Offering() => new(Content.ValidityDays, Content.VatPercent, Words);
}

/// <summary>
/// The latest version of a proposal that has not gone to the customer, with everything it is worked out from, read once: what is saved of it, and what the approved cost sheet and the price comparison say now. The
/// window, the document, a save and the sending all ask it, so that they say the same.
/// </summary>
/// <param name="Sheet">The cost sheet as it was before its prices were read. Whoever sends them moves its version, which refuses the save when the sheet has changed since.</param>
/// <param name="OwnItems">The keys of the items the customer did not ask for in its RFQ, but that came in with a revision to a supplier: their words are the company's own.</param>
internal sealed record ProposalBoard(
    Proposal Proposal,
    ProposalRevision Revision,
    IReadOnlyList<ProposalTerm> Terms,
    CostSheet Sheet,
    ProposalBasis Basis,
    IReadOnlySet<string> OwnItems,
    DateOnly Today)
{
    public ProposalState Saved() => ProposalLoader.SavedOf(Revision, Terms);

    /// <summary>The version with what a person has put in.</summary>
    public Result<ProposalState> With(ProposalInput input)
    {
        var saved = Saved();
        var content = ProposalRevision.Tidy(input.ToContent());
        var terms = input.Terms is null ? saved.Terms : [.. input.Terms.Select(term => new ProposalTermText(OrgText.CleanRequired(term.Title), OrgText.CleanRequired(term.Body).ReplaceLineEndings("\n")))];
        if (input.Words is null)
        {
            return new ProposalState(content, saved.Words, terms);
        }

        var items = Basis.Items.ToDictionary(item => item.Key, StringComparer.Ordinal);
        var held = saved.Words.Select(word => word.Key).ToHashSet(StringComparer.Ordinal);
        var words = new List<ProposalItemWords>();
        foreach (var word in input.Words)
        {
            // The words of an item that has been left out since stay with the proposal: it may come back.
            var item = items.GetValueOrDefault(word.Key ?? string.Empty);
            if (ProposalWire.FieldOf(word.Field) is not { } field || (item is null && !held.Contains(word.Key ?? string.Empty)))
            {
                return ProposalErrorsOf.ItemNotFound;
            }

            // Who puts in what stands there anyway has put in nothing.
            var value = OrgText.Clean(word.Value)?.ReplaceLineEndings("\n");
            if (item is null || value != Proposing.Of(item, field))
            {
                words.Add(new ProposalItemWords(word.Key!, field, value, word.Instead));
            }
        }

        return new ProposalState(content, [.. words.OrderBy(word => word.Key, StringComparer.Ordinal).ThenBy(word => word.Field)], terms);
    }

    public ProposalResult Work(ProposalState state) => Proposing.Work(Basis, state.Offering(), Today);
}

/// <summary>One version as whoever looks at it finds it: what people put in, and what it says and comes to.</summary>
/// <param name="Board">What it is worked out from; null for one that went to the customer, which stays what it was.</param>
internal sealed record ProposalView(ProposalRevision Revision, ProposalState State, ProposalResult Result, ProposalBoard? Board);

internal sealed class ProposalLoader(IAdministrationDb db, ComparisonLoader comparisons, IOrgContext org, TimeProvider time)
{
    public static ProposalState SavedOf(ProposalRevision revision, IEnumerable<ProposalTerm> terms) =>
        new(ProposalRevision.Tidy(revision.Content()), revision.Words(), [.. terms.OrderBy(term => term.Position).Select(term => term.Text())]);

    /// <summary>The latest version with everything it is worked out from. The rows that are going to be changed are read with <paramref name="track"/>.</summary>
    public async Task<ProposalBoard> DraftAsync(Proposal proposal, bool track, CancellationToken cancellationToken)
    {
        var revision = await RevisionAsync(proposal, proposal.LatestRevision, track, cancellationToken) ?? throw new InvalidOperationException($"Proposal {proposal.Id} has no version {proposal.LatestRevision}.");
        return await DraftAsync(proposal, revision, track, cancellationToken);
    }

    public async Task<ProposalBoard> DraftAsync(Proposal proposal, ProposalRevision revision, bool track, CancellationToken cancellationToken)
    {
        var terms = await TermsOfAsync(revision.Id, track, cancellationToken);

        // The cost sheet is read before its prices, never after: what changes in between is then either seen in the prices or refused by its version. A deleted proposal can still be looked at, and so may the
        // cost sheet be deleted.
        var sheet = await db.CostSheetsIncludingDeleted().AsTracking(Tracking(track)).FirstAsync(candidate => candidate.Id == proposal.CostSheetId, cancellationToken);
        var (basis, own) = await BasisAsync(sheet, cancellationToken);
        return new ProposalBoard(proposal, revision, terms, sheet, basis, own, await TodayAsync(cancellationToken));
    }

    /// <summary>One version, whichever it is; null when there is none with this number.</summary>
    public async Task<ProposalView?> ViewAsync(Proposal proposal, int number, CancellationToken cancellationToken)
    {
        var revision = await RevisionAsync(proposal, number, track: false, cancellationToken);
        if (revision is null)
        {
            return null;
        }

        if (revision.WasSent)
        {
            return await SentAsync(revision, cancellationToken);
        }

        var board = await DraftAsync(proposal, revision, track: false, cancellationToken);
        var state = board.Saved();
        return new ProposalView(revision, state, board.Work(state), board);
    }

    /// <summary>A version that went to the customer, as it was sent.</summary>
    public async Task<ProposalView> SentAsync(ProposalRevision revision, CancellationToken cancellationToken)
    {
        var lines = await db.ProposalLines.AsNoTracking().Where(line => line.RevisionId == revision.Id).OrderBy(line => line.Number).ToListAsync(cancellationToken);
        var state = SavedOf(revision, await TermsOfAsync(revision.Id, track: false, cancellationToken));
        var result = new ProposalResult(
            lines.ConvertAll(line => line.Proposed()),
            revision.OfferedCount ?? 0,
            revision.Currency,
            revision.Total,
            revision.VatPercent,
            revision.VatAmount,
            revision.TotalWithVat,
            revision.DocumentDate ?? DateOnly.FromDateTime(revision.CreatedAt.UtcDateTime),
            revision.ValidityDays,
            revision.ValidUntil,
            [],
            [],
            [],
            [],
            string.Empty);
        return new ProposalView(revision, state, result, null);
    }

    public Task<ProposalRevision?> RevisionAsync(Proposal proposal, int number, bool track, CancellationToken cancellationToken) =>
        db.ProposalRevisions.AsTracking(Tracking(track)).FirstOrDefaultAsync(revision => revision.ProposalId == proposal.Id && revision.Number == number, cancellationToken);

    public Task<List<ProposalTerm>> TermsOfAsync(long revisionId, bool track, CancellationToken cancellationToken) =>
        db.ProposalTerms.AsTracking(Tracking(track)).Where(term => term.RevisionId == revisionId).OrderBy(term => term.Position).ToListAsync(cancellationToken);

    /// <summary>Today, where the company works: the day that stands on what is sent now.</summary>
    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        await WorkingContextSupport.TodayAsync(db, org.CompanyId ?? throw new OrgContextNotSetException("A proposal is made in a company."), time, cancellationToken);

    /// <summary>
    /// What the customer can be offered now: the items and the offers from the price comparison, and the prices from the cost sheet, as soon as it is approved. Nothing of who sells an item, or for how much, leaves
    /// this method.
    /// </summary>
    private async Task<(ProposalBasis Basis, IReadOnlySet<string> OwnItems)> BasisAsync(CostSheet sheet, CancellationToken cancellationToken)
    {
        var standing = (await comparisons.StandingAsync([sheet.ComparisonId], cancellationToken))[sheet.ComparisonId];
        var isApproved = sheet.Status == CostSheetStatus.Approved;
        var prices = !isApproved
            ? []
            : await db.CostSheetLines.AsNoTracking()
                .Where(line => line.UnitPrice != null
                    && line.Amount != null
                    && db.CostSheetRevisions.Any(revision => revision.Id == line.RevisionId && revision.CostSheetId == sheet.Id && revision.Number == sheet.LatestRevision))
                .Select(line => new { line.Key, line.UnitPrice, line.Amount })
                .ToDictionaryAsync(line => line.Key, StringComparer.Ordinal, cancellationToken);

        var rows = standing.Rows.Zip(standing.Result.Items, (row, item) => (Row: row, Item: item)).Where(pair => pair.Item.Outcome != ComparisonOutcome.LeftOut).ToList();
        var lineIds = rows.Select(pair => pair.Row.Asked.RfqLineId).OfType<long>().ToList();
        var references = await db.RfqLines.AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.CustomerLineReference, line.CustomerMaterialNumber })
            .ToDictionaryAsync(line => line.Id, cancellationToken);

        var items = rows.ConvertAll(pair =>
        {
            var (row, compared) = pair;
            var asked = row.Asked;
            var offer = compared.Selected;
            var price = prices.GetValueOrDefault(row.Key);
            var reference = asked.RfqLineId is { } lineId ? references.GetValueOrDefault(lineId) : null;
            var (make, partNumber) = Proposing.Offered(asked.ManufacturerName, asked.PartNumber, offer?.OfferedManufacturer, offer?.OfferedPartNumber);
            return new ProposalBasisItem(
                row.Key,
                row.Number,
                reference?.CustomerLineReference,
                reference?.CustomerMaterialNumber,
                asked.Description,
                asked.Specification,
                make,
                partNumber,
                row.Decision.Quantity,
                row.Decision.UnitCode,
                offer?.DeliveryDays,
                isApproved ? price is not null : offer is not null,
                price?.UnitPrice,
                price?.Amount,
                offer?.ValidUntil);
        });
        return (new ProposalBasis(isApproved, standing.Currency, items), rows.Where(pair => pair.Row.Asked.RfqLineId is null).Select(pair => pair.Row.Key).ToHashSet(StringComparer.Ordinal));
    }

    private static QueryTrackingBehavior Tracking(bool track) => track ? QueryTrackingBehavior.TrackAll : QueryTrackingBehavior.NoTracking;
}
