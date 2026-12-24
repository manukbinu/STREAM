using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// Finds the suppliers an enquiry for items goes to (see <see cref="SupplierResolution"/> for the rule). A supplier counts only if it is active and the person may see it, so
/// what an RFQ offers to send is what the person could be sent to by hand. An item's own manufacturers are asked as suppliers too (docs/adr/0063), but only the ones that can be written to: a
/// manufacturer with no e-mail address of its own or a contact's is not asked itself, by the rule an enquiry's recipients are found by (<see cref="EnquiryPlanner.Recipients"/>). Addresses are read
/// here and go no further: the answer is ids, IDs and names. Many items are resolved with a handful of queries, so a long RFQ costs no more than a short one.
/// </summary>
internal sealed class SupplierResolver(IAdministrationDb db, BranchReach reach)
{
    // What is read of a supplier that may be asked, and of its contacts: the address only decides whether a manufacturer can be written to, and goes no further.
    private sealed record Candidate(long Id, string Code, string Name, string? Email);

    private sealed record ContactEmail(long SupplierId, string? Email);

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

        // The manufacturers of each item: an item that has several is asked of them (those that can be) and of the suppliers that deal in any of them.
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
            .Concat(manufacturerIds)
            .Concat(viaManufacturer.Select(link => link.SupplierId))
            .Concat(viaGroup.Select(link => link.SupplierId))
            .Distinct()
            .ToList();
        var found = supplierIds.Count == 0
            ? new List<Candidate>()
            : await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => supplier.IsActive && supplierIds.Contains(supplier.Id))
                .Select(supplier => new Candidate(supplier.Id, supplier.Code, supplier.Name, supplier.Email))
                .ToListAsync(cancellationToken);
        var usable = found.ToDictionary(supplier => supplier.Id);

        // An item's manufacturer is asked itself only when it can be written to.
        var contactEmails = manufacturerIds.Count == 0
            ? new List<ContactEmail>()
            : await db.SupplierContacts.AsNoTracking()
                .Where(contact => manufacturerIds.Contains(contact.SupplierId) && contact.Email != null)
                .OrderBy(contact => contact.SortOrder).ThenBy(contact => contact.Id)
                .Select(contact => new ContactEmail(contact.SupplierId, contact.Email))
                .ToListAsync(cancellationToken);
        var askable = found
            .Where(supplier => manufacturerIds.Contains(supplier.Id)
                && EnquiryPlanner.Recipients(supplier.Email, contactEmails.Where(contact => contact.SupplierId == supplier.Id).Select(contact => contact.Email)).Count > 0)
            .Select(supplier => supplier.Id)
            .ToHashSet();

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
            var ownMakers = itemMakerIds.Where(askable.Contains);

            // An item listed under a sub group is asked of that group's suppliers and then of its main group's; one listed under a main group, of the latter only.
            var groupId = item.ProductGroupId;
            var mainId = groupId is { } listed && groups.GetValueOrDefault(listed) is { } above ? above : groupId;
            var subGroups = mainId == groupId ? Enumerable.Empty<long>() : SuppliersOf(groupId);
            var mainGroups = SuppliersOf(mainId);

            var supply = SupplierResolution.Resolve(ownMakers, own, manufacturers, subGroups, mainGroups);
            resolved[item.Id] = new ItemSupplierResolution(
                ItemSupplierBasis.Wire(supply.Basis),
                [.. supply.SupplierIds.Select(id => new ItemSupplierDetail(id, usable[id].Code, usable[id].Name)).OrderBy(supplier => supplier.Code, StringComparer.OrdinalIgnoreCase)],
                [.. supply.ManufacturerIds.Order()]);
        }

        return resolved;
    }
}
