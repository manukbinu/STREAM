using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// What a document of a bid is: one of the eight entries of the customer's sheet that ask for a file (one file each), or a document of which there can be any number, each with a document type of the
/// company's own: one of the principal's, or an additional document of the technical details or of the bidder ICV.
/// </summary>
public enum RfqBidDocumentKind
{
    /// <summary>3.3</summary>
    TechnicalBid = 0,

    /// <summary>3.4</summary>
    Catalogue = 1,

    /// <summary>3.7</summary>
    TazizDocument = 2,

    /// <summary>3.8</summary>
    TechnicalQualification = 3,

    /// <summary>3.9</summary>
    CommercialQualification = 4,

    /// <summary>3.10</summary>
    PowerOfAttorney = 5,

    /// <summary>3.11.3</summary>
    IcvCertificate = 6,

    /// <summary>3.11.5</summary>
    EmiratizationReport = 7,

    /// <summary>3.12.1 to 3.12.3 and whatever else the principal sends.</summary>
    Principal = 8,

    /// <summary>Any other document of the technical details, as many as the company likes.</summary>
    TechnicalAdditional = 9,

    /// <summary>Any other document of the bidder ICV, as many as the company likes.</summary>
    IcvAdditional = 10,
}

/// <summary>The words, numbers and names the kinds of document go by.</summary>
public static class RfqBidDocumentKinds
{
    private static readonly (RfqBidDocumentKind Kind, string Word, string Number, string Label)[] All =
    [
        (RfqBidDocumentKind.TechnicalBid, "technical_bid", "3.3", "Technical bid details"),
        (RfqBidDocumentKind.Catalogue, "catalogue", "3.4", "Catalogue, drawing or datasheet"),
        (RfqBidDocumentKind.TazizDocument, "taziz_document", "3.7", "Taziz invested supporting document"),
        (RfqBidDocumentKind.TechnicalQualification, "technical_qualification", "3.8", "Technical qualification statement"),
        (RfqBidDocumentKind.CommercialQualification, "commercial_qualification", "3.9", "Commercial qualification statement"),
        (RfqBidDocumentKind.PowerOfAttorney, "power_of_attorney", "3.10", "Power of attorney"),
        (RfqBidDocumentKind.IcvCertificate, "icv_certificate", "3.11.3", "ICV certificate"),
        (RfqBidDocumentKind.EmiratizationReport, "emiratization_report", "3.11.5", "Emiratization report, from MOHRE"),
        (RfqBidDocumentKind.Principal, "principal", "3.12", "Principal document"),
        (RfqBidDocumentKind.TechnicalAdditional, "technical_additional", string.Empty, "Additional technical document"),
        (RfqBidDocumentKind.IcvAdditional, "icv_additional", string.Empty, "Additional bidder ICV document"),
    ];

    /// <summary>The eight entries of the sheet that ask for a file, in the order of the sheet: one file each, and no document type.</summary>
    public static IReadOnlyList<RfqBidDocumentKind> Fixed { get; } =
    [
        RfqBidDocumentKind.TechnicalBid,
        RfqBidDocumentKind.Catalogue,
        RfqBidDocumentKind.TazizDocument,
        RfqBidDocumentKind.TechnicalQualification,
        RfqBidDocumentKind.CommercialQualification,
        RfqBidDocumentKind.PowerOfAttorney,
        RfqBidDocumentKind.IcvCertificate,
        RfqBidDocumentKind.EmiratizationReport,
    ];

    /// <summary>The additional documents of the technical details and of the bidder ICV: any number, each with a document type, shown by the name they were uploaded with like the fixed ones.</summary>
    public static IReadOnlyList<RfqBidDocumentKind> Additional { get; } = [RfqBidDocumentKind.TechnicalAdditional, RfqBidDocumentKind.IcvAdditional];

    /// <summary>Whether a document of this kind has a document type: the principal's and the additional ones do, the eight fixed ones do not.</summary>
    public static bool HasDocumentType(RfqBidDocumentKind kind) => kind is RfqBidDocumentKind.Principal or RfqBidDocumentKind.TechnicalAdditional or RfqBidDocumentKind.IcvAdditional;

    /// <summary>The tab of the window an additional document is on, as the log tells of it.</summary>
    public static string TabOf(RfqBidDocumentKind kind) => kind == RfqBidDocumentKind.IcvAdditional ? "Bidder ICV" : "Technical details";

    /// <summary>The word the API uses: <c>technical_bid</c>, ..., <c>principal</c>.</summary>
    public static string Word(RfqBidDocumentKind kind) => Row(kind).Word;

    /// <summary>The number of the entry in the customer's sheet (<c>3.3</c>).</summary>
    public static string Number(RfqBidDocumentKind kind) => Row(kind).Number;

    /// <summary>What the entry is called in a sentence and in the log: "Technical bid details".</summary>
    public static string Label(RfqBidDocumentKind kind) => Row(kind).Label;

