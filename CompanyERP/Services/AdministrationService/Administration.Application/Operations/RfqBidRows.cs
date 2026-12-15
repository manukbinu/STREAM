using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What changed in an RFQ's bid, in words for the log: the tabs it touched and, for each thing that changed, what it was and what it is.</summary>
internal sealed class BidLog
{
    public List<string> Parts { get; } = [];

    public Dictionary<string, object?> Before { get; } = [];

    public Dictionary<string, object?> After { get; } = [];

    public bool Any => Parts.Count > 0;

    public void Add(string part, string key, object? before, object? after)
    {
        if (!Parts.Contains(part))
        {
            Parts.Add(part);
        }

        Before[key] = before;
        After[key] = after;
    }

    public void AddIfChanged(string part, string key, object? before, object? after)
    {
        if (!Equals(before, after))
        {
            Add(part, key, before, after);
        }
    }

    /// <summary>The description of the entry: "Updated the technical details, bidder ICV and bid documents of RFQ 'RFQ-26-00001'".</summary>
    public string Describe(Rfq rfq)
    {
        var parts = Parts.Count == 1 ? Parts[0] : $"{string.Join(", ", Parts.Take(Parts.Count - 1))} and {Parts[^1]}";
        return $"Updated the {parts} of RFQ '{rfq.Number}'";
    }
}

/// <summary>How a document of a bid is told of in the log and in the principal's downloads: by what it is, what kind of file and how large, never by the name it was uploaded with.</summary>
internal static class BidFileWords
{
    public static string KindOf(string contentType) => contentType switch
    {
        "application/pdf" => "PDF",
        DocumentInspector.ArchiveContentType => "ZIP archive",
        _ when contentType.StartsWith("image/", StringComparison.Ordinal) => "picture",
        _ when contentType.Contains("excel", StringComparison.Ordinal) || contentType.Contains("spreadsheetml", StringComparison.Ordinal) => "Excel",
        _ when contentType.Contains("msword", StringComparison.Ordinal) || contentType.Contains("wordprocessingml", StringComparison.Ordinal) => "Word",
        _ when contentType.Contains("powerpoint", StringComparison.Ordinal) || contentType.Contains("presentationml", StringComparison.Ordinal) => "PowerPoint",
        _ => "file",
    };

    public static string SizeOf(long bytes) => bytes switch
    {
        < 1024 => $"{bytes.ToString(CultureInfo.InvariantCulture)} B",
        < 1024 * 1024 => $"{Math.Round(bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture)} kB",
        _ => $"{(bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture)} MB",
    };

    public static string Describe(RfqBidDocument document) =>
        $"{RfqBidDocumentKinds.Number(document.Kind)} {RfqBidDocumentKinds.Label(document.Kind)}: {KindOf(document.ContentType)}, {SizeOf(document.SizeBytes)}";
}

/// <summary>
/// What a save of an RFQ's bid refers to and what it changes (docs/adr/0059). A document may be named only if it is already this RFQ's (and of the same sort: a principal's is never a fixed entry's, and the
/// other way round) or was just uploaded by this person and is nobody's yet; a document type that is new on a principal's document must be one the person is offered. The version a save sends is compared
/// with the part's own row, so that two people's saves of the bid are never mixed, and that no save of the bid moves the RFQ's own version, which the Suppliers tab saves against. What changed is said in the
/// log of the RFQ, by what it is, never by the name of a file.
/// </summary>
internal sealed class RfqBidRows(IAdministrationDb db, ICurrentUser currentUser, BranchReach reach)
{
    private const string TechnicalPart = "technical details";
    private const string IcvPart = "bidder ICV";
    private const string DocumentsPart = "bid documents";
    private const string PrincipalPart = "principal ICV";
    private const string PrincipalDocumentsPart = "principal documents";

    private static readonly RfqBidDocumentKind[] PrincipalKinds = [RfqBidDocumentKind.Principal];

    // ---- The bid: Technical details and Bidder ICV -----------------------------------------------------------------------------

