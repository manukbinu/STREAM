using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

// What the customer is offered for an RFQ, as the API speaks of it (docs/adr/0071). Whoever holds the right to proposals may not hold the one to the price comparison or the cost sheet, so nothing here says who
// sells an item to the company, what it costs, or what is earned: only what the customer reads. Every figure is worked out here: the window shows what it is told, also while a person tries things out (the preview).

/// <summary>One proposal in the list: the latest version. The total of one that is being prepared is what the approved cost sheet says; that of one that was sent is what the customer was told.</summary>
/// <param name="Status"><c>draft</c>, <c>sent</c>, <c>finalised</c> or <c>not_accepted</c>.</param>
/// <param name="Sending">Where the latest version stands on its way: <c>not_sent</c>, <c>sending</c>, <c>sent</c>, <c>failed</c>, <c>undelivered</c> or <c>another_way</c>.</param>
/// <param name="Revision">The number of the latest version: 0 for the original.</param>
/// <param name="Total">What the items come to, without VAT; null while the cost sheet is not approved.</param>
/// <param name="Decimals">How many decimals an amount of the currency is written with.</param>
/// <param name="SentAt">When a version of it last went to the customer.</param>
/// <param name="RepliedAt">When the customer last wrote about it.</param>
public sealed record ProposalSummary(
    long Id,
    string Number,
    int Revision,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    string Status,
    string Sending,
    decimal? Total,
    string? Currency,
    int Decimals,
    DateTimeOffset? SentAt,
    DateTimeOffset? RepliedAt,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>The part of an item that people can put in words of their own.</summary>
public sealed record ProposalWording(string Description, string? Specification, string? Manufacturer, string? PartNumber, int? DeliveryDays);

/// <summary>One item as the customer reads it.</summary>
/// <param name="Key">What an answer names it by. It does not change.</param>
/// <param name="Offered">What stands there before anybody puts in words of their own; null once the version has gone to the customer.</param>
/// <param name="IsOffered">Whether there is a price for it; the customer reads "Not quoted" for one without.</param>
/// <param name="UnitPrice">Null too, like <paramref name="Amount"/>, while the cost sheet is not approved.</param>
public sealed record ProposalItemDetail(
    string Key,
    int Number,
    string? CustomerLineReference,
    string? MaterialNumber,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? UnitCode,
    int? DeliveryDays,
    bool IsOffered,
    decimal? UnitPrice,
    decimal? Amount,
    ProposalWording? Offered);

/// <summary>Everything that is worked out: of what is saved, of what a person is trying out, or of what was sent.</summary>
/// <param name="Total">What the items come to, without VAT; null while the cost sheet is not approved.</param>
/// <param name="TotalWithVat">What the customer pays. Without a VAT line it is the total.</param>
/// <param name="Day">The day it stands for: the day it was sent, or today.</param>
/// <param name="ValidUntil">The last day it is valid.</param>
/// <param name="Problems">What has to be put right before it can go to the customer.</param>
/// <param name="Warnings">What somebody has to have read, and said yes to, before it goes.</param>
/// <param name="Notes">What is good to know.</param>
/// <param name="Stamp">Another one as soon as the cost sheet says anything else. It is sent back when the proposal is sent, so that nobody sends prices they have not seen.</param>
public sealed record ProposalFigures(
    string? Currency,
    int Decimals,
    IReadOnlyList<ProposalItemDetail> Items,
    int ItemCount,
    int OfferedCount,
    decimal? Total,
    decimal? VatPercent,
    decimal? VatAmount,
    decimal? TotalWithVat,
    DateOnly Day,
    int? ValidityDays,
    DateOnly? ValidUntil,
    IReadOnlyList<ProposalNote> Problems,
    IReadOnlyList<ProposalNote> Warnings,
    IReadOnlyList<ProposalNote> Notes,
    string Stamp);

/// <summary>One thing a person has put in for one item.</summary>
/// <param name="Field"><c>description</c>, <c>specification</c>, <c>manufacturer</c>, <c>part_number</c> or <c>delivery_days</c>.</param>
/// <param name="Value">What the customer is to read; null to say nothing. A delivery time is a number of days in digits.</param>
/// <param name="Instead">What stood there when the person changed it. It is used only as long as that is still so.</param>
public sealed record ProposalWordsDetail(string Key, string Field, string? Value, string? Instead);

/// <summary>One version, for choosing which one to look at.</summary>
/// <param name="Total">What the customer was asked in it, without VAT; null for one that has not been sent.</param>
public sealed record ProposalVersionSummary(
    int Number,
    string? ChangeNote,
    string MadeByName,
    DateTimeOffset CreatedAt,
    string Sending,
    string? SentWay,
    DateTimeOffset? SentAt,
    string? SentByName,
    decimal? Total,
    string? Currency,
    int Decimals);

/// <summary>One version as its window shows it.</summary>
/// <param name="LastError">Why the last attempt to send it failed, or that the mail came back.</param>
/// <param name="IsChangeable">Whether what the customer reads can be changed: it is the latest version, and has not gone.</param>
/// <param name="MailIsChangeable">Whether the address and the words of the mail can be changed: also after the mail came back.</param>
/// <param name="CanBeSent">Whether it can be sent now: the first time, once more after it failed or came back, or because nobody knows whether it left.</param>
/// <param name="Words">What people put in for single items, whether or not it still holds.</param>
/// <param name="Figures">What it says and comes to.</param>
public sealed record ProposalVersionDetail(
    int Number,
    string? ChangeNote,
    string MadeByName,
    DateTimeOffset CreatedAt,
    string Sending,
    string? SentWay,
    DateTimeOffset? SentAt,
    string? SentByName,
    int Attempts,
    string? LastError,
    bool IsChangeable,
    bool MailIsChangeable,
    bool CanBeSent,
    int? ValidityDays,
    decimal? VatPercent,
    string? PaymentTerms,
    string? DeliveryTerms,
    string? ContactName,
    string? Recipient,
    IReadOnlyList<string> Cc,
    string? Subject,
    string? Body,
    IReadOnlyList<ProposalTermText> Terms,
    IReadOnlyList<ProposalWordsDetail> Words,
    ProposalFigures Figures);

/// <summary>One mail of a proposal, with its text and the files it came with. The address it is from is shown here and nowhere else.</summary>
/// <param name="Revision">The number of the version it belongs to.</param>
/// <param name="Direction"><c>received</c> or <c>sent</c>.</param>
public sealed record ProposalMailDetail(
    long Id,
    int Revision,
    string Direction,
    DateTimeOffset At,
    string? SenderName,
    string? SenderAddress,
    string Subject,
    string Text,
    bool TextIsCut,
    bool SenderIsUnknown,
    bool SenderCheckFailed,
    IReadOnlyList<ProposalNote> Notes,
    IReadOnlyList<ProposalFileDetail> Files);

/// <summary>One file of a proposal.</summary>
/// <param name="Kind"><c>mail</c>, <c>person</c>, <c>document</c> (the proposal as it was sent) or <c>order</c> (the customer's order).</param>
/// <param name="Revision">The number of the version it belongs to; null for one that has only been uploaded.</param>
/// <param name="CanRemove">Whether it can be taken away: a person put it in, and the proposal has not ended.</param>
public sealed record ProposalFileDetail(long Id, string FileName, string ContentType, long SizeBytes, string Kind, int? Revision, long? MailId, DateTimeOffset CreatedAt, bool CanRemove);

/// <summary>One proposal as its window shows it, with one of its versions.</summary>
/// <param name="Shown">The version that was asked for, or the latest.</param>
/// <param name="Versions">All of them, the latest first.</param>
/// <param name="CustomerOrderNumber">The customer's order, as it was given when the proposal was finalised.</param>
/// <param name="DecidedAt">When it was last finalised, not accepted or reopened, and by whom.</param>
/// <param name="CanRemoveRevision">Whether the latest version is a revision that has not gone to the customer, and so can be taken away with the ones of the comparison and the cost sheet.</param>
/// <param name="Chain">The records that belong together with it, as far as the person may see them.</param>
public sealed record ProposalDetail(
    long Id,
    string Number,
    string Status,
    int LatestRevision,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    ProposalVersionDetail Shown,
    IReadOnlyList<ProposalVersionSummary> Versions,
    IReadOnlyList<ProposalMailDetail> Mails,
    IReadOnlyList<ProposalFileDetail> Files,
    DateTimeOffset? SentAt,
    DateTimeOffset? RepliedAt,
    string? CustomerOrderNumber,
    DateOnly? CustomerOrderDate,
    string? NotAcceptedReason,
    string? ReopenReason,
    DateTimeOffset? DecidedAt,
    string? DecidedByName,
    bool CanRemoveRevision,
    IReadOnlyList<RecordStep> Chain,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>An RFQ a proposal can be made for: its cost sheet is approved.</summary>
/// <param name="ProposalId">The proposal it already has: there is one for an RFQ.</param>
/// <param name="ProposalStatus">Where that one stands.</param>
public sealed record ProposalRfqOption(long Id, string Number, string? Title, string CustomerCode, string CustomerName, long? ProposalId, string? ProposalNumber, string? ProposalStatus);

// ---- What a person puts in --------------------------------------------------------------------------------------------------------

public sealed record CreateProposalInput
{
    public long? RfqId { get; init; }
}

public sealed record ProposalWordsInput
{
    public string? Key { get; init; }

    public string? Field { get; init; }

    public string? Value { get; init; }

    public string? Instead { get; init; }
}

public sealed record ProposalTermInput
{
    public string? Title { get; init; }

    public string? Body { get; init; }
}

/// <summary>What a person has put in, whether to look what comes of it, to save it, or to send the proposal with it. It is the same for all of them; a field that is empty is empty.</summary>
public record ProposalInput
{
    public int? ValidityDays { get; init; }

    /// <summary>The VAT on top of the prices. Empty: there is no VAT line.</summary>
    public decimal? VatPercent { get; init; }

    public string? PaymentTerms { get; init; }

    public string? DeliveryTerms { get; init; }

    public string? ContactName { get; init; }

    public string? Recipient { get; init; }

    public IReadOnlyList<string>? Cc { get; init; }

    public string? Subject { get; init; }

    public string? Body { get; init; }

    /// <summary>The wording of single items: the whole list. Left out, it stays; empty, there is none.</summary>
    public IReadOnlyList<ProposalWordsInput>? Words { get; init; }

    /// <summary>The terms and conditions, in their order: the whole list. Left out, they stay; empty, there are none.</summary>
    public IReadOnlyList<ProposalTermInput>? Terms { get; init; }

    internal ProposalContent ToContent() => new(ValidityDays, VatPercent, PaymentTerms, DeliveryTerms, ContactName, Recipient, Cc ?? [], Subject, Body);
}

public record SaveProposalInput : ProposalInput
{
    public uint? Version { get; init; }
}

public record SendProposalInput : SaveProposalInput
{
    /// <summary>The stamp of the figures the person was looking at.</summary>
    public string? Stamp { get; init; }

    /// <summary>The person has read the warnings and wants it sent all the same.</summary>
    public bool AcknowledgeWarnings { get; init; }
}

public sealed record MarkProposalSentInput : SendProposalInput
{
    /// <summary>How it was sent: "SAP Ariba".</summary>
    public string? Way { get; init; }
}

public sealed record AddProposalRevisionInput
{
    public uint? Version { get; init; }

    /// <summary>What the customer asked for, in the company's own words.</summary>
    public string? ChangeNote { get; init; }
}

public sealed record FinaliseProposalInput
{
    public uint? Version { get; init; }

    public string? CustomerOrderNumber { get; init; }

    public DateOnly? CustomerOrderDate { get; init; }

    /// <summary>The customer's order as a file, by the id its upload gave.</summary>
    public long? FileId { get; init; }
}

/// <summary>What somebody does with a reason: not accepted, or reopened.</summary>
public sealed record ProposalReasonInput
{
    public uint? Version { get; init; }

    public string? Reason { get; init; }
}

public sealed record AddProposalFilesInput
{
    /// <summary>The files to put in with the latest version, by the ids their upload gave.</summary>
    public IReadOnlyList<long>? FileIds { get; init; }
}

// ---- Requests ---------------------------------------------------------------------------------------------------------------------

public sealed record ListProposalsQuery(PageRequest Page, string? Status, long? RfqId, long? CustomerId) : IQuery<PagedResult<ProposalSummary>>;

/// <param name="Revision">The version to show; the latest when it is left out.</param>
public sealed record GetProposalQuery(long Id, int? Revision, bool IncludeDeleted) : IQuery<ProposalDetail>;

/// <param name="Proposed">Search the RFQs that have a proposal, to filter the list by one, instead of those that can be given one.</param>
public sealed record ListProposalRfqOptionsQuery(string? Search, IReadOnlyList<long>? Ids, int? Take, bool Proposed = false) : IQuery<IReadOnlyList<ProposalRfqOption>>;

public sealed record CreateProposalCommand(CreateProposalInput Input) : ICommand<ProposalDetail>;

/// <summary>What would come of this input. Nothing is saved.</summary>
public sealed record PreviewProposalQuery(long Id, ProposalInput Input) : IQuery<ProposalFigures>;

/// <summary>The document as the customer would get it, with this input; or, of a version that was sent, exactly as it was sent.</summary>
/// <param name="Format"><c>pdf</c> or <c>xlsx</c>.</param>
public sealed record GetProposalDocumentQuery(long Id, string? Format, ProposalInput? Input) : IQuery<RecordFileContent>;

public sealed record SaveProposalCommand(long Id, SaveProposalInput Input) : ICommand<ProposalDetail>;

/// <summary>Saves the input and sends the latest version to the customer, from the organization's mailbox. It saves itself, before the mail goes and after.</summary>
public sealed record SendProposalCommand(long Id, SendProposalInput Input) : IRequest<ProposalDetail>;

/// <summary>Saves the input and says that the latest version went to the customer some other way. Its documents are made and kept as if it had been mailed.</summary>
public sealed record MarkProposalSentCommand(long Id, MarkProposalSentInput Input) : IRequest<ProposalDetail>;

public sealed record AddProposalRevisionCommand(long Id, uint? Version, string? ChangeNote) : IRequest<ProposalDetail>;

public sealed record RemoveProposalRevisionCommand(long Id, int Number, uint? Version) : IRequest<ProposalDetail>;

public sealed record FinaliseProposalCommand(long Id, FinaliseProposalInput Input) : IRequest<ProposalDetail>;

public sealed record NotAcceptProposalCommand(long Id, ProposalReasonInput Input) : IRequest<ProposalDetail>;

public sealed record ReopenProposalCommand(long Id, ProposalReasonInput Input) : IRequest<ProposalDetail>;

public sealed record DeleteProposalCommand(long Id) : IRequest<Unit>;

public sealed record RestoreProposalCommand(long Id) : IRequest<ProposalDetail>;

public sealed record UploadProposalFileCommand(string? Purpose, string? FileName, byte[] Content) : ICommand<ProposalFileDetail>;

public sealed record AddProposalFilesCommand(long Id, IReadOnlyList<long>? FileIds) : IRequest<ProposalDetail>;

public sealed record RemoveProposalFileCommand(long Id, long FileId) : IRequest<ProposalDetail>;

public sealed record GetProposalFileQuery(long Id, long FileId) : IQuery<RecordFileContent>;

/// <summary>The words the API speaks, in one place.</summary>
internal static class ProposalWire
{
    public static string Of(ProposalStatus status) => status switch
    {
        ProposalStatus.Sent => "sent",
        ProposalStatus.Finalised => Finalised,
        ProposalStatus.NotAccepted => NotAccepted,
        _ => "draft",
    };

    /// <summary>How the price comparison and the cost sheet say it too, once their proposal has ended.</summary>
    public static string Of(ProposalOutcome outcome) => outcome == ProposalOutcome.Finalised ? Finalised : NotAccepted;

    public static string Of(ProposalSending sending) => sending switch
    {
        ProposalSending.Sending => "sending",
        ProposalSending.Sent => "sent",
        ProposalSending.Failed => "failed",
        ProposalSending.Undelivered => "undelivered",
        ProposalSending.AnotherWay => "another_way",
        _ => "not_sent",
    };

    public static string Of(ProposalMailDirection direction) => direction == ProposalMailDirection.Sent ? "sent" : "received";

    public static string Of(ProposalFileKind kind) => kind switch
    {
        ProposalFileKind.Person => "person",
        ProposalFileKind.Document => "document",
        ProposalFileKind.Order => "order",
        _ => "mail",
    };

    public static string Of(ProposalItemField field) => field switch
    {
        ProposalItemField.Specification => "specification",
        ProposalItemField.Manufacturer => "manufacturer",
        ProposalItemField.PartNumber => "part_number",
        ProposalItemField.DeliveryDays => "delivery_days",
        _ => "description",
    };

    public static ProposalItemField? FieldOf(string? word) => word switch
    {
        "description" => ProposalItemField.Description,
        "specification" => ProposalItemField.Specification,
        "manufacturer" => ProposalItemField.Manufacturer,
        "part_number" => ProposalItemField.PartNumber,
        "delivery_days" => ProposalItemField.DeliveryDays,
        _ => null,
    };

    private const string Finalised = "finalised";

    private const string NotAccepted = "not_accepted";
}

/// <summary>Which proposals a list shows. <c>All</c> is everything that is not deleted.</summary>
internal enum ProposalStatusFilter
{
    All,
    Draft,
    Sent,
    Finalised,
    NotAccepted,
    Deleted,
}

internal static class ProposalStatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out ProposalStatusFilter filter)
    {
        (var known, filter) = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => (true, ProposalStatusFilter.All),
            "draft" => (true, ProposalStatusFilter.Draft),
            "sent" => (true, ProposalStatusFilter.Sent),
            "finalised" => (true, ProposalStatusFilter.Finalised),
            "not_accepted" => (true, ProposalStatusFilter.NotAccepted),
            "deleted" => (true, ProposalStatusFilter.Deleted),
            _ => (false, ProposalStatusFilter.All),
        };
        return known;
    }

    public static ProposalStatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : ProposalStatusFilter.All;
}

