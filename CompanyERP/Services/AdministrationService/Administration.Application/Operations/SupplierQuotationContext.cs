using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// A supplier's quotation with everything that belongs to it, read once, and the rules that need all of it: which version can still be answered, which can be taken away, and what can be done with the prices
/// of a sheet that came back. The window, the handlers and the reading of the mailbox ask them here, so that what is offered is what is accepted.
/// </summary>
internal sealed record QuotationContext(
    SupplierQuotation Quotation,
    Rfq Rfq,
    RfqSupplierDetail? Supplier,
    List<SupplierQuotationRevision> Revisions,
    List<SupplierQuotationLine> Lines,
    List<SupplierQuotationMail> Mails,
    List<SupplierQuotationFile> Files,
    RfqEnquiry? Enquiry)
{
    /// <summary>
    /// The row version of each revision by its id, which guards its answers. They are read before the items, so an answer that changes in between makes the version too old, and a save with it is refused; the
    /// other way round it would write over what nobody was shown.
    /// </summary>
    public IReadOnlyDictionary<long, uint> RowVersions { get; init; } = new Dictionary<long, uint>();

    public SupplierQuotationRevision Latest => Revisions[^1];

    public SupplierQuotationRevision Original => Revisions[0];

    public SupplierQuotationRevision? Version(int number) => Revisions.Find(revision => revision.Number == number);

    public IReadOnlyList<SupplierQuotationLine> LinesOf(SupplierQuotationRevision revision) => [.. Lines.Where(line => line.RevisionId == revision.Id).OrderBy(line => line.Number)];

    public IReadOnlyList<QuotationLineAsked> AskedOf(SupplierQuotationRevision revision) => [.. LinesOf(revision).Select(line => line.Asked())];

    /// <summary>The first number the supplier's sheet has never used: a number that was left out is not given to another item.</summary>
    public int NextLineNumber => Lines.Count == 0 ? 1 : Lines.Max(line => line.Number) + 1;

    public bool HasPrices(SupplierQuotationRevision revision) => Lines.Exists(line => line.RevisionId == revision.Id && line.UnitPrice is not null);

    /// <summary>Whether the supplier has said anything about this version: a person put it in, or a mail came for it.</summary>
    public bool IsAnswered(SupplierQuotationRevision revision) =>
        revision.AnsweredAt is not null || Mails.Exists(mail => mail.RevisionId == revision.Id && mail.Direction == SupplierMailDirection.Received);

    /// <summary>What the supplier says can be put in for the latest version, and for an earlier one that still has no prices (a late reply). An earlier one that has them is what was once said, and stays.</summary>
    public bool CanAnswer(SupplierQuotationRevision revision) =>
        Quotation is { IsDeleted: false, SupplierId: not null } && (revision.Number == Quotation.LatestRevision || !HasPrices(revision));

    /// <summary>Only the latest revision, and only while nothing hangs on it: it never went out, and nothing came for it or was put in.</summary>
    public bool CanRemove(SupplierQuotationRevision revision) =>
        !Quotation.IsDeleted
        && revision.Number > SupplierQuotationRevision.Original
        && revision.Number == Quotation.LatestRevision
        && !revision.WasSent
        && !IsAnswered(revision)
        && !Files.Exists(file => file.RevisionId == revision.Id && file.Kind != SupplierQuotationFileKind.Sheet);

    /// <summary>The version the prices of a sheet belong to: the one the sheet was made for, or, if this quotation has no such version, the latest. Null for a file that is not such a sheet.</summary>
    public SupplierQuotationRevision? FilledBy(SupplierQuotationFile file) => file.AnswersRevision is not { } number ? null : Version(number) ?? Latest;

    /// <summary>The prices of a file can be put in while its version can be answered, once.</summary>
    public bool CanUsePrices(SupplierQuotationFile file) => FilledBy(file) is { } version && !IsUsed(file) && CanAnswer(version);

    /// <summary>
    /// The supplier sent new prices unasked: the latest version already has prices, and these can be kept as a version of their own instead of taking their place.
    /// </summary>
    public bool CanRecordAsRevision(SupplierQuotationFile file) =>
        FilledBy(file) is { } version && !IsUsed(file) && CanAnswer(version) && version.Number == Quotation.LatestRevision && HasPrices(version) && Quotation.LatestRevision < SupplierQuotationRevision.MaxRevisions;

    /// <summary>Whether the prices of a file have been put into a version already.</summary>
    public bool IsUsed(SupplierQuotationFile file) => Revisions.Exists(revision => revision.PricesFileId == file.Id);

    /// <summary>A sheet that comes by mail fills its version by itself only while nobody has said anything about its items: nothing is written over.</summary>
    public bool FillsByItself(SupplierQuotationRevision revision) => CanAnswer(revision) && !Lines.Exists(line => line.RevisionId == revision.Id && line.Answered().SaysSomething);

    /// <summary>
    /// The latest version the supplier could know of when it wrote, which is what a mail answers that does not say which it means. One that waits to be sent is not known to it, unless it has been answered
    /// already; and one that was sent, or recorded, only after the mail had come is not what that mail is about.
    /// </summary>
    public SupplierQuotationRevision KnownAt(DateTimeOffset at) =>
        Revisions.FindLast(revision => (!revision.IsWaiting || IsAnswered(revision)) && (revision.Resends == 0 && revision.SentAt is { } sent ? sent : revision.CreatedAt) <= at) ?? Original;
}