    /// <summary>
    /// Makes the RFQ's bid what the form says: its answers, and its fixed documents when the form names them. Nothing is saved; the caller does that, and says what changed in the log
    /// (<see cref="Rfq.RecordBidChange"/>). A bid that has never been saved and says nothing is not made.
    /// </summary>
    public async Task<Result<BidLog>> SaveBidAsync(Rfq rfq, RfqBidInput input, CancellationToken cancellationToken)
    {
        var bid = await db.RfqBids.FirstOrDefaultAsync(row => row.RfqId == rfq.Id, cancellationToken);
        var version = input.Version!.Value;
        if ((bid is null ? 0u : db.VersionOf(bid)) != version)
        {
            return CommonErrors.StaleRecord;
        }

        if (bid is not null)
        {
            db.ExpectVersion(bid, version);
        }

        var before = bid?.Answers() ?? new RfqBidAnswers();
        var after = AnswersOf(input);
        var log = new BidLog();
        LogAnswers(log, before, after);

        FixedDocuments? documents = null;
        if (input.DocumentIds is { } ids)
        {
            var resolved = await FixedDocumentsAsync(rfq, ids, cancellationToken);
            if (resolved.IsFailure)
            {
                return resolved.Error;
            }

            documents = resolved.Value;
            if (!documents.Same)
            {
                log.Add(
                    DocumentsPart,
                    "documents",
                    documents.Held.OrderBy(document => document.Kind).Select(BidFileWords.Describe).ToList(),
                    documents.Wanted.OrderBy(document => document.Kind).Select(BidFileWords.Describe).ToList());
            }
        }

        // The additional documents of both tabs: any number, each with a document type, the whole list in order.
        TypedDocuments? additional = null;
        if (input.AdditionalDocuments is { } rows)
        {
            var resolved = await TypedDocumentsAsync(rfq, [.. rows.Select(row => (row.Id, row.DocumentTypeId))], RfqBidDocumentKinds.Additional, "additionalDocuments", cancellationToken);
            if (resolved.IsFailure)
            {
                return resolved.Error;
            }

            additional = resolved.Value;
            if (!additional.Same)
            {
                var names = await TypeNamesAsync(additional.Held.Select(document => document.DocumentTypeId).Concat(additional.Wanted.Select(entry => (long?)entry.TypeId)), cancellationToken);
                log.Add(
                    DocumentsPart,
                    "additionalDocuments",
                    additional.Held.Select(document => DescribeTyped(names, document.DocumentTypeId, document)).ToList(),
                    additional.Wanted.Select(entry => DescribeTyped(names, entry.TypeId, entry.Document)).ToList());
            }
        }

        if (!log.Any)
        {
            return log;
        }

        if (bid is null)
        {
            bid = RfqBid.Create(rfq);
            db.RfqBids.Add(bid);
        }

        if (!bid.Says(after))
        {
            bid.Apply(after);
        }

        if (documents is { Same: false })
        {
            foreach (var document in documents.Wanted.Where(document => document.RfqId is null))
            {
                document.Attach(rfq, null, 0);
            }

            foreach (var gone in documents.Held.Where(held => documents.Wanted.All(wanted => wanted.Id != held.Id)))
            {
                db.RfqBidDocuments.Remove(gone);
            }
        }

        if (additional is { Same: false })
        {
            ApplyTyped(rfq, additional);
        }

        // The row changes with every change to the bid, its documents included: its version is the bid's.
        bid.Touch();
        return log;
    }

    private async Task<Result<FixedDocuments>> FixedDocumentsAsync(Rfq rfq, IReadOnlyList<long> ids, CancellationToken cancellationToken)
    {
        var rfqId = rfq.Id;
        var wanted = ids.Distinct().ToList();
        if (wanted.Count != ids.Count)
        {
            return RfqBidErrors.KindRepeated();
        }

        var fixedKinds = RfqBidDocumentKinds.Fixed.ToList();
        var held = await db.RfqBidDocuments
            .Where(document => document.RfqId == rfqId && fixedKinds.Contains(document.Kind))
            .ToListAsync(cancellationToken);

        var user = currentUser.UserId;
        var found = await db.RfqBidDocuments
            .Where(document => wanted.Contains(document.Id)
                && fixedKinds.Contains(document.Kind)
                && (document.RfqId == rfqId || (document.RfqId == null && document.CreatedBy == user)))
            .ToListAsync(cancellationToken);
        if (found.Count != wanted.Count)
        {
            return RfqBidErrors.FileUnavailable("documentIds");
        }

        if (found.GroupBy(document => document.Kind).Any(group => group.Count() > 1))
        {
            return RfqBidErrors.KindRepeated();
        }

        return new FixedDocuments(held, found);
    }

    private static RfqBidAnswers AnswersOf(RfqBidInput input)
    {
        // The validators have judged every word: one that is not known is never here.
        return new RfqBidAnswers(
            BidWords.BiddingAsOf(input.BiddingAs),
            OrgText.Clean(input.SpecialInstructions),
            input.HasTechnicalDeviation,
            input.BidValidityDays,
            BidWords.SupplierTypeOf(input.BidderIcvType),
            input.BidderIcvScore,
            input.IcvCertificateExpiry,
            input.IsLocalManufacturer,
            BidWords.ConfirmationOf(input.Prequalification),
            BidWords.ConfirmationOf(input.LocalSourcing));
    }