internal static class ProposalErrorsOf
{
    public static readonly Error NotFound = Error.NotFound("proposal.not_found", "The proposal was not found.");

    public static readonly Error VersionNotFound = Error.NotFound("proposal.version_not_found", "This proposal has no such version.");

    public static readonly Error RfqUnavailable = OnField("proposal.rfq_unavailable", "rfqId", "Choose an RFQ whose cost sheet is approved.");

    /// <summary>Its prices are the ones of an approved cost sheet, and this one can still change.</summary>
    public static readonly Error CostSheetOpen = OnField("proposal.cost_sheet_open", "rfqId", "The cost sheet of this RFQ is not approved yet: its prices are the prices of the proposal.");

    /// <summary>An RFQ has one proposal: it is opened, not made again.</summary>
    public static Error AlreadyThere(string rfqNumber, string number) =>
        CommonErrors.ConflictOnField("proposal.already_there", "rfqId", $"{rfqNumber} already has proposal {number}. Open that one.");

    public static Error AlreadyThere() =>
        CommonErrors.ConflictOnField("proposal.already_there", "rfqId", "This RFQ already has a proposal. Open that one.");

    /// <summary>The cost sheet its prices are from was deleted after it: that one comes back first.</summary>
    public static readonly Error CostSheetDeleted = Error.Conflict("proposal.cost_sheet_deleted", "The cost sheet its prices are from is deleted. Restore that one first.");

