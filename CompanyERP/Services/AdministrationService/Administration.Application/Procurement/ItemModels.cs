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
    string Name,
    long? ProductGroupId,
    ProductGroupReference? MainGroup,
    ProductGroupReference? SubGroup,
    long? UnitId,
    string? Unit,
    long? ManufacturerId,
    string? Manufacturer,
    string? ManufacturerPartNumber,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>The number a customer calls the item by. The customer is shown by its ID and name; a supplier is only ever shown by its ID.</summary>
public sealed record ItemCustomerCodeDetail(long Id, long CustomerId, string CustomerCode, string CustomerName, string MaterialNumber);

/// <summary>A supplier, by its ID and nothing else: whoever works with items and RFQs sees suppliers only so.</summary>
public sealed record ItemSupplierDetail(long Id, string Code);

/// <summary>
/// The suppliers an enquiry for an item goes to, and where they were found: <c>item</c> (the item names them), <c>manufacturer</c> (the item names none, so the ones that deal
/// in its manufacturer), <c>sub_group</c> (nor does its manufacturer, so the ones that deal in its sub group), <c>main_group</c> (nor does its sub group, so the ones that deal in its
/// main group), or null when nobody was found.
/// </summary>
public sealed record ItemSupplierResolution(string? Basis, IReadOnlyList<ItemSupplierDetail> Suppliers);

/// <summary>An item with everything that belongs to it.</summary>
public sealed record ItemDetail(
    long Id,
    string Code,
    string Name,
    string? Specification,
    long? ProductGroupId,
    ProductGroupReference? MainGroup,
    ProductGroupReference? SubGroup,
    long? UnitId,
    string? Unit,
    long? ManufacturerId,
    string? Manufacturer,
    string? ManufacturerPartNumber,
    bool IsActive,
    IReadOnlyList<ItemCustomerCodeDetail> CustomerCodes,
    IReadOnlyList<ItemSupplierDetail> Suppliers,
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

/// <summary>
/// What the form of an item sends. The customers' numbers and the suppliers are the whole lists: a row that is left out is removed. A list that is left out altogether (null) is
/// left as it is, so a client that does not know a list cannot wipe it; an empty list takes everything away.
/// </summary>
public record ItemInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Specification { get; init; }

    /// <summary>The sub group the item is listed under, or its main group when it has no sub group. A group of the third level is never chosen: those are the items.</summary>
    public long? ProductGroupId { get; init; }

    public long? UnitId { get; init; }

    public long? ManufacturerId { get; init; }

    public string? ManufacturerPartNumber { get; init; }

    public bool IsActive { get; init; } = true;

    public IReadOnlyList<ItemCustomerCodeInput>? CustomerCodes { get; init; }

    public IReadOnlyList<long>? SupplierIds { get; init; }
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

    public static readonly Error InUse = Error.Conflict("item.in_use", "RFQs use this item. Make it inactive instead of deleting it.");

    /// <summary>Two items would have the same part number of one customer, which is how an RFQ line finds its item.</summary>
    public static Error CustomerCodeTaken() =>
        CommonErrors.ConflictOnField("item.customer_code_taken", "customerCodes", "Another item already has one of these customer part numbers.");

    public static ItemProfile ToProfile(this ItemInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.Specification,
        input.ProductGroupId,
        input.UnitId,
        input.ManufacturerId,
        input.ManufacturerPartNumber);
}
