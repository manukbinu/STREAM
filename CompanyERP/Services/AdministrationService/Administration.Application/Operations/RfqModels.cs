using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>An RFQ as a row of the list. A customer is shown by its ID and name.</summary>
/// <param name="Status">One of <c>draft</c>, <c>submitted</c> (waiting for approval), <c>returned</c>, <c>approved</c>, <c>sent</c>.</param>
public sealed record RfqSummary(
    long Id,
    string Number,
    string Status,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    DateOnly? RfqDate,
    string? Title,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    int LineCount,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>A certificate a line asks for, as the screens name it (docs/adr/0065). Its description and remarks are not part of an RFQ: the certificate's own record holds them.</summary>
public sealed record RfqLineCertificateDetail(long Id, string Code, string Name);

/// <summary>A supplier as an RFQ and its quotations show it: its ID and its name, and nothing else of it: no address, telephone number or contact (docs/adr/0068).</summary>
public sealed record RfqSupplierDetail(long Id, string Code, string Name)
{
    /// <summary>"SED-V921 · COMEM S.p.A.": the one form a supplier is written in where a single text is wanted.</summary>
    internal string Label => ManufacturerLabel.Of(Code, Name);
}

/// <summary>
/// The suppliers an enquiry for a line's item goes to, and where they were found (<see cref="ItemSupplierResolution"/> says how). It is what the item's own window is told, with the names of the suppliers
/// beside their IDs: an RFQ shows both, the Item window only the ID.
/// </summary>
public sealed record RfqLineSupply(string? Basis, IReadOnlyList<RfqSupplierDetail> Suppliers, IReadOnlyList<long> ManufacturerSupplierIds);

/// <summary>One line of an RFQ as the window shows it: what the customer asked for, the item it has been matched to (if it has), and the suppliers that item is asked of.</summary>
/// <param name="LineNumber">Its place among the lines, from 1.</param>
/// <param name="Suppliers">The suppliers an enquiry for the line's item goes to, by their IDs and names; null when the line has no item yet.</param>
/// <param name="ManufacturerId">
/// Only for a line that has no item yet: the company's own manufacturer that goes by the name the line gives (its own name or another name of it, compared exactly, among those switched on), so that the
/// item made for the line can start with it. Null when the line has an item, names no manufacturer, or the name finds none (nothing is guessed).
/// </param>
public sealed record RfqLineDetail(
    long Id,
    int LineNumber,
    string? CustomerLineReference,
    long? ItemId,
    string? ItemCode,
    string? ItemName,
    string? CustomerMaterialNumber,
    string Description,
    decimal Quantity,
    long? UnitId,
    string? UnitCode,
    string? UnitName,
    DateOnly? RequiredDate,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    IReadOnlyList<RfqLineExtra> Details,
    RfqLineSupply? Suppliers,
    IReadOnlyList<RfqLineCertificateDetail> Certificates,
    long? ManufacturerId = null);

public sealed record RfqFileDetail(long Id, string FileName, string ContentType, long Size);

/// <summary>An RFQ with everything that belongs to it.</summary>
/// <param name="IsChangeable">Whether it can be changed and deleted now: only while it is a draft or has been returned.</param>
/// <param name="ApproverRoleName">The role whose members approve it, as it was when it was submitted; null for one that never was.</param>
/// <param name="ReturnReason">Why the approver sent it back; null unless it was returned.</param>
/// <param name="StatusChangedAt">When it last changed where it stands, and by whom (<paramref name="StatusChangedByName"/>); null for a draft that never has.</param>
/// <param name="CanApprove">Whether the person asking may approve or return it now: it is waiting, and they hold the role that approves it.</param>
/// <param name="SubmitProblems">What is still missing before it can be submitted, in words to act on; empty when it is ready or cannot be changed.</param>
/// <param name="Import">How the RFQ was made from the customer's files, with what the reading had to say about it; null for an RFQ that was typed.</param>
/// <param name="Bid">What the company answers the customer's bid sheet with (the Technical details and Bidder ICV tabs): kept apart from the RFQ, with a version of its own, and open to change in every status
/// (docs/adr/0059). The principal's part is never here: it is read by whoever holds the right to it, from its own address.</param>
public sealed record RfqDetail(
    long Id,
    string Number,
    string Status,
    bool IsChangeable,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    DateOnly? RfqDate,
    string? Title,
    string? BuyerName,
    string? BuyerEmail,
    string? Currency,
    string? Incoterm,
    string? IncotermPlace,
    string? ShipTo,
    string? Remarks,
    string CreatedByName,
    string? ApproverRoleName,
    string? ReturnReason,
    DateTimeOffset? StatusChangedAt,
    string? StatusChangedByName,
    bool CanApprove,
    IReadOnlyList<string> SubmitProblems,
    IReadOnlyList<RfqLineDetail> Lines,
    IReadOnlyList<RfqFileDetail> Files,
    RfqImportDetail? Import,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version,
    RfqBidDetail Bid,
    long? RfqTypeId = null,
    string? RfqTypeName = null);

/// <summary>
/// An item to be made for a line that has none, when the RFQ is saved: the ID and name to give it (the ID may be left out, and the next one the company's items follow is given), and the main group or sub group it is listed under and who makes it. Its specification, unit of
/// measure and manufacturer's part number are the line's own, and the customer's material number on the line is remembered on it.
/// </summary>
public sealed record NewRfqItemInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public long? ProductGroupId { get; init; }

    public long? ManufacturerId { get; init; }
}

