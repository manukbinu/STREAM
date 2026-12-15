using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

// The bid of an RFQ (docs/adr/0059): what the company answers a customer's bid sheet with. Three tabs of the RFQ's window: Technical details and Bidder ICV (the answers of the bid and its fixed
// documents) and Principal documents (the principal's part, which has a right of its own). It is kept apart from the RFQ: it can be changed in every status of a live RFQ, and it has versions of its own.

/// <summary>
/// One of the eight fixed documents of a bid, as the window shows it. The one answered to the upload of a principal's document carries only the neutral name that document is kept under: a principal's
/// document is never shown by the name it was uploaded with (<see cref="RfqPrincipalDocumentDetail"/>).
/// </summary>
/// <param name="Kind">One of <c>technical_bid</c>, <c>catalogue</c>, <c>taziz_document</c>, <c>technical_qualification</c>, <c>commercial_qualification</c>, <c>power_of_attorney</c>, <c>icv_certificate</c>, <c>emiratization_report</c>, <c>principal</c>, <c>technical_additional</c> or <c>icv_additional</c>.</param>
public sealed record RfqBidDocumentDetail(long Id, string Kind, string FileName, string ContentType, long Size);

/// <summary>
/// An additional document of the technical details or of the bidder ICV: one of any number, each of a document type of the company's own. It is shown by the name it was uploaded with, as the fixed
/// documents are, and read back through the same address.
/// </summary>
/// <param name="Kind"><c>technical_additional</c> (on the Technical details tab) or <c>icv_additional</c> (on the Bidder ICV tab).</param>
public sealed record RfqBidAdditionalDocumentDetail(long Id, string Kind, long DocumentTypeId, string DocumentType, string FileName, string ContentType, long Size);

/// <summary>The Technical details and Bidder ICV tabs as they are kept.</summary>
/// <param name="Version">The version of the bid's own row, which a save must send back; 0 until the first save.</param>
/// <param name="IsChangeable">Whether the bid can be changed: it can, in every status, unless the RFQ is deleted.</param>
/// <param name="BiddingAs">3.1: <c>agent</c> or <c>direct</c>.</param>
/// <param name="SpecialInstructions">3.2</param>
/// <param name="HasTechnicalDeviation">3.5</param>
/// <param name="BidValidityDays">3.6: a whole number of days, 1 to 999.</param>
/// <param name="BidderIcvType">3.11.1: <c>service_provider</c> or <c>goods_manufacturer</c>.</param>
/// <param name="BidderIcvScore">3.11.2: a percentage from 0 to 100, with at most two decimals.</param>
/// <param name="IcvCertificateExpiry">3.11.4</param>
/// <param name="IsLocalManufacturer">3.11.6: true when the company bids as a local manufacturer.</param>
/// <param name="Prequalification">3.11.7: <c>yes</c>, <c>partial</c> or <c>no</c>.</param>
/// <param name="LocalSourcing">3.11.8: <c>yes</c>, <c>partial</c> or <c>no</c>.</param>
/// <param name="Documents">The documents attached to the bid, in the order of the customer's sheet: at most one for each of its eight entries.</param>
/// <param name="AdditionalDocuments">The additional documents of both tabs, in the order they were put in (a document's number on its tab is its place among its tab's, plus one).</param>
public sealed record RfqBidDetail(
    uint Version,
    bool IsChangeable,
    string? BiddingAs,
    string? SpecialInstructions,
    bool? HasTechnicalDeviation,
    int? BidValidityDays,
    string? BidderIcvType,
    decimal? BidderIcvScore,
    DateOnly? IcvCertificateExpiry,
    bool? IsLocalManufacturer,
    string? Prequalification,
    string? LocalSourcing,
    IReadOnlyList<RfqBidDocumentDetail> Documents,
    IReadOnlyList<RfqBidAdditionalDocumentDetail> AdditionalDocuments);

/// <summary>
/// What a save of the bid sends: the version the person looked at, the ten answers (the whole part: an answer that is null is no answer, and clears the one there was), the ids of the fixed documents
/// wanted and the additional documents wanted, each with its document type. A list that is left out (null) is left as it is, so a client that does not know it cannot wipe it; an empty one takes them all
/// away. A document is named by its id: one the RFQ already has, or one just uploaded to <c>rfq-bid-files</c>.
/// </summary>
public record RfqBidInput
{
    public uint? Version { get; init; }

    public string? BiddingAs { get; init; }

    public string? SpecialInstructions { get; init; }

    public bool? HasTechnicalDeviation { get; init; }

    public int? BidValidityDays { get; init; }

    public string? BidderIcvType { get; init; }

    public decimal? BidderIcvScore { get; init; }

    public DateOnly? IcvCertificateExpiry { get; init; }

    public bool? IsLocalManufacturer { get; init; }

    public string? Prequalification { get; init; }

    public string? LocalSourcing { get; init; }

