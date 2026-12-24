using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A supplier as a row of the list. <c>SupplierCategory</c> is the category's name; the manufacturers of the company are the suppliers of its Manufacturer category.</summary>
public sealed record SupplierSummary(
    long Id,
    string Code,
    string Name,
    string? CountryCode,
    string? Mobile,
    string? TaxNumber,
    long? PaymentScheduleId,
    string? PaymentSchedule,
    long BranchId,
    string BranchName,
    bool IsActive,
    bool IsDeleted,
    uint Version,
    long? SupplierCategoryId = null,
    string? SupplierCategory = null);

public sealed record SupplierBankAccountDetail(
    long Id,
    string AccountName,
    string? AccountNumber,
    string? Iban,
    string BankName,
    string? BankBranch,
    string? SwiftCode,
    string? CurrencyCode,
    string? CountryCode,
    string? EmirateCode,
    string? BankAddress,
    bool IsDefault);

public sealed record SupplierContactDetail(long Id, string Name, string? Number, string? Designation, string? Email);

/// <summary>Terms the supplier has, with their wording, whether or not they are still offered.</summary>
public sealed record SupplierTermsDetail(long Id, string Title, string Body);

public sealed record SupplierFileDetail(long Id, string FileName, string ContentType, long Size);

public sealed record SupplierDocumentDetail(long Id, long DocumentTypeId, string DocumentType, DateOnly? ExpiryDate, SupplierFileDetail File, string? Remarks);

/// <summary>A supplier with everything that belongs to it.</summary>
public sealed record SupplierDetail(
    long Id,
    string Code,
    string Name,
    bool IsActive,
    string? InactiveReason,
    DateOnly ActiveFrom,
    string? TaxNumber,
    string? TradeLicenceNumber,
    string? CountryCode,
    string? EmirateCode,
    long? PaymentScheduleId,
    string? PaymentSchedule,
    string? Location,
    string? PoBox,
    string? Mobile,
    string? Phone,
    string? Email,
    string? Website,
    string? Fax,
    string? Address,
    SupplierFileDetail? Picture,
    IReadOnlyList<SupplierBankAccountDetail> BankAccounts,
    IReadOnlyList<SupplierTermsDetail> Terms,
    IReadOnlyList<SupplierContactDetail> Contacts,
    IReadOnlyList<SupplierDocumentDetail> Documents,
    IReadOnlyList<long> ManufacturerIds,
    IReadOnlyList<long> ProductGroupIds,
    IReadOnlyList<SupplierSupplyDetail> Manufacturers,
    IReadOnlyList<SupplierSupplyDetail> ProductGroups,
    IReadOnlyList<long> ItemIds,
    IReadOnlyList<SupplierItemDetail> Items,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version,
    long? SupplierCategoryId,
    string? SupplierCategory,
    bool IsManufacturer,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<SupplierMadeItemDetail> MadeItems);

/// <summary>
/// An item a manufacturer makes: one of the live items that list the supplier among their manufacturers, with the part number the item's line for it gives. Read from the item's side (the Item
/// window's Manufacturer part numbers tab writes it); nothing is changed through it.
/// </summary>
public sealed record SupplierMadeItemDetail(long Id, string Code, string Name, bool IsActive, string? PartNumber);

/// <summary>
/// A manufacturer or a product group (a main group or a sub group) the supplier deals in, with its name (a group's number and description) whether or not it is still offered, so that
/// the window can name what the supplier already has when it has since been switched off (it cannot be deleted while a supplier deals in it).
/// </summary>
public sealed record SupplierSupplyDetail(long Id, string Name);

/// <summary>
/// An item the supplier is named for: the item names the supplier, which is the same list the item's own window shows, read from the supplier's side. It is told by its ID and name
/// whether or not it is still offered (an item that is switched off is still named); an item that has been deleted is not shown, and is named again if it is brought back.
/// </summary>
public sealed record SupplierItemDetail(long Id, string Code, string Name, bool IsActive, IReadOnlyList<ItemApprovalDetail> Approvals);

/// <summary>
/// A supplier by its ID and name and nothing else, for the suppliers named for an item (docs/adr/0072). The name is null for somebody who works with neither items nor suppliers.
/// </summary>
public sealed record SupplierIdOption(long Id, string Code, string? Name);

