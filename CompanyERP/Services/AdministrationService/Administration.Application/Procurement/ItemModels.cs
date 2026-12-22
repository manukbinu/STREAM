using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>An item as a row of the list.</summary>
public sealed record ItemSummary(
    long Id,
    string Code,
    string? ProductGroupCode,
    string? AdnocMaterialNumber,
    string Name,
    long? ProductGroupId,
    ProductGroupReference? MainGroup,
    ProductGroupReference? SubGroup,
    long? UnitId,
    string? Unit,
    IReadOnlyList<string> Manufacturers,
    IReadOnlyList<string> PartNumbers,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>The number a customer calls the item by. The customer is shown by its ID and name; a supplier is only ever shown by its ID.</summary>
public sealed record ItemCustomerCodeDetail(long Id, long CustomerId, string CustomerCode, string CustomerName, string MaterialNumber);

/// <summary>A supplier, by its ID and nothing else: whoever works with items and RFQs sees suppliers only so.</summary>
public sealed record ItemSupplierDetail(long Id, string Code);

/// <summary>
/// What a supplier is approved for on an item: one manufacturer's goods (<c>Manufacturer</c> is its label, "29010420 · NORTHWIND CONTROLS CORP."), or, with no manufacturer, the supplier's
/// own make (local manufacture); and what the list that says so remarks about it.
/// </summary>
public sealed record ItemApprovalDetail(long? ManufacturerId, string? Manufacturer, string? Remarks);

/// <summary>A supplier named for the item, by its ID and nothing else, with what it is approved for on the item.</summary>
public sealed record ItemNamedSupplierDetail(long Id, string Code, IReadOnlyList<ItemApprovalDetail> Approvals);

/// <summary>
/// A manufacturer the item may come from, by its label ("29010420 · NORTHWIND CONTROLS CORP.") whether or not it is still offered, so that the window can name what the item has, with the
/// numbers that manufacturer knows the item by (each may be empty). <c>Id</c> is the manufacturer's.
/// </summary>
public sealed record ItemManufacturerDetail(
    long Id,
    string Name,
    string? PartNumber,
    string? ModelNumber,
    string? SerialNumber,
    string? DrawingNumber,
    string? PositionNumber,
    string? TagNumber,
    string? AssemblyNumber);

/// <summary>
/// The suppliers an enquiry for an item goes to, and where they were found: <c>item</c> (the item names them), <c>manufacturer</c> (the item names none, so the ones that deal in its manufacturers),
/// <c>manufacturer_self</c> (nor do any deal in them, so only the item's own manufacturers, which sell their own make), <c>sub_group</c> (nor can any of those be asked, so the ones that deal in its
/// sub group), <c>main_group</c> (nor does its sub group, so the ones that deal in its main group), or null when nobody was found. The item's own manufacturers that can be written to are asked beside the
/// first two levels; <c>ManufacturerSupplierIds</c> says which of <c>Suppliers</c> they are (ids only: whoever may ask for this sees a supplier by its ID alone).
/// </summary>
public sealed record ItemSupplierResolution(string? Basis, IReadOnlyList<ItemSupplierDetail> Suppliers, IReadOnlyList<long> ManufacturerSupplierIds);

/// <summary>The words by which an answer says where the suppliers of an item were found (<see cref="ItemSupplierResolution.Basis"/>, and the basis of a supplier on an RFQ's enquiry plan).</summary>
internal static class ItemSupplierBasis
{
    public const string Item = "item";
    public const string Manufacturer = "manufacturer";
    public const string ManufacturerSelf = "manufacturer_self";
    public const string SubGroup = "sub_group";
    public const string MainGroup = "main_group";

    public static string? Wire(SupplyBasis? basis) => basis switch
    {
        SupplyBasis.Item => Item,
        SupplyBasis.Manufacturer => Manufacturer,
        SupplyBasis.ManufacturerSelf => ManufacturerSelf,
        SupplyBasis.SubGroup => SubGroup,
        SupplyBasis.MainGroup => MainGroup,
        _ => null,
    };
}

/// <summary>An item with everything that belongs to it.</summary>
public sealed record ItemDetail(
    long Id,
    string Code,
    string? ProductGroupCode,
    string? AdnocMaterialNumber,
    string Name,
    string? Specification,
    long? ProductGroupId,
    ProductGroupReference? MainGroup,
    ProductGroupReference? SubGroup,
    long? UnitId,
    string? Unit,
    IReadOnlyList<ItemManufacturerDetail> Manufacturers,
    bool IsActive,
    IReadOnlyList<ItemCustomerCodeDetail> CustomerCodes,
    IReadOnlyList<ItemNamedSupplierDetail> Suppliers,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version);

/// <summary>The item ID to propose for a new item; null when there is no pattern to follow yet.</summary>
public sealed record NextItemCode(string? Code);

/// <summary>A row of the table of customers' numbers.</summary>
public sealed record ItemCustomerCodeInput
{
    public long? CustomerId { get; init; }

    public string? MaterialNumber { get; init; }
}

/// <summary>A manufacturer of the item, and the numbers that manufacturer knows it by (each empty when there is none).</summary>
public sealed record ItemManufacturerInput
{
    public long? ManufacturerId { get; init; }

    public string? PartNumber { get; init; }

    public string? ModelNumber { get; init; }

    public string? SerialNumber { get; init; }

    public string? DrawingNumber { get; init; }

    public string? PositionNumber { get; init; }

    public string? TagNumber { get; init; }

    public string? AssemblyNumber { get; init; }

    internal ItemNumbers ToNumbers() => new(PartNumber, ModelNumber, SerialNumber, DrawingNumber, PositionNumber, TagNumber, AssemblyNumber);
}

/// <summary>One of the things a supplier is approved for on an item: a manufacturer, or, with none (null), local manufacture.</summary>
public sealed record ItemApprovalInput
{
    public long? ManufacturerId { get; init; }

    public string? Remarks { get; init; }
}

/// <summary>A supplier named for the item, with what it is approved for there. Approvals left out (null) leave the supplier's as they are; a list is the whole list (empty takes them all away).</summary>
public sealed record ItemSupplierInput
{
    public long? SupplierId { get; init; }

    public IReadOnlyList<ItemApprovalInput>? Approvals { get; init; }
}

/// <summary>
/// What the form of an item sends. The customers' numbers, the manufacturers and the suppliers are the whole lists: a row that is left out is removed. A list that is left out altogether (null) is
/// left as it is, so a client that does not know a list cannot wipe it; an empty list takes everything away.
/// </summary>
public record ItemInput
{
    public string? Code { get; init; }

    /// <summary>The product group ID the customer's list gave the item. Not the item ID.</summary>
    public string? ProductGroupCode { get; init; }

    /// <summary>ADNOC's material number for the item, as typed.</summary>
    public string? AdnocMaterialNumber { get; init; }

    public string? Name { get; init; }

    public string? Specification { get; init; }

    /// <summary>The sub group the item is listed under, or its main group when it has no sub group. A group of the third level is never chosen: those are the items.</summary>
    public long? ProductGroupId { get; init; }

    public long? UnitId { get; init; }

    /// <summary>
    /// The manufacturers the item may come from, each with the numbers it knows the item by: the whole list, left as it is when it is left out (null); an empty list takes them all away. An
    /// approved vendor list names several for most items. A manufacturer is listed once.
    /// </summary>
    public IReadOnlyList<ItemManufacturerInput>? Manufacturers { get; init; }

    public bool IsActive { get; init; } = true;

    public IReadOnlyList<ItemCustomerCodeInput>? CustomerCodes { get; init; }

    public IReadOnlyList<long>? SupplierIds { get; init; }

    /// <summary>
    /// The suppliers named for the item with what each is approved for: the whole list, left as it is when it is left out (null). When it is sent it is what counts and
    /// <see cref="SupplierIds"/> is not looked at; a client that does not know it sends <see cref="SupplierIds"/> and leaves the approvals as they are.
    /// </summary>
    public IReadOnlyList<ItemSupplierInput>? Suppliers { get; init; }
}

public sealed record UpdateItemInput : ItemInput
{
    public uint? Version { get; init; }
}

/// <param name="ProductGroupId">A sub group: its items. A main group: its items and those of its sub groups.</param>
public sealed record ListItemsQuery(PageRequest Page, string? Status, long? ProductGroupId, long? ManufacturerId) : IQuery<PagedResult<ItemSummary>>;

public sealed record GetItemQuery(long Id, bool IncludeDeleted = false) : IQuery<ItemDetail>;

public sealed record GetNextItemCodeQuery : IQuery<NextItemCode>;

public sealed record GetItemSuppliersQuery(long Id) : IQuery<ItemSupplierResolution>;

/// <summary>
/// The manufacturers a supplier deals in, for the item window to choose what the supplier is approved for: the makes it lists and, when the supplier is itself a manufacturer, its own. The supplier
/// is named by the ID the caller already has, never shown.
/// </summary>
public sealed record ListSupplierManufacturersQuery(long SupplierId) : IQuery<IReadOnlyList<ManufacturerOption>>;

public sealed record CreateItemCommand : ItemInput, ICommand<ItemDetail>
{
    public CreateItemCommand(ItemInput input)
        : base(input)
    {
    }
}

public sealed record UpdateItemCommand : ItemInput, ICommand<ItemDetail>
{
    public UpdateItemCommand(long id, uint? version, ItemInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetItemActiveCommand(long Id, bool Active) : IRequest<ItemDetail>;

public sealed record DeleteItemCommand(long Id) : IRequest<Unit>;

public sealed record RestoreItemCommand(long Id) : IRequest<ItemDetail>;

internal static class ItemErrors
{
    public static readonly Error NotFound = Error.NotFound("item.not_found", "The item was not found.");

    public static Error CodeTaken() => CommonErrors.ConflictOnField("item.code_taken", "code", "Another item already has this ID.");

    public static readonly Error InUse = Error.Conflict("item.in_use", "RFQs or supplier quotations use this item. Make it inactive instead of deleting it.");

    /// <summary>Two items would have the same part number of one customer, which is how an RFQ line finds its item.</summary>
    public static Error CustomerCodeTaken() =>
        CommonErrors.ConflictOnField("item.customer_code_taken", "customerCodes", "Another item already has one of these customer part numbers.");

    public static ItemProfile ToProfile(this ItemInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.Specification,
        input.ProductGroupId,
        input.UnitId,
        input.ProductGroupCode,
        input.AdnocMaterialNumber);
}
