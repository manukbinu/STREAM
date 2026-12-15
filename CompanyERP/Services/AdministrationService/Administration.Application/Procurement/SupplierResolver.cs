using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// Finds the suppliers an enquiry for items goes to (see <see cref="SupplierResolution"/> for the rule). A supplier counts only if it is active and the person may see it, so
/// what an RFQ offers to send is what the person could be sent to by hand. Many items are resolved with a handful of queries, so a long RFQ costs no more than a short one.
/// </summary>
internal sealed class SupplierResolver(IAdministrationDb db, BranchReach reach)
{
    public async Task<IReadOnlyDictionary<long, ItemSupplierResolution>> ResolveAsync(IReadOnlyCollection<long> itemIds, CancellationToken cancellationToken)
    {
        var wanted = itemIds.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, ItemSupplierResolution>();
        }

        var items = await db.Items.AsNoTracking()
            .Where(item => wanted.Contains(item.Id))
            .Select(item => new { item.Id, item.ProductGroupId })
            .ToListAsync(cancellationToken);
        var named = await db.ItemSuppliers.AsNoTracking()
            .Where(link => wanted.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.SupplierId })
            .ToListAsync(cancellationToken);

        // The manufacturers of each item: an item that has several is asked of the suppliers that deal in any of them.
        var itemMakers = await db.ItemManufacturers.AsNoTracking()
            .Where(link => wanted.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.ManufacturerId })
            .ToListAsync(cancellationToken);
        var manufacturerIds = itemMakers.Select(link => link.ManufacturerId).Distinct().ToList();
        var viaManufacturer = await db.SupplierManufacturers.AsNoTracking()
            .Where(link => manufacturerIds.Contains(link.ManufacturerId))
            .Select(link => new { link.ManufacturerId, link.SupplierId })
            .ToListAsync(cancellationToken);

        // The group an item is listed under is a sub group or a main group: a sub group's suppliers are asked first, then its main group's.
        var groupIds = items.Select(item => item.ProductGroupId).OfType<long>().Distinct().ToList();
        var groups = groupIds.Count == 0
            ? new Dictionary<long, long?>()
            : await db.ProductGroups.AsNoTracking()
                .Where(group => groupIds.Contains(group.Id))
                .Select(group => new { group.Id, group.ParentId })
                .ToDictionaryAsync(group => group.Id, group => group.ParentId, cancellationToken);
        var linkedGroupIds = groups.Keys.Concat(groups.Values.OfType<long>()).Distinct().ToList();
        var viaGroup = await db.SupplierProductGroups.AsNoTracking()
            .Where(link => linkedGroupIds.Contains(link.ProductGroupId))
            .Select(link => new { link.ProductGroupId, link.SupplierId })
            .ToListAsync(cancellationToken);

        var supplierIds = named.Select(link => link.SupplierId)
            .Concat(viaManufacturer.Select(link => link.SupplierId))
            .Concat(viaGroup.Select(link => link.SupplierId))
            .Distinct()
            .ToList();
        var usable = supplierIds.Count == 0
            ? new Dictionary<long, string>()
            : await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => supplier.IsActive && supplierIds.Contains(supplier.Id))
                .Select(supplier => new { supplier.Id, supplier.Code })
                .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Code, cancellationToken);

        IEnumerable<long> SuppliersOf(long? groupId) =>
            groupId is { } known ? viaGroup.Where(link => link.ProductGroupId == known).Select(link => link.SupplierId).Where(usable.ContainsKey) : [];

        var resolved = new Dictionary<long, ItemSupplierResolution>();
        foreach (var item in items)
        {
            var own = named.Where(link => link.ItemId == item.Id).Select(link => link.SupplierId).Where(usable.ContainsKey);
            var itemMakerIds = itemMakers.Where(link => link.ItemId == item.Id).Select(link => link.ManufacturerId).ToHashSet();
            var manufacturers = itemMakerIds.Count == 0
                ? Enumerable.Empty<long>()
                : viaManufacturer.Where(link => itemMakerIds.Contains(link.ManufacturerId)).Select(link => link.SupplierId).Where(usable.ContainsKey).Distinct();

            // An item listed under a sub group is asked of that group's suppliers and then of its main group's; one listed under a main group, of the latter only.
            var groupId = item.ProductGroupId;
            var mainId = groupId is { } listed && groups.GetValueOrDefault(listed) is { } above ? above : groupId;
            var subGroups = mainId == groupId ? Enumerable.Empty<long>() : SuppliersOf(groupId);
            var mainGroups = SuppliersOf(mainId);

            var supply = SupplierResolution.Resolve(own, manufacturers, subGroups, mainGroups);
            resolved[item.Id] = new ItemSupplierResolution(
                supply.Basis switch
                {
                    SupplyBasis.Item => "item",
                    SupplyBasis.Manufacturer => "manufacturer",
                    SupplyBasis.SubGroup => "sub_group",
                    SupplyBasis.MainGroup => "main_group",
                    _ => null,
                },
                [.. supply.SupplierIds.Select(id => new ItemSupplierDetail(id, usable[id])).OrderBy(supplier => supplier.Code, StringComparer.OrdinalIgnoreCase)]);
        }

        return resolved;
    }
}