    private static void LogAnswers(BidLog log, RfqBidAnswers before, RfqBidAnswers after)
    {
        log.AddIfChanged(TechnicalPart, "biddingAs", BidWords.Word(before.BiddingAs), BidWords.Word(after.BiddingAs));
        log.AddIfChanged(TechnicalPart, "specialInstructions", before.SpecialInstructions, after.SpecialInstructions);
        log.AddIfChanged(TechnicalPart, "hasTechnicalDeviation", before.HasTechnicalDeviation, after.HasTechnicalDeviation);
        log.AddIfChanged(TechnicalPart, "bidValidityDays", before.BidValidityDays, after.BidValidityDays);
        log.AddIfChanged(IcvPart, "bidderIcvType", BidWords.Word(before.BidderIcvType), BidWords.Word(after.BidderIcvType));
        log.AddIfChanged(IcvPart, "bidderIcvScore", before.BidderIcvScore, after.BidderIcvScore);
        log.AddIfChanged(IcvPart, "icvCertificateExpiry", before.IcvCertificateExpiry, after.IcvCertificateExpiry);
        log.AddIfChanged(IcvPart, "isLocalManufacturer", before.IsLocalManufacturer, after.IsLocalManufacturer);
        log.AddIfChanged(IcvPart, "prequalification", BidWords.Word(before.Prequalification), BidWords.Word(after.Prequalification));
        log.AddIfChanged(IcvPart, "localSourcing", BidWords.Word(before.LocalSourcing), BidWords.Word(after.LocalSourcing));
    }

    // ---- The principal's part ---------------------------------------------------------------------------------------------------

    /// <summary>Makes the RFQ's principal part what the form says, as <see cref="SaveBidAsync"/> does for the bid. The caller has judged that the person holds the right to it.</summary>
    public async Task<Result<BidLog>> SavePrincipalAsync(Rfq rfq, RfqPrincipalInput input, CancellationToken cancellationToken)
    {
        var principal = await db.RfqPrincipals.FirstOrDefaultAsync(row => row.RfqId == rfq.Id, cancellationToken);
        var version = input.Version!.Value;
        if ((principal is null ? 0u : db.VersionOf(principal)) != version)
        {
            return CommonErrors.StaleRecord;
        }

        if (principal is not null)
        {
            db.ExpectVersion(principal, version);
        }

        var before = principal?.Answers() ?? new RfqPrincipalAnswers();
        var after = new RfqPrincipalAnswers(BidWords.SupplierTypeOf(input.IcvType), BidWords.StructureOf(input.Structure), input.IcvScore);

        var log = new BidLog();
        log.AddIfChanged(PrincipalPart, "principalIcvType", BidWords.Word(before.IcvType), BidWords.Word(after.IcvType));
        log.AddIfChanged(PrincipalPart, "principalStructure", BidWords.Word(before.Structure), BidWords.Word(after.Structure));
        log.AddIfChanged(PrincipalPart, "principalIcvScore", before.IcvScore, after.IcvScore);

        TypedDocuments? documents = null;
        if (input.Documents is { } entries)
        {
            var resolved = await TypedDocumentsAsync(rfq, [.. entries.Select(entry => (entry.Id, entry.DocumentTypeId))], PrincipalKinds, "documents", cancellationToken);
            if (resolved.IsFailure)
            {
                return resolved.Error;
            }

            documents = resolved.Value;
            if (!documents.Same)
            {
                var names = await TypeNamesAsync(documents.Held.Select(document => document.DocumentTypeId).Concat(documents.Wanted.Select(entry => (long?)entry.TypeId)), cancellationToken);
                log.Add(
                    PrincipalDocumentsPart,
                    "principalDocuments",
                    documents.Held.Select(document => DescribeTyped(names, document.DocumentTypeId, document)).ToList(),
                    documents.Wanted.Select(entry => DescribeTyped(names, entry.TypeId, entry.Document)).ToList());
            }
        }

        if (!log.Any)
        {
            return log;
        }

        if (principal is null)
        {
            principal = RfqPrincipal.Create(rfq);
            db.RfqPrincipals.Add(principal);
        }

        if (!principal.Says(after))
        {
            principal.Apply(after);
        }

        if (documents is { Same: false })
        {
            ApplyTyped(rfq, documents);
        }

        principal.Touch();
        return log;
    }