/// <summary>A row of the lines table. An id is the row it changes; without one it is a new row. A line names an existing item, or asks for a new one, or has none yet.</summary>
public sealed record RfqLineInput
{
    public long? Id { get; init; }

    public string? CustomerLineReference { get; init; }

    public long? ItemId { get; init; }

    public NewRfqItemInput? NewItem { get; init; }

    public string? CustomerMaterialNumber { get; init; }

    public string? Description { get; init; }

    public decimal? Quantity { get; init; }

    public long? UnitId { get; init; }

    public DateOnly? RequiredDate { get; init; }

    public string? Specification { get; init; }

    public string? ManufacturerName { get; init; }

    public string? PartNumber { get; init; }

    public IReadOnlyList<RfqLineExtra>? Details { get; init; }

    /// <summary>The product certificates the supplier is asked for with this line (docs/adr/0065). Left out, the line keeps the ones it has; an empty list asks for none.</summary>
    public IReadOnlyList<long>? CertificateIds { get; init; }

    /// <summary>The line as it would be kept, with the item it ends up naming decided by the caller.</summary>
    public RfqLineProfile ToProfile(long? itemId) => new(
        Description ?? string.Empty,
        Quantity ?? 0,
        CustomerLineReference,
        itemId,
        CustomerMaterialNumber,
        UnitId,
        RequiredDate,
        Specification,
        ManufacturerName,
        PartNumber,
        Details);
}

/// <summary>
/// What the form of an RFQ sends. The lines and the files are the whole lists: a row that is left out is removed. A list that is left out altogether (null) is left as it is, so a
/// client that does not know a list cannot wipe it; an empty list takes everything away. The RFQ's number is given when it is made and is never sent.
/// </summary>
public record RfqInput
{
    public long? CustomerId { get; init; }

    public string? CustomerRfqNumber { get; init; }

    public DateOnly? RfqDate { get; init; }

    public string? Title { get; init; }

    /// <summary>The RFQ type, from <c>GET /operations/rfq-types/options</c>; left out, the RFQ has none.</summary>
    public long? RfqTypeId { get; init; }

    public string? BuyerName { get; init; }

    public string? BuyerEmail { get; init; }

    public string? Currency { get; init; }

    public string? Incoterm { get; init; }

    public string? IncotermPlace { get; init; }

    public string? ShipTo { get; init; }

    public string? Remarks { get; init; }

    public IReadOnlyList<RfqLineInput>? Lines { get; init; }

    /// <summary>The ids of the RFQ's files: the ones it has, and the ones just uploaded to <c>rfq-files</c>.</summary>
    public IReadOnlyList<long>? FileIds { get; init; }
}

public sealed record UpdateRfqInput : RfqInput
{
    public uint? Version { get; init; }
}

/// <param name="Status">All (not deleted) when blank; one of the statuses of <see cref="RfqSummary"/>; or <c>deleted</c>.</param>
public sealed record ListRfqsQuery(PageRequest Page, string? Status, long? CustomerId) : IQuery<PagedResult<RfqSummary>>;

public sealed record GetRfqQuery(long Id, bool IncludeDeleted = false) : IQuery<RfqDetail>;

/// <summary>The suppliers an enquiry for a line goes to, by ID and name, for one whose item or manufacturer has just been chosen and not saved.</summary>
/// <param name="ManufacturerName">The manufacturer the line names, as the customer's document writes it.</param>
/// <param name="ManufacturerNumber">What the line's "Manufacturer number" detail says.</param>
public sealed record GetRfqItemSuppliersQuery(long ItemId, string? ManufacturerName = null, string? ManufacturerNumber = null) : IQuery<RfqLineSupply>;

public sealed record CreateRfqCommand : RfqInput, ICommand<RfqDetail>
{
    public CreateRfqCommand(RfqInput input)
        : base(input)
    {
    }
}

public sealed record UpdateRfqCommand : RfqInput, ICommand<RfqDetail>
{
    public UpdateRfqCommand(long id, uint? version, RfqInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record DeleteRfqCommand(long Id) : IRequest<Unit>;

public sealed record RestoreRfqCommand(long Id) : IRequest<RfqDetail>;

internal static class RfqErrorsOf
{
    public static readonly Error NotFound = Error.NotFound("rfq.not_found", "The RFQ was not found.");

    public static Error OnField(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>The status the way the application reads it: lower case.</summary>
    public static string Wire(RfqStatus status) => status.ToString().ToLowerInvariant();

    public static RfqProfile ToProfile(this RfqInput input) => new(
        input.CustomerId ?? 0,
        input.CustomerRfqNumber,
        input.RfqDate,
        input.Title,
        input.BuyerName,
        input.BuyerEmail,
        input.Currency,
        input.Incoterm,
        input.IncotermPlace,
        input.ShipTo,
        input.Remarks,
        input.RfqTypeId);
}

public sealed record SubmitRfqInput
{
    /// <summary>The version of the RFQ the person looked at: what is handed on is what they saw.</summary>
    public uint? Version { get; init; }
}

public sealed record ReturnRfqInput
{
    public string? Reason { get; init; }
}

public sealed record SubmitRfqCommand(long Id, uint? Version) : IRequest<RfqDetail>;

public sealed record ApproveRfqCommand(long Id) : IRequest<RfqDetail>;

public sealed record ReturnRfqCommand(long Id, string? Reason) : IRequest<RfqDetail>;
