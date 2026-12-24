using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

// What suppliers quote for RFQs, as the API speaks of it (docs/adr/0067). A supplier is shown by its ID and name (docs/adr/0068). Prices, mails and files are read only with the right to supplier
// quotations; the address a mail came from is shown with the mail itself and nowhere else.

/// <summary>What the prices of a version come to in one currency: each price times the quantity asked for. <see cref="Currency"/> is null for prices whose currency nobody said.</summary>
public sealed record QuotationTotal(string? Currency, decimal Amount);

/// <summary>One quotation in the list.</summary>
/// <param name="Status"><c>new</c>, <c>checked</c>, <c>revision_asked</c> or <c>supplier_to_choose</c>.</param>
/// <param name="LatestRevision">The number of the latest version: 0 for the original.</param>
/// <param name="ItemCount">How many items the latest version asks for.</param>
/// <param name="PricedCount">How many of them have a price: a total of fewer than all of them is not the whole.</param>
public sealed record SupplierQuotationSummary(
    long Id,
    string Number,
    long RfqId,
    string RfqNumber,
    long? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    string Status,
    int LatestRevision,
    DateTimeOffset? ReceivedAt,
    int ItemCount,
    int PricedCount,
    IReadOnlyList<QuotationTotal> Totals,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>One item of a version: what was asked, what is asked differently from the version before, and what the supplier answers.</summary>
/// <param name="Number">Its number on the supplier's sheet, the same in every version.</param>
/// <param name="RfqLineId">The RFQ's line it is; null for an item that only a revision asks for.</param>
/// <param name="Changes">What is asked differently from the version before, in words ("Quantity was 10").</param>
/// <param name="PreviousUnitPrice">The last price the supplier gave for this item in an earlier version, if it gave one.</param>
public sealed record QuotationLineDetail(
    int Number,
    long? RfqLineId,
    long? ItemId,
    string? ItemCode,
    string Description,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    decimal Quantity,
    long? UnitId,
    string? UnitCode,
    DateOnly? RequiredDate,
    IReadOnlyList<RfqLineCertificateDetail> Certificates,
    IReadOnlyList<string> Changes,
    decimal? UnitPrice,
    string? Currency,
    int? DeliveryDays,
    string? CountryOfOrigin,
    string? OfferedManufacturer,
    string? OfferedPartNumber,
    string? Remarks,
    decimal? PreviousUnitPrice,
    string? PreviousCurrency);

/// <summary>One version: the original, or a revision, with what was asked, where the asking stands and what was answered.</summary>
/// <param name="Sending"><c>recorded</c>, <c>not_sent</c>, <c>sending</c>, <c>sent</c>, <c>failed</c> or <c>undelivered</c>. Of the original it is where its enquiry stands.</param>
/// <param name="CanSend">Whether this version can be sent now, by the caller.</param>
/// <param name="CannotSendBecause">Why the mail service could not be asked, when that is what stops it.</param>
/// <param name="CanRemove">Whether it can be taken away: the latest revision, never sent and never answered.</param>
/// <param name="CanAnswer">Whether the answers can still be put in or changed: in the latest version, or in an earlier one that has no prices yet.</param>
/// <param name="AskedDifferently">What is asked differently beside the items, in words.</param>
/// <param name="LeftOut">The numbers of the items of the version before that are no longer asked for.</param>
/// <param name="Warnings">Where what would be sent names the customer; only while it has not been sent.</param>
/// <param name="Notes">What was pointed out when the supplier's sheet was read.</param>
/// <param name="PricesFromFileId">The supplier's sheet the prices were read from; null when a person typed them.</param>
/// <param name="RowVersion">Guards the answers: send it with a change of them.</param>
public sealed record QuotationVersionDetail(
    int Number,
    string? Subject,
    string? Body,
    DateOnly? ReplyBy,
    string? Currency,
    string? DeliveryTerms,
    string? MadeByName,
    DateTimeOffset MadeAt,
    string Sending,
    DateTimeOffset? SentAt,
    string? SentByName,
    int Attempts,
    string? LastError,
    bool CanSend,
    string? CannotSendBecause,
    bool CanRemove,
    bool CanAnswer,
    bool IsAnswered,
    string? SupplierReference,
    DateOnly? ValidUntil,
    string? Remarks,
    DateTimeOffset? AnsweredAt,
    string? AnsweredByName,
    long? PricesFromFileId,
    IReadOnlyList<QuotationNote> Notes,
    IReadOnlyList<string> AskedDifferently,
    IReadOnlyList<int> LeftOut,
    IReadOnlyList<EnquiryWarning> Warnings,
    IReadOnlyList<QuotationLineDetail> Lines,
    IReadOnlyList<QuotationTotal> Totals,
    uint RowVersion);

/// <summary>A file of a quotation.</summary>
/// <param name="Kind"><c>mail</c>, <c>person</c> or <c>sheet</c>.</param>
/// <param name="VersionNumber">The version it belongs to; null for one that has only been uploaded.</param>
/// <param name="AnswersRevision">When it is our own sheet, filled in by the supplier: the version the sheet was made for.</param>
/// <param name="CanUsePrices">Whether its prices can be put in now, in <see cref="FillsVersion"/>.</param>
/// <param name="FillsVersion">The version its prices would go into.</param>
/// <param name="CanRecordAsRevision">Whether its prices can be recorded as a new revision instead: the supplier sent new prices unasked.</param>
public sealed record QuotationFileDetail(
    long Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Kind,
    int? VersionNumber,
    long? MailId,
    int? AnswersRevision,
    bool CanUsePrices = false,
    int? FillsVersion = null,
    bool CanRecordAsRevision = false);

/// <summary>One mail, received or sent.</summary>
/// <param name="Direction"><c>received</c> or <c>sent</c>.</param>
/// <param name="SenderIsUnknown">It came from an address the company did not write to.</param>
/// <param name="SenderCheckFailed">The mail service could not confirm that it is from the address it names.</param>
/// <param name="Notes">What was pointed out when it was filed: a file that was not kept, a sheet of another version.</param>
public sealed record QuotationMailDetail(
    long Id,
    int VersionNumber,
    string Direction,
    DateTimeOffset At,
    string? SenderName,
    string? SenderAddress,
    string Subject,
    string Text,
    bool TextIsCut,
    bool SenderIsUnknown,
    bool SenderCheckFailed,
    IReadOnlyList<QuotationNote> Notes,
    IReadOnlyList<QuotationFileDetail> Files);

/// <summary>One quotation with everything in it: its versions from the original on, its mails in order, and its files.</summary>
/// <param name="Source"><c>mail</c> when the system made it from a reply, <c>person</c> when somebody did.</param>
/// <param name="CanReviseAndSend">Whether the caller may send a revision to suppliers (the right to send enquiries).</param>
public sealed record SupplierQuotationDetail(
    long Id,
    string Number,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    string RfqStatus,
    long? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    string Status,
    string Source,
    DateTimeOffset? ReceivedAt,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CheckedAt,
    string? CheckedByName,
    int LatestRevision,
    IReadOnlyList<QuotationVersionDetail> Versions,
    IReadOnlyList<QuotationMailDetail> Mails,
    IReadOnlyList<QuotationFileDetail> Files,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    bool CanReviseAndSend,
    uint Version);

// ---- What can be chosen when one is added by hand -------------------------------------------------------------------------------

/// <summary>An RFQ a quotation can be added for: approved, or already sent.</summary>
public sealed record QuotationRfqOption(long Id, string Number, string? Title, string Status);

/// <summary>A supplier a quotation can be added for.</summary>
/// <param name="WasAsked">Whether an enquiry of this RFQ went to it.</param>
/// <param name="QuotationId">The quotation it already has for this RFQ, if it has one: a supplier has one for an RFQ.</param>
public sealed record QuotationSupplierOption(long Id, string Code, string Name, bool WasAsked, long? QuotationId, string? QuotationNumber);

/// <summary>What the form for a new quotation starts from: what this supplier was asked, or, when it was not asked, everything the RFQ asks for.</summary>
public sealed record SupplierQuotationDraft(
    long RfqId,
    string RfqNumber,
    long SupplierId,
    string SupplierCode,
    string SupplierName,
    bool WasAsked,
    string? Currency,
    DateOnly? ReplyBy,
    string? DeliveryTerms,
    IReadOnlyList<QuotationLineDetail> Lines,
    long? ExistingId,
    string? ExistingNumber);

/// <summary>What the supplier answers about one item. A new quotation names the item by the RFQ's line; an answer to a version names it by its number.</summary>
public sealed record QuotationAnswerInput
{
    public int? Number { get; init; }

    public long? RfqLineId { get; init; }

    public decimal? UnitPrice { get; init; }

    public string? Currency { get; init; }

    public int? DeliveryDays { get; init; }

    public string? CountryOfOrigin { get; init; }

    public string? OfferedManufacturer { get; init; }

    public string? OfferedPartNumber { get; init; }

    public string? Remarks { get; init; }

    internal QuotationLineAnswer ToAnswer() => new(UnitPrice, Currency, DeliveryDays, CountryOfOrigin, OfferedManufacturer, OfferedPartNumber, Remarks);
}

/// <summary>What a person puts in about one version: the answers as a whole. Lines or files that are left out (null) stay as they are; an empty list of files takes the ones a person put in away.</summary>
public abstract record QuotationAnswersInput
{
    public string? SupplierReference { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public string? Remarks { get; init; }

    public IReadOnlyList<QuotationAnswerInput>? Lines { get; init; }

    /// <summary>The files a person put in with this version, by the ids their upload gave. The files that came by mail are not among them: they stay.</summary>
    public IReadOnlyList<long>? FileIds { get; init; }

    internal QuotationReply ToReply() => new(SupplierReference, ValidUntil, Remarks);
}

public sealed record AddSupplierQuotationInput : QuotationAnswersInput
{
    public long? RfqId { get; init; }

    public long? SupplierId { get; init; }
}

public sealed record SaveSupplierQuotationInput : QuotationAnswersInput
{
    /// <summary>The number of the version that is answered.</summary>
    public int? VersionNumber { get; init; }

    /// <summary>The version of that version's row, as it was read.</summary>
    public uint? RowVersion { get; init; }
}

public sealed record ChooseQuotationSupplierInput
{
    public long? SupplierId { get; init; }

    /// <summary>The person has said that the mails move to the quotation this supplier already has.</summary>
    public bool Merge { get; init; }
}

// ---- Revisions --------------------------------------------------------------------------------------------------------------------

/// <summary>What the window for a new revision starts from: the latest version, and who else can be sent the same changes.</summary>
public sealed record QuotationRevisionDraft(
    long QuotationId,
    int Number,
    string Subject,
    string Body,
    DateOnly? ReplyBy,
    string? Currency,
    string? DeliveryTerms,
    IReadOnlyList<QuotationLineDetail> Lines,
    bool CanSend,
    string? CannotSendBecause,
    IReadOnlyList<QuotationRevisionOther> Others);

/// <summary>Another supplier that was asked for this RFQ, and could be sent the same changes.</summary>
/// <param name="NextNumber">The number the revision would have for this supplier.</param>
public sealed record QuotationRevisionOther(long SupplierId, string Code, string Name, long? QuotationId, string? QuotationNumber, int NextNumber, string? CannotSendBecause);

/// <summary>One item of a revision, as it is asked now. An item of the version before is named by its number; one without a number is added.</summary>
public sealed record QuotationRevisionLineInput
{
    public int? Number { get; init; }

    /// <summary>For an added item: which of the company's items it is, if it is one.</summary>
    public long? ItemId { get; init; }

    public string? Description { get; init; }

    public string? Specification { get; init; }

    public string? ManufacturerName { get; init; }

    public string? PartNumber { get; init; }

    public decimal? Quantity { get; init; }

    public long? UnitId { get; init; }

    public DateOnly? RequiredDate { get; init; }
}

public sealed record AddQuotationRevisionInput
{
    /// <summary>The number of the latest version the person was looking at: if there is a later one by now, nothing is recorded.</summary>
    public int? After { get; init; }

    /// <summary>To be sent to the suppliers, or only recorded: agreed on the telephone, or the supplier sent new prices unasked.</summary>
    public bool Send { get; init; }

    public string? Subject { get; init; }

    public string? Body { get; init; }

    public DateOnly? ReplyBy { get; init; }

    public string? Currency { get; init; }

    public string? DeliveryTerms { get; init; }

    /// <summary>Every item that is asked for now, in order. One of the version before that is not here is left out.</summary>
    public IReadOnlyList<QuotationRevisionLineInput>? Lines { get; init; }

    /// <summary>The other suppliers that get the same changes.</summary>
    public IReadOnlyList<long>? AlsoSupplierIds { get; init; }

    /// <summary>The person has read where what would be sent names the customer, and wants it made all the same. Without it nothing is made, so that the words can still be changed.</summary>
    public bool AcknowledgeWarnings { get; init; }
}

/// <summary>One revision that was made: the first of the list is of the quotation the person was in.</summary>
public sealed record AddedQuotationRevision(long QuotationId, string QuotationNumber, long SupplierId, string SupplierCode, string SupplierName, int Number, bool ToBeSent, int WarningCount);

public sealed record AddedQuotationRevisions(IReadOnlyList<AddedQuotationRevision> Made, SupplierQuotationDetail Quotation);

/// <summary>What taking a revision away came to. A quotation that was only made to hold it goes with it.</summary>
public sealed record RemovedQuotationRevision(bool QuotationRemoved, SupplierQuotationDetail? Quotation);

public sealed record SendQuotationRevisionInput
{
    /// <summary>The person has read where the customer is named, and wants it sent all the same.</summary>
    public bool AcknowledgeWarnings { get; init; }
}

public sealed record UseQuotationPricesInput
{
    /// <summary>Record the prices as a new revision, instead of putting them into the version they answer.</summary>
    public bool AsNewRevision { get; init; }

    /// <summary>The row version of the version the file fills, as it was read: what somebody else has put in since is not written over unseen.</summary>
    public uint? RowVersion { get; init; }
}

// ---- Requests ---------------------------------------------------------------------------------------------------------------------

public sealed record ListSupplierQuotationsQuery(PageRequest Page, string? Status, long? RfqId, long? SupplierId) : IQuery<PagedResult<SupplierQuotationSummary>>;

public sealed record GetSupplierQuotationQuery(long Id, bool IncludeDeleted) : IQuery<SupplierQuotationDetail>;

public sealed record ListQuotationRfqOptionsQuery(string? Search, IReadOnlyList<long>? Ids, int? Take) : IQuery<IReadOnlyList<QuotationRfqOption>>;

public sealed record ListQuotationSupplierOptionsQuery(long? RfqId, string? Search, IReadOnlyList<long>? Ids, int? Take) : IQuery<IReadOnlyList<QuotationSupplierOption>>;

public sealed record GetSupplierQuotationDraftQuery(long RfqId, long SupplierId) : IQuery<SupplierQuotationDraft>;

public sealed record AddSupplierQuotationCommand(AddSupplierQuotationInput Input) : ICommand<SupplierQuotationDetail>;

public sealed record SaveSupplierQuotationCommand(long Id, SaveSupplierQuotationInput Input) : ICommand<SupplierQuotationDetail>;

public sealed record DeleteSupplierQuotationCommand(long Id) : IRequest<Unit>;

public sealed record RestoreSupplierQuotationCommand(long Id) : IRequest<SupplierQuotationDetail>;

public sealed record CheckSupplierQuotationCommand(long Id) : IRequest<SupplierQuotationDetail>;

public sealed record ChooseQuotationSupplierCommand(long Id, long? SupplierId, bool Merge) : ICommand<SupplierQuotationDetail>;

public sealed record GetQuotationRevisionDraftQuery(long Id) : IQuery<QuotationRevisionDraft>;

public sealed record AddQuotationRevisionCommand(long Id, AddQuotationRevisionInput Input) : ICommand<AddedQuotationRevisions>;

public sealed record RemoveQuotationRevisionCommand(long Id, int Number) : IRequest<RemovedQuotationRevision>;

/// <summary>Sends one revision to its supplier, from the organization's mailbox. It answers the quotation as it then is.</summary>
public sealed record SendQuotationRevisionCommand(long Id, int Number, bool AcknowledgeWarnings) : IRequest<SupplierQuotationDetail>;

/// <summary>The sheet of one version, as a download: <c>xlsx</c> or <c>pdf</c>. Once it has been sent it is the very file that was sent.</summary>
public sealed record GetQuotationSheetQuery(long Id, int Number, string? Format) : IRequest<RecordFileContent>;

/// <summary>Takes a file for a quotation, before the quotation is saved: it belongs to nobody until a save names it, and is thrown away if none does within a day.</summary>
public sealed record UploadSupplierQuotationFileCommand(string? Purpose, string? FileName, byte[] Content) : ICommand<QuotationFileDetail>;

public sealed record GetSupplierQuotationFileQuery(long Id, long FileId) : IQuery<RecordFileContent>;

/// <summary>Puts the prices of a sheet the supplier filled in into the version it answers, or records them as a new revision.</summary>
public sealed record UseQuotationPricesCommand(long Id, long FileId, UseQuotationPricesInput Input) : ICommand<SupplierQuotationDetail>;

/// <summary>The words the API speaks, in one place.</summary>
internal static class QuotationWire
{
    public static string Of(SupplierQuotationStatus status) => status switch
    {
        SupplierQuotationStatus.Checked => "checked",
        SupplierQuotationStatus.RevisionAsked => "revision_asked",
        SupplierQuotationStatus.SupplierToChoose => "supplier_to_choose",
        _ => "new",
    };

    public static string Of(SupplierQuotationSending sending) => sending switch
    {
        SupplierQuotationSending.NotSent => "not_sent",
        SupplierQuotationSending.Sending => "sending",
        SupplierQuotationSending.Sent => "sent",
        SupplierQuotationSending.Failed => "failed",
        SupplierQuotationSending.Undelivered => "undelivered",
        _ => "recorded",
    };

    /// <summary>Where the asking of the original stands: the enquiry that went to the supplier says so. A supplier that was never written to was asked in some other way.</summary>
    public static string OfOriginal(RfqEnquiry? enquiry) => enquiry is { IsLocked: true } ? EnquiryPlanner.Wire(enquiry) : "recorded";

    public static string Of(SupplierMailDirection direction) => direction == SupplierMailDirection.Received ? "received" : "sent";

    public static string Of(SupplierQuotationFileKind kind) => kind switch
    {
        SupplierQuotationFileKind.Mail => "mail",
        SupplierQuotationFileKind.Sheet => "sheet",
        _ => "person",
    };

    public static string Of(SupplierQuotationSource source) => source == SupplierQuotationSource.Mail ? "mail" : "person";
}

/// <summary>Which quotations a list shows. <c>All</c> is everything that is not deleted.</summary>
internal enum QuotationStatusFilter
{
    All,
    New,
    Checked,
    RevisionAsked,
    SupplierToChoose,
    Deleted,
}

internal static class QuotationStatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out QuotationStatusFilter filter)
    {
        (var known, filter) = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => (true, QuotationStatusFilter.All),
            "new" => (true, QuotationStatusFilter.New),
            "checked" => (true, QuotationStatusFilter.Checked),
            "revision_asked" => (true, QuotationStatusFilter.RevisionAsked),
            "supplier_to_choose" => (true, QuotationStatusFilter.SupplierToChoose),
            "deleted" => (true, QuotationStatusFilter.Deleted),
            _ => (false, QuotationStatusFilter.All),
        };
        return known;
    }

    public static QuotationStatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : QuotationStatusFilter.All;
}

