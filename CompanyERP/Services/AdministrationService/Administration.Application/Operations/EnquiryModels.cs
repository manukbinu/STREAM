using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One of the RFQ's lines, as it is offered to one supplier.</summary>
/// <param name="Included">Whether this supplier is asked about the line. A line the supplier supplies is asked by default; a person can leave it out.</param>
/// <param name="Basis">How the supplier came to be offered for the line: <c>item</c>, <c>manufacturer</c>, <c>sub_group</c> or <c>main_group</c>; null if it is only there because it was saved.</param>
/// <param name="CertificateCodes">The codes of the certificates the line asks for, which the sheet names (docs/adr/0065).</param>
public sealed record EnquiryLinePlan(long RfqLineId, int LineNumber, string? ItemCode, string Description, decimal Quantity, string? UnitCode, bool Included, string? Basis, IReadOnlyList<string> CertificateCodes);

/// <summary>
/// A remark about what would be sent. <see cref="Code"/> is one of <c>customer_named</c> (the customer is named in the words that go to the supplier). <see cref="Where"/> says which words:
/// the subject, the message, or a line.
/// </summary>
public sealed record EnquiryWarning(string Code, string Where, string Message)
{
    /// <summary>The delivery terms, as a warning calls them: the one text of what a supplier is sent whose name is more than one thing.</summary>
    internal const string DeliveryTerms = "The delivery terms";

    internal static EnquiryWarning CustomerNamed(string where) => new("customer_named", where, $"{where} {(where == DeliveryTerms ? "name" : "names")} the customer.");
}

/// <summary>
/// One supplier's part of the plan. <see cref="Status"/> is <c>not_planned</c> (offered, not yet saved), <c>not_sent</c>, <c>sending</c>, <c>sent</c> or <c>failed</c>. Whether it can be sent is a
/// yes or no with the reason; the supplier is shown by its ID and name, and its address is never part of the answer.
/// </summary>
/// <param name="HasOwnText">Whether its words are not the ones every supplier is told; of one that was sent, whether the words it went with are not those.</param>
/// <param name="Quotation">What this supplier has quoted for the RFQ, for whoever may read supplier quotations; null when it has nothing, or for anybody else.</param>
public sealed record EnquirySupplierPlan(
    long SupplierId,
    string SupplierCode,
    string SupplierName,
    long? EnquiryId,
    string Status,
    bool CanBeSent,
    string? CannotBeSentBecause,
    DateTimeOffset? SentAt,
    string? SentByName,
    int Attempts,
    string? LastError,
    string Subject,
    string Body,
    bool HasOwnText,
    bool HasSheet,
    IReadOnlyList<EnquiryLinePlan> Lines,
    IReadOnlyList<EnquiryWarning> Warnings,
    EnquiryQuotation? Quotation);

/// <summary>The quotation a supplier has for the RFQ: its number, its latest version (0 for the original) and where it stands, in the words of the Supplier Quotation list.</summary>
public sealed record EnquiryQuotation(long Id, string Number, int LatestRevision, string Status);

/// <summary>
/// The mailbox enquiries and revisions go out from and replies come back to: the organization's, the same whoever sends (docs/adr/0066). <see cref="Problem"/> says why nothing can be sent from it, in words
/// a person can act on; null when it can.
/// </summary>
public sealed record EnquirySender(string? Address, string? Name, bool CanSend, string? Problem);

/// <summary>A line nobody can be asked about. <see cref="Reason"/> is <c>no_item</c> (the line has no item yet) or <c>no_supplier</c> (nobody supplies its item).</summary>
public sealed record EnquiryUncoveredLine(long RfqLineId, int LineNumber, string Description, string Reason);

/// <summary>
/// What the Suppliers tab of an RFQ shows: the words every supplier is told, the day to reply by, and each supplier (by ID and name) with the items it is asked about and where its enquiry stands.
/// </summary>
/// <param name="IsOpen">Whether the suppliers can be asked: the RFQ is approved (or already sent to some). Otherwise there is nothing else in the plan.</param>
/// <param name="CanSend">Whether the caller may change the plan and send.</param>
/// <param name="HasSavedText">Whether the subject and message were saved on the RFQ; if not, they are what the company's default makes.</param>
public sealed record RfqEnquiryPlan(
    string RfqStatus,
    bool IsOpen,
    bool CanSend,
    string Subject,
    string Body,
    DateOnly? ReplyBy,
    bool HasSavedText,
    string DefaultSubject,
    string DefaultBody,
    IReadOnlyList<EnquirySupplierPlan> Suppliers,
    IReadOnlyList<EnquiryUncoveredLine> Uncovered,
    uint Version);