/// <param name="Search">Active suppliers whose ID, or name where the person is shown it, contains it.</param>
/// <param name="Ids">These suppliers whatever their status (a form that already holds one asks for it); with no search, only these.</param>
/// <param name="Take">At most this many found by the search, never more than 50.</param>
public sealed record ListSupplierIdOptionsQuery(string? Search = null, IReadOnlyList<long>? Ids = null, int? Take = null) : IQuery<IReadOnlyList<SupplierIdOption>>;

/// <summary>Another supplier with the same TRN or trade licence number. A warning: saving is never refused for it.</summary>
public sealed record SupplierDuplicate(long Id, string Code, string Name, bool SameTaxNumber, bool SameTradeLicenceNumber);

/// <summary>The supplier ID to propose for a new supplier; null when there is no pattern to follow yet.</summary>
public sealed record NextSupplierCode(string? Code);

/// <summary>A row of the bank table. An id is the row it changes; without one it is a new row.</summary>
public sealed record SupplierBankAccountInput
{
    public long? Id { get; init; }

    public string? AccountName { get; init; }

    public string? AccountNumber { get; init; }

    public string? Iban { get; init; }

    public string? BankName { get; init; }

    public string? BankBranch { get; init; }

    public string? SwiftCode { get; init; }

    public string? CurrencyCode { get; init; }

    public string? CountryCode { get; init; }

    public string? EmirateCode { get; init; }

    public string? BankAddress { get; init; }

    public bool IsDefault { get; init; }

    /// <summary>The account as it would be stored, with whether it is the default decided by the caller.</summary>
    public BankAccountDetails ToDetails(bool isDefault) => new BankAccountDetails(
        AccountName ?? string.Empty,
        BankName ?? string.Empty,
        AccountNumber,
        Iban,
        BankBranch,
        SwiftCode,
        CurrencyCode,
        CountryCode,
        EmirateCode,
        BankAddress,
        isDefault).Tidied();
}

/// <summary>A row of the contacts table. An id is the row it changes; without one it is a new row.</summary>
public sealed record SupplierContactInput
{
    public long? Id { get; init; }

    public string? Name { get; init; }

    public string? Number { get; init; }

    public string? Designation { get; init; }

    public string? Email { get; init; }
}

/// <summary>A row of the documents table. The file is one uploaded to <c>supplier-files</c>, or the one the row already has.</summary>
public sealed record SupplierDocumentInput
{
    public long? Id { get; init; }

    public long? DocumentTypeId { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public long? FileId { get; init; }

    public string? Remarks { get; init; }
}

/// <summary>What the form of a supplier sends. The bank accounts, terms, contacts and documents are the whole lists: a row that is left out is removed.</summary>
public record SupplierInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public bool IsActive { get; init; } = true;

    public string? InactiveReason { get; init; }

    public DateOnly? ActiveFrom { get; init; }

    public string? TaxNumber { get; init; }

    public string? TradeLicenceNumber { get; init; }

    public string? CountryCode { get; init; }

    public string? EmirateCode { get; init; }

    public long? PaymentScheduleId { get; init; }

    /// <summary>The supplier category, from <c>GET /operations/supplier-categories/options</c>; left out, the supplier has none.</summary>
    public long? SupplierCategoryId { get; init; }

    public string? Location { get; init; }

    public string? PoBox { get; init; }

    public string? Mobile { get; init; }

    public string? Phone { get; init; }

    public string? Email { get; init; }

    public string? Website { get; init; }

    public string? Fax { get; init; }

    public string? Address { get; init; }

    public long? PictureFileId { get; init; }

    public IReadOnlyList<SupplierBankAccountInput>? BankAccounts { get; init; }

    public IReadOnlyList<long>? TermIds { get; init; }

    public IReadOnlyList<SupplierContactInput>? Contacts { get; init; }

    public IReadOnlyList<SupplierDocumentInput>? Documents { get; init; }

    /// <summary>
    /// The manufacturers the supplier deals in: the makes it sells besides its own. A manufacturer is a supplier of the Manufacturer category (docs/adr/0063) and sells its own make directly, so it is never in
    /// its own list; a new one must be active. Left out (null), the supplier keeps the ones it has, so a client that does not know the list cannot wipe it; an empty list takes them all away.
    /// </summary>
    public IReadOnlyList<long>? ManufacturerIds { get; init; }

