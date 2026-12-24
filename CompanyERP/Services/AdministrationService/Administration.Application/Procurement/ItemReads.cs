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
    string? ProductGroupCode,
    string? AdnocMaterialNumber,
    string Name,
    long? ProductGroupId,
    long? UnitId,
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
            // The items that name the manufacturer among their own. The links are read apart from the items: a link of a deleted item stays, and a deleted item is not what is listed.
            var itemsOfManufacturer = db.ItemManufacturers.Where(link => link.ManufacturerId == manufacturer).Select(link => link.ItemId);
            rows = rows.Where(row => itemsOfManufacturer.Contains(row.Id));
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            var codes = db.ItemCustomerCodes.Where(code => !code.IsDeleted);
            var withNumber = ItemNumberSearch.ItemsWithNumber(db.ItemManufacturers, pattern);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || (row.ProductGroupCode != null && EF.Functions.Like(SqlText.Lower(row.ProductGroupCode), pattern, ListSupport.LikeEscape))
                || (row.AdnocMaterialNumber != null && EF.Functions.Like(SqlText.Lower(row.AdnocMaterialNumber), pattern, ListSupport.LikeEscape))
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || withNumber.Contains(row.Id)
                || codes.Any(code => code.ItemId == row.Id && EF.Functions.Like(SqlText.Lower(code.MaterialNumber), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "productgroupcode" => rows.OrderedBy(row => row.ProductGroupCode ?? string.Empty, descending),
            "adnocmaterialnumber" => rows.OrderedBy(row => row.AdnocMaterialNumber ?? string.Empty, descending),
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.NormalizedCode, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.NormalizedCode, descending),
            _ => rows.OrderedBy(row => row.NormalizedCode, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new ItemRow(
                row.Id,
                row.Code,
                row.ProductGroupCode,
                row.AdnocMaterialNumber,
                row.Name,
                row.ProductGroupId,
                row.UnitId,
                row.IsActive,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);

        var groups = await db.GroupsOfAsync(page.Items.Select(item => item.ProductGroupId), cancellationToken);
        var units = await db.UnitCodesAsync(page.Items.Select(item => item.UnitId), cancellationToken);
        var pageIds = page.Items.Select(item => item.Id).ToList();
        var makerLinks = await db.ItemManufacturers.AsNoTracking()
            .Where(link => pageIds.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.ManufacturerId, link.PartNumber })
            .ToListAsync(cancellationToken);
        var makerLabels = await db.ManufacturerLabelsAsync(makerLinks.Select(link => (long?)link.ManufacturerId), cancellationToken);
        var makersOf = makerLinks
            .GroupBy(link => link.ItemId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)[.. group.Select(link => makerLabels.GetValueOrDefault(link.ManufacturerId, string.Empty)).Order(StringComparer.OrdinalIgnoreCase)]);
        var partNumbersOf = makerLinks
            .Where(link => link.PartNumber is not null)
            .GroupBy(link => link.ItemId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(link => link.PartNumber!).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);
        var items = page.Items
            .Select(item => new ItemSummary(
                item.Id,
                item.Code,
                item.ProductGroupCode,
                item.AdnocMaterialNumber,
                item.Name,
                item.ProductGroupId,
                ItemReads.GroupOf(groups, item.ProductGroupId).MainGroup,
                ItemReads.GroupOf(groups, item.ProductGroupId).SubGroup,
                item.UnitId,
                item.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null,
                makersOf.GetValueOrDefault(item.Id, []),
                partNumbersOf.GetValueOrDefault(item.Id, []),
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
        return new NextItemCode(RecordCodes.NextOwn(used));
    }
}

/// <summary>The suppliers an enquiry for the item goes to, by ID and name, and where they were found.</summary>
internal sealed class GetItemSuppliersHandler(IAdministrationDb db, SupplierResolver resolver) : IHandler<GetItemSuppliersQuery, ItemSupplierResolution>
{
    public async Task<Result<ItemSupplierResolution>> HandleAsync(GetItemSuppliersQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Items.AnyAsync(item => item.Id == query.Id, cancellationToken))
        {
            return ItemErrors.NotFound;
        }

        var resolved = await resolver.ResolveAsync([query.Id], cancellationToken);
        return resolved.TryGetValue(query.Id, out var found) ? found : new ItemSupplierResolution(null, [], []);
    }
}

/// <summary>
/// The manufacturers a supplier deals in, for the item window to say what the supplier is approved for: the makes it lists, and, when the supplier is itself a manufacturer, itself first (it sells its own
/// make, which its list never holds). The supplier is one the person names by the ID they have; nothing about it is shown but the manufacturers, which are the company's own list. A supplier the person may
/// not see is not found.
/// </summary>
internal sealed class ListSupplierManufacturersHandler(IAdministrationDb db, BranchReach reach) : IHandler<ListSupplierManufacturersQuery, IReadOnlyList<ManufacturerOption>>
{
    public async Task<Result<IReadOnlyList<ManufacturerOption>>> HandleAsync(ListSupplierManufacturersQuery query, CancellationToken cancellationToken)
    {
        var id = query.SupplierId;
        if (!await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AnyAsync(supplier => supplier.Id == id, cancellationToken))
        {
            return Operations.SupplierErrors.NotFound;
        }

        var dealt = db.SupplierManufacturers.Where(link => link.SupplierId == id).Select(link => link.ManufacturerId);
        var listed = await Manufacturers.Query(db).AsNoTracking()
            .Where(maker => dealt.Contains(maker.Id) && maker.Id != id)
            .OrderBy(maker => maker.NormalizedName).ThenBy(maker => maker.Id)
            .Select(maker => new ManufacturerOption(maker.Id, maker.Code, maker.Name, maker.CountryCode))
            .ToListAsync(cancellationToken);

        var itself = await Manufacturers.Query(db).AsNoTracking()
            .Where(maker => maker.Id == id)
            .Select(maker => new ManufacturerOption(maker.Id, maker.Code, maker.Name, maker.CountryCode))
            .FirstOrDefaultAsync(cancellationToken);
        return itself is null ? listed : [itself, .. listed];
    }
}

