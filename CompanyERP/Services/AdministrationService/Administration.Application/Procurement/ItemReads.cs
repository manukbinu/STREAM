using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

internal sealed record ItemRow(
    long Id,
    string Code,
    string Name,
    long? ProductGroupId,
    long? UnitId,
    long? ManufacturerId,
    string? ManufacturerPartNumber,
    bool IsActive,
    bool IsDeleted,
    uint Version);

internal sealed class ListItemsHandler(IAdministrationDb db) : IHandler<ListItemsQuery, PagedResult<ItemSummary>>
{
    public async Task<Result<PagedResult<ItemSummary>>> HandleAsync(ListItemsQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ItemsIncludingDeleted() : db.Items).AsNoTracking();
        rows = status switch
        {
            StatusFilter.Active => rows.Where(row => row.IsActive),
            StatusFilter.Inactive => rows.Where(row => !row.IsActive),
            StatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (query.ProductGroupId is { } group)
        {
            // A main group holds the items of its sub groups too. The sub groups are read apart, with the deleted ones: lifting the deletion filter inside this query would lift it for the items.
            var subIds = await db.ProductGroupsIncludingDeleted().AsNoTracking()
                .Where(sub => sub.ParentId == group)
                .Select(sub => sub.Id)
                .ToListAsync(cancellationToken);
            rows = rows.Where(row => row.ProductGroupId == group || (row.ProductGroupId != null && subIds.Contains(row.ProductGroupId.Value)));
        }

        if (query.ManufacturerId is { } manufacturer)
        {
            rows = rows.Where(row => row.ManufacturerId == manufacturer);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            var codes = db.ItemCustomerCodes.Where(code => !code.IsDeleted);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || (row.ManufacturerPartNumber != null && EF.Functions.Like(SqlText.Lower(row.ManufacturerPartNumber), pattern, ListSupport.LikeEscape))
                || codes.Any(code => code.ItemId == row.Id && EF.Functions.Like(SqlText.Lower(code.MaterialNumber), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "manufacturerpartnumber" => rows.OrderedBy(row => row.ManufacturerPartNumber ?? string.Empty, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            _ => rows.OrderedBy(row => row.NormalizedCode, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new ItemRow(
                row.Id,
                row.Code,
                row.Name,
                row.ProductGroupId,
                row.UnitId,
                row.ManufacturerId,
                row.ManufacturerPartNumber,
                row.IsActive,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);

        var groups = await db.GroupsOfAsync(page.Items.Select(item => item.ProductGroupId), cancellationToken);
        var units = await db.UnitCodesAsync(page.Items.Select(item => item.UnitId), cancellationToken);
        var manufacturers = await db.ManufacturerNamesAsync(page.Items.Select(item => item.ManufacturerId), cancellationToken);
        var items = page.Items
            .Select(item => new ItemSummary(
                item.Id,
                item.Code,
                item.Name,
                item.ProductGroupId,
                ItemReads.GroupOf(groups, item.ProductGroupId).MainGroup,
                ItemReads.GroupOf(groups, item.ProductGroupId).SubGroup,
                item.UnitId,
                item.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null,
                item.ManufacturerId,
                item.ManufacturerId is { } manufacturerId ? manufacturers.GetValueOrDefault(manufacturerId) : null,
                item.ManufacturerPartNumber,
                item.IsActive,
                item.IsDeleted,
                item.Version))
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetItemHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetItemQuery, ItemDetail>
{
    public async Task<Result<ItemDetail>> HandleAsync(GetItemQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ItemsIncludingDeleted() : db.Items).AsNoTracking();
        var item = await rows.FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (item is null)
        {
            return ItemErrors.NotFound;
        }

        var version = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => EF.Property<uint>(candidate, OperationsReads.VersionColumn))
            .FirstAsync(cancellationToken);
        return await ItemReads.DetailAsync(db, reach, item, version, cancellationToken);
    }
}

/// <summary>
/// The ID to propose for a new item. It looks at every ID the company has used, deleted ones included, so that the proposal does not collide with an item that has gone.
/// </summary>
internal sealed class GetNextItemCodeHandler(IAdministrationDb db) : IHandler<GetNextItemCodeQuery, NextItemCode>
{
    public async Task<Result<NextItemCode>> HandleAsync(GetNextItemCodeQuery query, CancellationToken cancellationToken)
    {
        var used = await db.ItemsIncludingDeleted().AsNoTracking()
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => item.Code)
            .ToListAsync(cancellationToken);
        return new NextItemCode(RecordCodes.Next(used));
    }
}

/// <summary>The suppliers an enquiry for the item goes to, by ID only, and where they were found.</summary>
internal sealed class GetItemSuppliersHandler(IAdministrationDb db, SupplierResolver resolver) : IHandler<GetItemSuppliersQuery, ItemSupplierResolution>
{
    public async Task<Result<ItemSupplierResolution>> HandleAsync(GetItemSuppliersQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Items.AnyAsync(item => item.Id == query.Id, cancellationToken))
        {
            return ItemErrors.NotFound;
        }

        var resolved = await resolver.ResolveAsync([query.Id], cancellationToken);
        return resolved.TryGetValue(query.Id, out var found) ? found : new ItemSupplierResolution(null, []);
    }
}

internal static class ItemReads
{
    public static ItemGroups GroupOf(IReadOnlyDictionary<long, ItemGroups> groups, long? id) =>
        id is { } known && groups.TryGetValue(known, out var found) ? found : ItemGroups.None;

    public static async Task<ItemDetail> DetailAsync(IAdministrationDb db, BranchReach reach, Item item, uint version, CancellationToken cancellationToken)
    {
        var id = item.Id;

        // Only the customers and suppliers the person may see are shown, and a supplier only by its ID. The rows of the item and the customers are read apart: reading a customer
        // whose branch or deletion does not matter lifts the platform's filters for a whole query, so a join would bring back the rows that were taken away from the item.
        var held = await db.ItemCustomerCodes.AsNoTracking().Where(code => code.ItemId == id).ToListAsync(cancellationToken);
        var customerIds = held.Select(code => code.CustomerId).Distinct().ToList();
        var customers = await (await reach.VisibleAsync<Customer>(true, cancellationToken)).AsNoTracking()
            .Where(customer => customerIds.Contains(customer.Id))
            .Select(customer => new { customer.Id, customer.Code, customer.Name })
            .ToDictionaryAsync(customer => customer.Id, cancellationToken);
        var codes = held
            .Where(code => customers.ContainsKey(code.CustomerId))
            .Select(code => new ItemCustomerCodeDetail(code.Id, code.CustomerId, customers[code.CustomerId].Code, customers[code.CustomerId].Name, code.MaterialNumber))
            .OrderBy(code => code.CustomerCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(code => code.MaterialNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var linked = await db.ItemSuppliers.AsNoTracking().Where(link => link.ItemId == id).Select(link => link.SupplierId).ToListAsync(cancellationToken);
        var suppliers = (await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => linked.Contains(supplier.Id))
                .Select(supplier => new { supplier.Id, supplier.Code, supplier.NormalizedCode })
                .ToListAsync(cancellationToken))
            .OrderBy(supplier => supplier.NormalizedCode, StringComparer.Ordinal)
            .Select(supplier => new ItemSupplierDetail(supplier.Id, supplier.Code))
            .ToList();

        var groups = await db.GroupsOfAsync([item.ProductGroupId], cancellationToken);
        var units = await db.UnitCodesAsync([item.UnitId], cancellationToken);
        var manufacturers = await db.ManufacturerNamesAsync([item.ManufacturerId], cancellationToken);

        return new ItemDetail(
            item.Id,
            item.Code,
            item.Name,
            item.Specification,
            item.ProductGroupId,
            GroupOf(groups, item.ProductGroupId).MainGroup,
            GroupOf(groups, item.ProductGroupId).SubGroup,
            item.UnitId,
            item.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null,
            item.ManufacturerId,
            item.ManufacturerId is { } manufacturerId ? manufacturers.GetValueOrDefault(manufacturerId) : null,
            item.ManufacturerPartNumber,
            item.IsActive,
            codes,
            suppliers,
            item.IsDeleted,
            item.CreatedAt,
            item.ModifiedAt,
            version);
    }
}