    /// <summary>
    /// The other names a manufacturer goes by, how a customer's RFQ finds it ("COMEM S.p.A."): the whole list, left as it is when it is left out (null); an empty list takes them all away. Only a supplier of the
    /// Manufacturer category has any, and no other manufacturer may go by the same name.
    /// </summary>
    public IReadOnlyList<string>? Aliases { get; init; }

    /// <summary>The main groups and sub groups the supplier deals in. Left out (null), the supplier keeps the ones it has; an empty list takes them all away.</summary>
    public IReadOnlyList<long>? ProductGroupIds { get; init; }

    /// <summary>
    /// The items the supplier is named for: the same list as the suppliers named on an item, written from the supplier's side. Left out (null), the supplier keeps the ones it has; an
    /// empty list takes them all away. Changing it changes those items, so it takes the right to change items.
    /// </summary>
    public IReadOnlyList<long>? ItemIds { get; init; }
}

public sealed record UpdateSupplierInput : SupplierInput
{
    public uint? Version { get; init; }
}

public sealed record DeactivateSupplierInput
{
    public string? Reason { get; init; }
}

/// <param name="SupplierCategoryId">Only the suppliers of this category (the Manufacturer category lists the company's manufacturers); left out, every category.</param>
public sealed record ListSuppliersQuery(PageRequest Page, string? Status, string? CountryCode, long? SupplierCategoryId = null) : IQuery<PagedResult<SupplierSummary>>;

public sealed record GetSupplierQuery(long Id, bool IncludeDeleted = false) : IQuery<SupplierDetail>;

public sealed record GetNextSupplierCodeQuery : IQuery<NextSupplierCode>;

/// <param name="ExceptId">The supplier being edited, which is not a duplicate of itself.</param>
public sealed record FindSupplierDuplicatesQuery(string? TaxNumber, string? TradeLicenceNumber, long? ExceptId) : IQuery<IReadOnlyList<SupplierDuplicate>>;

public sealed record CreateSupplierCommand : SupplierInput, ICommand<SupplierDetail>
{
    public CreateSupplierCommand(SupplierInput input)
        : base(input)
    {
    }
}

public sealed record UpdateSupplierCommand : SupplierInput, ICommand<SupplierDetail>
{
    public UpdateSupplierCommand(long id, uint? version, SupplierInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record ActivateSupplierCommand(long Id) : IRequest<SupplierDetail>;

public sealed record DeactivateSupplierCommand(long Id, string? Reason) : IRequest<SupplierDetail>;

public sealed record DeleteSupplierCommand(long Id) : IRequest<Unit>;

public sealed record RestoreSupplierCommand(long Id) : IRequest<SupplierDetail>;

internal static class SupplierErrors
{
    public static readonly Error NotFound = Error.NotFound("supplier.not_found", "The supplier was not found.");

    public static Error CodeTaken() => CommonErrors.ConflictOnField("supplier.code_taken", "code", "Another supplier already has this ID.");

    /// <summary>A supplier named as a manufacturer (on an item, in another supplier's list, or in what a supplier is approved for) is switched off, never deleted or moved to another category.</summary>
    public static readonly Error UsedAsManufacturer = Error.Conflict(
        "supplier.used_as_manufacturer",
        "This supplier is named as a manufacturer (on an item, a deleted item included, among what another supplier deals in, or in what a supplier is approved for). Make it inactive instead of deleting it or changing its category.");

    /// <summary>A supplier that has quoted for an RFQ is switched off, never deleted.</summary>
    public static readonly Error HasQuotation = Error.Conflict(
        "supplier.has_quotation",
        "This supplier has a quotation for an RFQ. Make it inactive instead of deleting it, or delete the quotation first.");

    public static Error OnField(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });

    public static SupplierProfile ToProfile(this SupplierInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.ActiveFrom ?? default,
        input.TaxNumber,
        input.TradeLicenceNumber,
        input.CountryCode,
        input.EmirateCode,
        input.PaymentScheduleId,
        input.Location,
        input.PoBox,
        input.Mobile,
        input.Phone,
        input.Email,
        input.Website,
        input.Fax,
        input.Address,
        input.SupplierCategoryId);
}