    /// <summary>Reads one of the words, whatever its case and the spaces around it.</summary>
    public static bool TryParse(string? word, out RfqBidDocumentKind kind)
    {
        var clean = word?.Trim().ToLowerInvariant();
        foreach (var row in All)
        {
            if (row.Word == clean)
            {
                kind = row.Kind;
                return true;
            }
        }

        kind = RfqBidDocumentKind.Principal;
        return false;
    }

    private static (RfqBidDocumentKind Kind, string Word, string Number, string Label) Row(RfqBidDocumentKind kind) => All.First(row => row.Kind == kind);
}

/// <summary>
/// A document of an RFQ's bid, with the file itself (kept in the private files folder under a random name). It is uploaded first, belonging to nobody, and becomes the RFQ's when a save of the bid (or of the
/// principal's part) names it; one that no save names is thrown away after a day. It is read only through its RFQ, by someone who may see the RFQ (a principal's, by someone who holds the right to those).
/// It is never public, and it is never a file of the customer: the customer's files are <see cref="RfqFile"/>s, and the two are never read through one another.
/// <para>
/// A principal's document never keeps the name it was uploaded under: such a name usually names the supplier, and no answer, list, log entry or file name of an RFQ names a supplier. It is called
/// <c>document</c> and its extension, and what it is shown as is its document type, its kind of file and its size. Changes are logged as changes of the RFQ.
/// </para>
/// </summary>
[NotAudited]
public sealed class RfqBidDocument : CompanyEntity
{
    public const int MaxFileName = DocumentFileNames.MaxLength;
    public const int MaxContentType = 100;
    public const int ChecksumLength = 64;
    public const int StorageNameLength = 32;

    private RfqBidDocument()
    {
    }

    /// <summary>The RFQ the document belongs to; null while it has only been uploaded.</summary>
    public long? RfqId { get; private set; }

    /// <summary>What the document is. Given when it is uploaded and never changed: a principal's file cannot become a fixed entry's, and be read there by someone who may not read a principal's.</summary>
    public RfqBidDocumentKind Kind { get; private set; }

    /// <summary>Only for a principal's or an additional document: what kind of document it is (Principal Quotation, Price Breakdown). From the Document Type list of Operations.</summary>
    public long? DocumentTypeId { get; private set; }

    /// <summary>Where it stands among the documents of its sort that have a document type, from 0. A document's number (Sl. no.) is its place plus one.</summary>
    public int SortOrder { get; private set; }

    /// <summary>The name to give it when it is downloaded, already made safe and with the extension its bytes call for. For a principal's document, only <c>document</c> and that extension.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What its bytes show it to be, never what the browser said.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the bytes, in hexadecimal.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public string StorageName { get; private set; } = string.Empty;

    public static RfqBidDocument Create(RfqBidDocumentKind kind, string fileName, string contentType, long sizeBytes, string checksum, string storageName) => new()
    {
        Kind = kind,
        FileName = kind == RfqBidDocumentKind.Principal ? NeutralName(contentType) : DocumentFileNames.WithExtensionOf(fileName, contentType, "document"),
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        StorageName = storageName,
    };

    /// <summary>Makes the document the RFQ's, in its place. A principal's or an additional document needs its document type; a fixed one has none.</summary>
    /// <exception cref="DomainException">A document that needs a document type has none. The handlers judge it first.</exception>
    public void Attach(Rfq rfq, long? documentTypeId, int sortOrder)
    {
        RfqId = rfq.Id;
        Place(documentTypeId, sortOrder);
    }

    /// <summary>Changes its document type (a principal's or an additional document's only) and its place.</summary>
    /// <exception cref="DomainException">A document that needs a document type has none.</exception>
    public void Place(long? documentTypeId, int sortOrder)
    {
        var typed = RfqBidDocumentKinds.HasDocumentType(Kind);
        if (typed && documentTypeId is null)
        {
            throw new DomainException("rfq_bid_document.type_required", "This document needs its document type.");
        }

        DocumentTypeId = typed ? documentTypeId : null;
        SortOrder = sortOrder;
    }

    /// <summary>Whether placing it so would change nothing.</summary>
    public bool Stands(long? documentTypeId, int sortOrder) =>
        DocumentTypeId == (RfqBidDocumentKinds.HasDocumentType(Kind) ? documentTypeId : null) && SortOrder == sortOrder;

    /// <summary>The name a principal's document is kept under: <c>document</c> and the extension of what it is by its bytes, never anything of the name it was uploaded with.</summary>
    public static string NeutralName(string contentType) => $"document{DocumentInspector.ExtensionOf(contentType)}";

    /// <summary>The extension of what the document is (<c>.pdf</c>), or nothing: by its bytes, never by what it was called.</summary>
    public string Extension() => DocumentInspector.ExtensionOf(ContentType);
}