internal static class QuotationErrorsOf
{
    public static readonly Error NotFound = Error.NotFound("supplier_quotation.not_found", "The supplier quotation was not found.");

    public static readonly Error VersionNotFound = Error.NotFound("supplier_quotation.version_not_found", "That version of the quotation was not found.");

    public static readonly Error NotAllowed = Error.Forbidden("auth.permission_denied", "You may not do this with supplier quotations.");

    public static readonly Error MayNotSend = Error.Forbidden("auth.permission_denied", "You may not send to suppliers. Record the revision without sending it, or ask somebody who may send enquiries.");

    public static readonly Error RfqUnavailable = OnField("supplier_quotation.rfq_unavailable", "rfqId", "Choose an RFQ that is approved or has been sent.");

    public static readonly Error SupplierUnavailable = OnField("supplier_quotation.supplier_unavailable", "supplierId", "Choose a supplier that is switched on.");

    /// <summary>The items are not the ones the person was shown: what the supplier is asked about was changed meanwhile.</summary>
    public static readonly Error LinesChanged = Error.Conflict("supplier_quotation.lines_changed", "The items of this RFQ were changed meanwhile. Choose the supplier again to see them as they are now.");

    public static readonly Error FileUnavailable = OnField("supplier_quotation.file_unavailable", "fileIds", "One of the files is no longer there. Attach it again.");