internal static class QuotationRows
{
    /// <summary>
    /// Deletes a quotation and leaves its rows as they are, which is what becomes of them whenever a quotation is deleted. The ones that were read to be changed are let go of first: a row that is still followed
    /// would be taken for one that has lost its quotation, and that is refused.
    /// </summary>
    public static void RemoveKeepingRows(this IAdministrationDb db, SupplierQuotation quotation)
    {
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            long? owner = entry.Entity switch
            {
                SupplierQuotationRevision revision => revision.QuotationId,
                SupplierQuotationMail mail => mail.QuotationId,
                SupplierQuotationFile file => file.QuotationId,
                _ => null,
            };
            if (owner == quotation.Id && entry.State == EntityState.Unchanged)
            {
                entry.State = EntityState.Detached;
            }
        }

        db.SupplierQuotations.Remove(quotation);
    }
}

/// <summary>What the suppliers quote for one RFQ, as a price comparison reads it (docs/adr/0069).</summary>
/// <param name="Quotations">Every quotation whose supplier is known, with or without prices.</param>
/// <param name="SupplierToChoose">The numbers of the quotations that came by mail and whose supplier nobody has chosen yet.</param>
internal sealed record QuotedPrices(IReadOnlyList<QuotedBy> Quotations, IReadOnlyList<string> SupplierToChoose)
{
    public static readonly QuotedPrices None = new([], []);
}