    /// <summary>Makes the documents wanted the RFQ's, each in its place and of its type, and takes away the ones it had that are not wanted.</summary>
    private void ApplyTyped(Rfq rfq, TypedDocuments documents)
    {
        for (var position = 0; position < documents.Wanted.Count; position++)
        {
            var (document, typeId) = (documents.Wanted[position].Document, documents.Wanted[position].TypeId);
            if (document.RfqId is null)
            {
                document.Attach(rfq, typeId, position);
            }
            else if (!document.Stands(typeId, position))
            {
                document.Place(typeId, position);
            }
        }

        foreach (var gone in documents.Held.Where(held => documents.Wanted.All(wanted => wanted.Document.Id != held.Id)))
        {
            db.RfqBidDocuments.Remove(gone);
        }
    }

    /// <summary>
    /// The documents a save names for a list of documents that have a document type (the principal's, or the additional ones of both tabs): each must be one the RFQ already has or one this person just
    /// uploaded, of one of <paramref name="kinds"/> and no other, and a type that is new on a document must be one the person is offered.
    /// </summary>
    private async Task<Result<TypedDocuments>> TypedDocumentsAsync(
        Rfq rfq,
        IReadOnlyList<(long? Id, long? DocumentTypeId)> entries,
        IReadOnlyList<RfqBidDocumentKind> kinds,
        string field,
        CancellationToken cancellationToken)
    {
        var rfqId = rfq.Id;
        var ids = entries.Select(entry => entry.Id!.Value).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            return RfqBidErrors.FileUnavailable(field);
        }

        var wantedKinds = kinds.ToList();
        var held = await db.RfqBidDocuments
            .Where(document => document.RfqId == rfqId && wantedKinds.Contains(document.Kind))
            .ToListAsync(cancellationToken);
        held = [.. held.OrderBy(document => document.SortOrder).ThenBy(document => document.Id)];

        var user = currentUser.UserId;
        var found = await db.RfqBidDocuments
            .Where(document => ids.Contains(document.Id)
                && wantedKinds.Contains(document.Kind)
                && (document.RfqId == rfqId || (document.RfqId == null && document.CreatedBy == user)))
            .ToDictionaryAsync(document => document.Id, cancellationToken);
        if (found.Count != ids.Count)
        {
            return RfqBidErrors.FileUnavailable(field);
        }

        // A type that is new on a document must be one the person is offered; one it already has may stay, even if it has since been switched off.
        var heldTypes = held.ToDictionary(document => document.Id, document => document.DocumentTypeId);
        var newTypes = entries
            .Where(entry => heldTypes.GetValueOrDefault(entry.Id!.Value) != entry.DocumentTypeId)
            .Select(entry => entry.DocumentTypeId!.Value)
            .Distinct()
            .ToList();
        if (newTypes.Count > 0)
        {
            var offered = await reach.VisibleAsync<DocumentType>(false, cancellationToken);
            if (await offered.CountAsync(type => newTypes.Contains(type.Id) && type.IsActive, cancellationToken) != newTypes.Count)
            {
                return RfqBidErrors.DocumentTypeUnavailable(field);
            }
        }

        var wanted = entries.Select(entry => new TypedEntry(found[entry.Id!.Value], entry.DocumentTypeId!.Value)).ToList();
        return new TypedDocuments(held, wanted);
    }

    private async Task<Dictionary<long, string>> TypeNamesAsync(IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? []
            : await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking()
                .Where(type => wanted.Contains(type.Id))
                .ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);
    }

    /// <summary>
    /// How a document that has a document type is told of in the log: by its type, its kind of file and its size, never by a file name; an additional document is told of by the tab it is on first. A
    /// principal's is told of by its type alone.
    /// </summary>
    private static string DescribeTyped(Dictionary<long, string> names, long? typeId, RfqBidDocument document)
    {
        var line = $"{(typeId is { } id ? names.GetValueOrDefault(id, "?") : "?")}: {BidFileWords.KindOf(document.ContentType)}, {BidFileWords.SizeOf(document.SizeBytes)}";
        return document.Kind == RfqBidDocumentKind.Principal ? line : $"{RfqBidDocumentKinds.TabOf(document.Kind)} - {line}";
    }

    private sealed record FixedDocuments(List<RfqBidDocument> Held, List<RfqBidDocument> Wanted)
    {
        /// <summary>The documents wanted are the ones the bid has.</summary>
        public bool Same => Held.Select(document => document.Id).Order().SequenceEqual(Wanted.Select(document => document.Id).Order());
    }

    private sealed record TypedEntry(RfqBidDocument Document, long TypeId);

    private sealed record TypedDocuments(List<RfqBidDocument> Held, List<TypedEntry> Wanted)
    {
        /// <summary>The documents wanted are the ones the part has, with the same types, in the same order.</summary>
        public bool Same => Held.Select(document => (document.Id, document.DocumentTypeId)).SequenceEqual(Wanted.Select(entry => (entry.Document.Id, (long?)entry.TypeId)));
    }
}