    public static readonly Error NewerVersion = Error.Conflict("supplier_quotation.newer_version", "There is a newer version of this quotation by now. Look at it, and start the revision again.");

    /// <summary>A later revision is what the supplier is asked by now, so an earlier one is not sent any more.</summary>
    public static readonly Error NotTheLatest = Error.Conflict("supplier_quotation.not_the_latest", "There is a later revision by now, so this one is no longer sent.");

    /// <summary>One revision waits to be sent: the next one is made when it has gone, or been removed.</summary>
    public static Error NotSentYet(int number) =>
        Error.Conflict("supplier_quotation.not_sent_yet", $"{SupplierQuotationRevision.NameOf(number)} has not been sent yet. Send it, or remove it, before you make the next one.");

    public static readonly Error TooManyRevisions = Error.Conflict("supplier_quotation.too_many_revisions", $"A quotation can have at most {SupplierQuotationRevision.MaxRevisions} revisions.");

    public static readonly Error OriginalIsSentFromRfq = Error.Conflict("supplier_quotation.original_is_sent_from_rfq", "The original enquiry is sent from the Suppliers tab of the RFQ.");

    public static readonly Error BeingSent = Error.Conflict("supplier_quotation.being_sent", "This revision is being sent right now. Check again in a moment.");

    public static readonly Error NoRecipient = Error.BusinessRule("supplier_quotation.no_recipient", "This supplier has no email address on record. Add one to the supplier, or to one of its contacts.");