    public IReadOnlyList<long>? DocumentIds { get; init; }

    public IReadOnlyList<RfqBidAdditionalDocumentInput>? AdditionalDocuments { get; init; }
}

/// <summary>A row of the additional documents of both tabs: the document (one the RFQ already has, or one just uploaded) and what kind of document it is.</summary>
public sealed record RfqBidAdditionalDocumentInput
{
    public long? Id { get; init; }

    public long? DocumentTypeId { get; init; }
}

/// <summary>One of the principal's documents. It has no file name: what it is shown as is its document type, its kind of file and its size.</summary>
public sealed record RfqPrincipalDocumentDetail(long Id, long DocumentTypeId, string DocumentType, string ContentType, long Size);

/// <summary>The Principal documents tab as it is kept.</summary>
/// <param name="Version">The version of the principal's own row, which a save must send back; 0 until the first save.</param>
/// <param name="IcvType">3.12.4.1: <c>service_provider</c> or <c>goods_manufacturer</c>.</param>
/// <param name="Structure">3.12.4.2: <c>not_applicable</c>, <c>consortium</c> or <c>joint_venture</c>.</param>
/// <param name="IcvScore">3.12.4.3: a percentage from 0 to 100, with at most two decimals.</param>
/// <param name="Documents">In the order they were put in: a document's number is its place plus one.</param>
public sealed record RfqPrincipalDetail(uint Version, string? IcvType, string? Structure, decimal? IcvScore, IReadOnlyList<RfqPrincipalDocumentDetail> Documents);

/// <summary>A row of the principal's documents: the document (one the RFQ already has, or one just uploaded) and what kind of document it is.</summary>
public sealed record RfqPrincipalDocumentInput
{
    public long? Id { get; init; }

    public long? DocumentTypeId { get; init; }
}

/// <summary>What a save of the principal's part sends. The documents are the whole list, in order, and a list that is left out (null) is left as it is.</summary>
public record RfqPrincipalInput
{
    public uint? Version { get; init; }

    public string? IcvType { get; init; }

    public string? Structure { get; init; }

    public decimal? IcvScore { get; init; }

    public IReadOnlyList<RfqPrincipalDocumentInput>? Documents { get; init; }
}

/// <summary>Saves the answers and fixed documents of an RFQ's bid, whatever the RFQ's status (it must not be deleted).</summary>
public sealed record SaveRfqBidCommand : RfqBidInput, IRequest<RfqBidDetail>
{
    public SaveRfqBidCommand(long rfqId, RfqBidInput input)
        : base(input)
    {
        RfqId = rfqId;
    }

    public long RfqId { get; }
}

public sealed record GetRfqPrincipalQuery(long RfqId) : IQuery<RfqPrincipalDetail>;

/// <summary>Saves the principal's part and documents of an RFQ's bid, whatever the RFQ's status.</summary>
public sealed record SaveRfqPrincipalCommand : RfqPrincipalInput, IRequest<RfqPrincipalDetail>
{
    public SaveRfqPrincipalCommand(long rfqId, RfqPrincipalInput input)
        : base(input)
    {
        RfqId = rfqId;
    }

    public long RfqId { get; }
}

/// <summary>Takes a document for a bid before the bid is saved: it belongs to nobody until a save names it, and is thrown away if none does within a day. <paramref name="Kind"/> is one of the words of <see cref="RfqBidDocumentDetail"/>.</summary>
public sealed record UploadRfqBidFileCommand(string? Kind, string? FileName, byte[] Content) : ICommand<RfqBidDocumentDetail>;

/// <summary>One of the eight fixed documents of an RFQ's bid, or one of its additional documents, to be sent to the person as a download.</summary>
public sealed record GetRfqBidDocumentFileQuery(long RfqId, long DocumentId) : IQuery<RecordFileContent>;

/// <summary>One of the principal's documents, to be sent to the person as a download under a name made of the RFQ's number and the document's type.</summary>
public sealed record GetRfqPrincipalDocumentFileQuery(long RfqId, long DocumentId) : IQuery<RecordFileContent>;

internal static class RfqBidErrors
{
    public static Error FileUnavailable(string field) =>
        RfqErrorsOf.OnField("rfq_bid.file_unavailable", field, "One of the files is no longer there. Attach it again.");

    public static Error KindRepeated() =>
        RfqErrorsOf.OnField("rfq_bid.kind_repeated", "documentIds", "Each entry can have only one file.");

    public static Error DocumentTypeUnavailable(string field = "documents") =>
        RfqErrorsOf.OnField("rfq_bid.document_type_unavailable", field, "One of the document types cannot be chosen.");

    public static readonly Error PrincipalNotAllowed =
        Error.Forbidden("auth.permission_denied", "You may not change the principal documents of an RFQ.");

    public static readonly Error NotAllowed =
        Error.Forbidden("auth.permission_denied", "You may not see RFQs.");
}