internal sealed class QuotationLoader(IAdministrationDb db)
{
    /// <summary>The prices for each of these RFQs, read together: a list shows many comparisons at once. An RFQ nobody has quoted for is not in the answer.</summary>
    public async Task<IReadOnlyDictionary<long, QuotedPrices>> PricesAsync(IReadOnlyCollection<long> rfqIds, CancellationToken cancellationToken)
    {
        var wanted = rfqIds.Distinct().ToList();
        var quotations = await db.SupplierQuotations.AsNoTracking()
            .Where(quotation => wanted.Contains(quotation.RfqId))
            .Select(quotation => new { quotation.Id, quotation.RfqId, quotation.SupplierId, quotation.Number, quotation.Status })
            .ToListAsync(cancellationToken);
        if (quotations.Count == 0)
        {
            return new Dictionary<long, QuotedPrices>();
        }

        var ids = quotations.ConvertAll(quotation => quotation.Id);
        var revisions = await db.SupplierQuotationRevisions.AsNoTracking()
            .Where(revision => ids.Contains(revision.QuotationId))
            .OrderBy(revision => revision.Number)
            .Select(revision => new { revision.Id, revision.QuotationId, revision.Number, revision.ValidUntil, revision.DeliveryTerms, revision.Remarks })
            .ToListAsync(cancellationToken);
        var revisionIds = revisions.ConvertAll(revision => revision.Id);
        var lines = (await db.SupplierQuotationLines.AsNoTracking().Where(line => revisionIds.Contains(line.RevisionId)).ToListAsync(cancellationToken))
            .ToLookup(line => line.RevisionId, line => new QuotedItem(line.Asked(), line.Answered()));
        var versions = revisions.ToLookup(
            revision => revision.QuotationId,
            revision => new QuotedVersion(revision.Number, revision.ValidUntil, revision.DeliveryTerms, [.. lines[revision.Id].OrderBy(item => item.Asked.Number)], revision.Remarks));
        var suppliers = await RfqReads.SuppliersAsync(db, quotations.Select(quotation => quotation.SupplierId).OfType<long>(), cancellationToken);

        return quotations.GroupBy(quotation => quotation.RfqId).ToDictionary(
            group => group.Key,
            group => new QuotedPrices(
                [.. group.Where(quotation => quotation.SupplierId is not null).Select(quotation => new QuotedBy(
                    quotation.SupplierId!.Value,
                    suppliers.GetValueOrDefault(quotation.SupplierId.Value)?.Code ?? string.Empty,
                    quotation.Id,
                    quotation.Number,
                    quotation.Status != SupplierQuotationStatus.New,
                    [.. versions[quotation.Id]]))],
                [.. group.Where(quotation => quotation.SupplierId is null).Select(quotation => quotation.Number).Order(StringComparer.Ordinal)]));
    }

    /// <summary>Everything that belongs to a quotation. Rows that are going to be changed are read with <paramref name="track"/>.</summary>
    public async Task<QuotationContext> LoadAsync(SupplierQuotation quotation, bool track, CancellationToken cancellationToken)
    {
        var tracking = track ? QueryTrackingBehavior.TrackAll : QueryTrackingBehavior.NoTracking;
        var id = quotation.Id;
        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().FirstAsync(candidate => candidate.Id == quotation.RfqId, cancellationToken);
        var rows = await db.SupplierQuotationRevisions.AsTracking(tracking)
            .Where(revision => revision.QuotationId == id)
            .OrderBy(revision => revision.Number)
            .Select(revision => new { Revision = revision, Version = EF.Property<uint>(revision, OperationsReads.VersionColumn) })
            .ToListAsync(cancellationToken);
        var revisions = rows.ConvertAll(row => row.Revision);
        var revisionIds = revisions.ConvertAll(revision => revision.Id);
        var lines = await db.SupplierQuotationLines.AsTracking(tracking).Where(line => revisionIds.Contains(line.RevisionId)).OrderBy(line => line.Number).ToListAsync(cancellationToken);
        var mails = await db.SupplierQuotationMails.AsTracking(tracking).Where(mail => mail.QuotationId == id).OrderBy(mail => mail.At).ThenBy(mail => mail.Id).ToListAsync(cancellationToken);
        var files = await db.SupplierQuotationFiles.AsTracking(tracking).Where(file => file.QuotationId == id).OrderBy(file => file.Id).ToListAsync(cancellationToken);

        RfqSupplierDetail? supplier = null;
        RfqEnquiry? enquiry = null;
        if (quotation.SupplierId is { } supplierId)
        {
            supplier = (await RfqReads.SuppliersAsync(db, [supplierId], cancellationToken)).GetValueOrDefault(supplierId);
            enquiry = await db.RfqEnquiries.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.RfqId == rfq.Id && candidate.SupplierId == supplierId, cancellationToken);
        }

        return new QuotationContext(quotation, rfq, supplier, revisions, lines, mails, files, enquiry) { RowVersions = rows.ToDictionary(row => row.Revision.Id, row => row.Version) };
    }
}