    public static readonly Error SupplierSwitchedOff = Error.BusinessRule("supplier_quotation.supplier_switched_off", "This supplier can no longer be asked: it has been switched off or removed.");

    public static readonly Error UnitUnavailable = OnField("supplier_quotation.unit_unavailable", "lines", "One of the units of measure is no longer offered. Choose another.");

    public static readonly Error ItemUnavailable = OnField("supplier_quotation.item_unavailable", "lines", "One of the items is no longer offered. Choose another.");

    public static readonly Error LineNotFound = OnField("supplier_quotation.line_not_found", "lines", "One of the items is not in this version of the quotation. Reload it and try again.");

    public static readonly Error NoLines = OnField("supplier_quotation.no_lines", "lines", "Ask for at least one item.");

    public static readonly Error NoPrices = Error.Conflict("supplier_quotation.no_prices", "No prices can be taken from this file: it is not the sheet we sent, or its prices have been taken already.");

    public static readonly Error NoPricesFit = Error.Conflict(
        "supplier_quotation.no_prices_fit",
        "None of the prices in this file belongs to an item that was asked for, or none is a plain number. Open the file and type them in.");

    public static readonly Error SheetOfAnother = Error.Conflict("supplier_quotation.sheet_of_another", "This is the sheet of another supplier or another RFQ, so its prices do not belong here.");