    public static readonly Error ItemNotFound = OnField("proposal.item_not_found", "words", "One of the items is no longer in the proposal. Reload it and try again.");

    /// <summary>What the person was looking at is not what the cost sheet says now: they look again before they send it.</summary>
    public static readonly Error PricesChanged = Error.Conflict(
        "proposal.prices_changed",
        "What is offered has changed since you opened this proposal. It is shown as it is now: look at it, and send it again.");

    public static Error NotReady(IReadOnlyList<ProposalNote> problems) => Error.BusinessRule("proposal.not_ready", string.Join(' ', problems.Select(problem => problem.Message)));

    /// <summary>It says what there is to read, in full: whoever is asked decides on these words.</summary>
    public static Error NeedsAcknowledgement(IReadOnlyList<ProposalNote> warnings) => Error.Conflict("proposal.needs_acknowledgement", string.Join(' ', warnings.Select(warning => warning.Message)));

    public static readonly Error NoRecipient = OnField("proposal.no_recipient", "recipient", "Enter the address the proposal goes to.");

    public static readonly Error NoMessage = OnField("proposal.no_message", "body", "Write the message that goes with the proposal.");

    public static Error SubjectLacksNumber(string number) =>
        OnField("proposal.subject_lacks_number", "subject", $"The subject must contain the proposal number {number}, so that the customer's reply can be found.");

    public static readonly Error BeingSent = Error.Conflict("proposal.being_sent", "This proposal is being sent right now. Check again in a moment.");

    /// <summary>The files of a version that was sent are no longer where they were kept. What was sent cannot be made again: it would be another document.</summary>
    public static readonly Error DocumentGone = Error.Conflict("proposal.document_gone", "The files this version was sent with are no longer there, so it cannot be sent again. Start a new revision.");

    public static readonly Error UnknownFormat = OnField("proposal.unknown_format", "format", "Choose pdf or xlsx.");

    public static readonly Error FileNotFound = OnField("proposal.file_not_found", "fileIds", "One of the files is no longer there. Add it again.");

    /// <summary>The same for the one file of the customer's order, which has a box of its own.</summary>
    public static readonly Error OrderFileNotFound = OnField("proposal.file_not_found", "fileId", "The file is no longer there. Add it again.");

    public static readonly Error FileStays = Error.Conflict("proposal.file_stays", "Only a file that a person put in can be taken away.");

    public static readonly Error TooManyFiles = OnField("proposal.too_many_files", "fileIds", $"One version can have at most {ProposalFile.MaxFilesOfAPerson} files.");

    public static Error OnField(string code, string field, string message) => Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
}