internal static class ItemReads
{
    /// <summary>What a supplier is approved for on an item, as it is answered: the manufacturers by label, then local manufacture.</summary>
    public static List<ItemApprovalDetail> ApprovalsOf(IEnumerable<(long? ManufacturerId, string? Remarks)> approvals, IReadOnlyDictionary<long, string> labels) =>
    [
        .. approvals
            .Select(approval => new ItemApprovalDetail(approval.ManufacturerId, approval.ManufacturerId is { } maker ? labels.GetValueOrDefault(maker) : null, approval.Remarks))
            .OrderBy(approval => approval.ManufacturerId is null)
            .ThenBy(approval => approval.Manufacturer, StringComparer.OrdinalIgnoreCase)
            .ThenBy(approval => approval.ManufacturerId),
    ];

    public static ItemGroups GroupOf(IReadOnlyDictionary<long, ItemGroups> groups, long? id) =>
        id is { } known && groups.TryGetValue(known, out var found) ? found : ItemGroups.None;

    public static async Task<ItemDetail> DetailAsync(IAdministrationDb db, BranchReach reach, Item item, uint version, CancellationToken cancellationToken)
    {
        var id = item.Id;

        // Only the customers and suppliers the person may see are shown, and a supplier only by its ID and name. The rows of the item and the customers are read apart: reading a customer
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

        // The supplier named last comes first, whichever window named it (docs/adr/0073): an item can name a hundred. The ones named in one save share its moment, and are in the order of their IDs.
        var links = await db.ItemSuppliers.AsNoTracking()
            .Where(link => link.ItemId == id)
            .Select(link => new { link.Id, link.SupplierId, link.CreatedAt })
            .ToDictionaryAsync(link => link.SupplierId, cancellationToken);
        var linked = links.Keys.ToList();
        var visible = (await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => linked.Contains(supplier.Id))
                .Select(supplier => new { supplier.Id, supplier.Code, supplier.Name, supplier.NormalizedCode })
                .ToListAsync(cancellationToken))
            .OrderByDescending(supplier => links[supplier.Id].CreatedAt)
            .ThenBy(supplier => supplier.NormalizedCode, StringComparer.Ordinal)
            .ToList();

        // What each supplier is approved for here: the manufacturers by label, then local manufacture.
        var linkIds = links.Values.Select(link => link.Id).ToList();
        var approvals = linkIds.Count == 0
            ? []
            : await db.ItemSupplierApprovals.AsNoTracking()
                .Where(approval => linkIds.Contains(approval.ItemSupplierId))
                .Select(approval => new { approval.ItemSupplierId, approval.ManufacturerId, approval.Remarks })
                .ToListAsync(cancellationToken);
        var approvalLabels = await db.ManufacturerLabelsAsync(approvals.Select(approval => approval.ManufacturerId), cancellationToken);
        var suppliers = visible
            .Select(supplier =>
            {
                var linkId = links[supplier.Id].Id;
                var approved = ApprovalsOf(approvals.Where(approval => approval.ItemSupplierId == linkId).Select(approval => (approval.ManufacturerId, approval.Remarks)), approvalLabels);
                return new ItemNamedSupplierDetail(supplier.Id, supplier.Code, supplier.Name, approved);
            })
            .ToList();

        // The manufacturers of the item, named whether or not they are still offered (a manufacturer that an item has is switched off rather than deleted), by label.
        // The links and the names are read apart: "including deleted" applies to a whole query, so joining them would bring back the links that were taken away.
        var manufacturerLinks = await db.ItemManufacturers.AsNoTracking()
            .Where(link => link.ItemId == id)
            .Select(link => new { link.ManufacturerId, link.PartNumber, link.ModelNumber, link.SerialNumber, link.DrawingNumber, link.PositionNumber, link.TagNumber, link.AssemblyNumber })
            .ToListAsync(cancellationToken);
        var manufacturerLabels = await db.ManufacturerLabelsAsync(manufacturerLinks.Select(link => (long?)link.ManufacturerId), cancellationToken);
        var manufacturers = manufacturerLinks
            .Select(link => new ItemManufacturerDetail(
                link.ManufacturerId,
                manufacturerLabels.GetValueOrDefault(link.ManufacturerId, string.Empty),
                link.PartNumber,
                link.ModelNumber,
                link.SerialNumber,
                link.DrawingNumber,
                link.PositionNumber,
                link.TagNumber,
                link.AssemblyNumber))
            .OrderBy(manufacturer => manufacturer.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(manufacturer => manufacturer.Id)
            .ToList();

        var groups = await db.GroupsOfAsync([item.ProductGroupId], cancellationToken);
        var units = await db.UnitCodesAsync([item.UnitId], cancellationToken);

        return new ItemDetail(
            item.Id,
            item.Code,
            item.ProductGroupCode,
            item.AdnocMaterialNumber,
            item.Name,
            item.Specification,
            item.ProductGroupId,
            GroupOf(groups, item.ProductGroupId).MainGroup,
            GroupOf(groups, item.ProductGroupId).SubGroup,
            item.UnitId,
            item.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null,
            manufacturers,
            item.IsActive,
            codes,
            suppliers,
            item.IsDeleted,
            item.CreatedAt,
            item.ModifiedAt,
            version);
    }
}