    public static readonly Error UnknownFormat = Error.Validation("supplier_quotation.unknown_format", "Choose xlsx or pdf.", new Dictionary<string, string[]> { ["format"] = ["Choose xlsx or pdf."] });

    /// <summary>A supplier has one quotation for an RFQ: what comes later joins it.</summary>
    public static Error AlreadyThere(string supplierCode, string number) =>
        CommonErrors.ConflictOnField("supplier_quotation.already_there", "supplierId", $"Supplier {supplierCode} already has quotation {number} for this RFQ. Put what it sent there.");

    public static Error AlreadyThere() =>
        CommonErrors.ConflictOnField("supplier_quotation.already_there", "supplierId", "This supplier already has a quotation for this RFQ. Put what it sent there.");

    /// <summary>The supplier that was chosen already has a quotation for the RFQ; the mails can move there if the person says so.</summary>
    public static Error SupplierHasOne(string supplierCode, string number) =>
        CommonErrors.ConflictOnField("supplier_quotation.supplier_has_one", "supplierId", $"Supplier {supplierCode} already has quotation {number} for this RFQ. The mails can be moved there.");

    /// <summary>A price comparison was completed with its prices: what was decided there stands on this quotation.</summary>
    public static Error UsedByComparison(string number, string comparison) =>
        Error.Conflict("supplier_quotation.used_by_comparison", $"Quotation {number} cannot be deleted: price comparison {comparison} was completed with its prices.");

