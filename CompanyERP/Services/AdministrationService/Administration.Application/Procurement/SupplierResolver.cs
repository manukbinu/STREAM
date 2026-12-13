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
            .Select(item => new { item.Id, item.ManufacturerId, item.CategoryId })
            .ToListAsync(cancellationToken);
        var named = await db.ItemSuppliers.AsNoTracking()
            .Where(link => wanted.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.SupplierId })
            .ToListAsync(cancellationToken);

        var manufacturerIds = items.Select(item => item.ManufacturerId).OfType<long>().Distinct().ToList();
        var categoryIds = items.Select(item => item.CategoryId).OfType<long>().Distinct().ToList();
        var viaManufacturer = await db.SupplierManufacturers.AsNoTracking()
            .Where(link => manufacturerIds.Contains(link.ManufacturerId))
            .Select(link => new { link.ManufacturerId, link.SupplierId })
            .ToListAsync(cancellationToken);
        var viaCategory = await db.SupplierItemCategories.AsNoTracking()
            .Where(link => categoryIds.Contains(link.ItemCategoryId))
            .Select(link => new { link.ItemCategoryId, link.SupplierId })
            .ToListAsync(cancellationToken);

        var supplierIds = named.Select(link => link.SupplierId)
            .Concat(viaManufacturer.Select(link => link.SupplierId))
            .Concat(viaCategory.Select(link => link.SupplierId))
            .Distinct()
            .ToList();
        var usable = supplierIds.Count == 0
            ? new Dictionary<long, string>()
            : await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => supplier.IsActive && supplierIds.Contains(supplier.Id))
                .Select(supplier => new { supplier.Id, supplier.Code })
                .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Code, cancellationToken);

        var resolved = new Dictionary<long, ItemSupplierResolution>();
        foreach (var item in items)
        {
            var own = named.Where(link => link.ItemId == item.Id).Select(link => link.SupplierId).Where(usable.ContainsKey);
            var manufacturers = item.ManufacturerId is { } manufacturerId
                ? viaManufacturer.Where(link => link.ManufacturerId == manufacturerId).Select(link => link.SupplierId).Where(usable.ContainsKey)
                : Enumerable.Empty<long>();
            var categories = item.CategoryId is { } categoryId
                ? viaCategory.Where(link => link.ItemCategoryId == categoryId).Select(link => link.SupplierId).Where(usable.ContainsKey)
                : Enumerable.Empty<long>();

            var supply = SupplierResolution.Resolve(own, manufacturers, categories);
            resolved[item.Id] = new ItemSupplierResolution(
                supply.Basis switch
                {
                    SupplyBasis.Item => "item",
                    SupplyBasis.Manufacturer => "manufacturer",
                    SupplyBasis.Category => "category",
                    _ => null,
                },
                [.. supply.SupplierIds.Select(id => new ItemSupplierDetail(id, usable[id])).OrderBy(supplier => supplier.Code, StringComparer.OrdinalIgnoreCase)]);
        }

        return resolved;
    }
}