/// <summary>A supplier to be asked, and which of the lines it is asked about. Its own subject and message are given only if they differ from the RFQ's.</summary>
public sealed record EnquirySupplierInput
{
    public long? SupplierId { get; init; }

    /// <summary>The lines it is asked about. A supplier with none is not asked.</summary>
    public IReadOnlyList<long>? LineIds { get; init; }

    /// <summary>Its own subject; null to use the RFQ's.</summary>
    public string? Subject { get; init; }

    /// <summary>Its own message; null to use the RFQ's.</summary>
    public string? Body { get; init; }
}

/// <summary>
/// What the Suppliers tab saves: the subject and message every supplier is told (kept on the RFQ; null leaves what is there), the day to reply by, and the suppliers to ask. The suppliers are
/// a whole list: one that is left out is not asked (unless its enquiry has been sent, which stays), null leaves them as they are.
/// </summary>
public record SaveEnquiryPlanInput
{
    /// <summary>The version of the RFQ the person looked at.</summary>
    public uint? Version { get; init; }

    public string? Subject { get; init; }

    public string? Body { get; init; }

    public DateOnly? ReplyBy { get; init; }

    public IReadOnlyList<EnquirySupplierInput>? Suppliers { get; init; }
}

public sealed record SendEnquiryInput
{
    /// <summary>The person has read the warnings of this enquiry and wants it sent all the same.</summary>
    public bool AcknowledgeWarnings { get; init; }
}

public sealed record GetEnquiryPlanQuery(long RfqId) : IRequest<RfqEnquiryPlan>;

public sealed record GetEnquirySenderQuery : IQuery<EnquirySender>;

public sealed record SaveEnquiryPlanCommand(long RfqId, SaveEnquiryPlanInput Input) : IRequest<RfqEnquiryPlan>;

/// <summary>Sends one supplier's enquiry, from the organization's mailbox. It answers the plan as it then is, with the enquiry sent or failed.</summary>
public sealed record SendEnquiryCommand(long RfqId, long EnquiryId, bool AcknowledgeWarnings) : IRequest<RfqEnquiryPlan>;

/// <summary>One supplier's sheet as a download: <c>xlsx</c> or <c>pdf</c>. Once the enquiry has been sent, it is the very file that was sent.</summary>
public sealed record GetEnquirySheetQuery(long RfqId, long EnquiryId, string? Format) : IRequest<RecordFileContent>;

internal static class EnquiryErrors
{
    public static readonly Error NotFound = Error.NotFound("rfq_enquiry.not_found", "That enquiry was not found.");

    public static readonly Error SupplierUnavailable = Error.BusinessRule(
        "rfq_enquiry.supplier_unavailable",
        "This supplier can no longer be asked: it has been switched off or removed.");

    public static readonly Error NoRecipient = Error.BusinessRule(
        "rfq_enquiry.no_recipient",
        "This supplier has no email address on record. Add one to the supplier, or to one of its contacts.");

    public static readonly Error BeingSent = Error.Conflict("rfq_enquiry.being_sent", "This enquiry is being sent right now. Check again in a moment.");

    public static readonly Error UnknownFormat = Error.Validation(
        "rfq_enquiry.unknown_format",
        "Choose xlsx or pdf.",
        new Dictionary<string, string[]> { ["format"] = ["Choose xlsx or pdf."] });

    public static Error LineNotSupplied(string supplierCode) =>
        RfqErrorsOf.OnField(
            "rfq_enquiry.line_not_supplied",
            "suppliers",
            $"Supplier {supplierCode} is not offered for one of the lines any more. Reload the page and choose again.");

    public static Error SupplierNotOffered(long supplierId) =>
        RfqErrorsOf.OnField(
            "rfq_enquiry.supplier_not_offered",
            "suppliers",
            $"Supplier {supplierId} is not one of the suppliers this RFQ can be sent to. Reload the page and choose again.");

    public static Error NeedsAcknowledgement(string supplierCode, int count) =>
        Error.Conflict(
            "rfq_enquiry.needs_acknowledgement",
            $"The enquiry to supplier {supplierCode} names the customer in {count} place{(count == 1 ? string.Empty : "s")}. Read the warnings and send it again to confirm.");

    public static Error SubjectLacksNumber(string number) =>
        RfqErrorsOf.OnField("rfq_enquiry.subject_lacks_number", "subject", $"The subject must contain the RFQ number {number}, so that the replies can be found.");
}