    /// <summary>A quotation that was only a place for mails nobody could tell the supplier of is empty once they have moved.</summary>
    public static Error MailsMoved(string number) =>
        Error.Conflict("supplier_quotation.mails_moved", $"The mails of quotation {number} were moved to the quotation of the supplier they are from, so there is nothing to bring back.");

    public static Error NothingLeftFor(string supplierCode) =>
        OnField("supplier_quotation.nothing_left", "alsoSupplierIds", $"With these changes there would be nothing left to ask supplier {supplierCode} for. Leave that supplier out.");

    /// <summary>One of the other suppliers cannot be sent the revision, or cannot have one made, and why.</summary>
    public static Error OtherSupplier(string supplierCode, string why) =>
        OnField("supplier_quotation.other_supplier", "alsoSupplierIds", $"Supplier {supplierCode}: {why} Leave that supplier out, or put it right first.");

    public static Error SupplierNotAsked(long supplierId) =>
        OnField("supplier_quotation.supplier_not_asked", "alsoSupplierIds", $"Supplier {supplierId} was not asked for this RFQ. Reload the page and choose again.");

    public static Error SubjectLacksNumber(string number) =>
        OnField("supplier_quotation.subject_lacks_number", "subject", $"The subject must contain the RFQ number {number}, so that the replies can be found.");

    public static Error NeedsAcknowledgement(string supplierCode, int count) =>
        Error.Conflict(
            "supplier_quotation.needs_acknowledgement",
            $"The revision for supplier {supplierCode} names the customer in {count} place{(count == 1 ? string.Empty : "s")}. Read the warnings and send it again to confirm.");

    /// <summary>What a revision would tell suppliers names the customer: where, supplier by supplier. It is said before the revision is made, while the words can still be changed.</summary>
    public static Error RevisionNamesCustomer(IReadOnlyList<(string SupplierCode, IReadOnlyList<EnquiryWarning> Warnings)> named)
    {
        const int Most = 5;
        var suppliers = named.Take(Most).Select(one =>
            $"Supplier {one.SupplierCode}: {string.Join("; ", one.Warnings.Take(Most).Select(warning => warning.Where))}{(one.Warnings.Count > Most ? $"; and {one.Warnings.Count - Most} more" : string.Empty)}.");
        var rest = named.Count > Most ? $" The same goes for {named.Count - Most} more suppliers." : string.Empty;
        return Error.Conflict(
            "supplier_quotation.needs_acknowledgement",
            $"What would be sent names the customer. {string.Join(' ', suppliers)}{rest} Change the words, or confirm that it goes as it is.");
    }

    public static Error OnField(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
}
