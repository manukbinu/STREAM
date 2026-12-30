using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>A line of an RFQ that names an item: who is asked follows what the customer's document says of the manufacturer (docs/adr/0075).</summary>
/// <param name="Key">What the answer is kept by: the line's id.</param>
internal sealed record LineToSupply(long Key, long ItemId, string? ManufacturerName, IReadOnlyList<RfqLineExtra>? Details);

/// <summary>
/// Finds the suppliers an enquiry goes to (see <see cref="SupplierResolution"/> for the rule), for items and for the lines of an RFQ. A supplier counts only if it is active and the person may see it, so
/// what an RFQ offers to send is what the person could be sent to by hand. A manufacturer is asked itself too (docs/adr/0063), but only one that can be written to: a manufacturer with no e-mail address of
/// its own or a contact's is not, by the rule an enquiry's recipients are found by (<see cref="EnquiryPlanner.Recipients"/>). Addresses are read here and go no further: the answer is ids, IDs and names.
/// Many are resolved with a handful of queries, so a long RFQ costs no more than a short one.
/// </summary>
internal sealed class SupplierResolver(IAdministrationDb db, BranchReach reach)
{
    // What is read of a supplier that may be asked, and of its contacts: the address only decides whether a manufacturer can be written to, and goes no further.
    private sealed record Candidate(long Id, string Code, string Name, string? Email);

    private sealed record ContactEmail(long SupplierId, string? Email);

    /// <summary>Who these items are asked of, by item: their own manufacturers, whoever deals in those, and the suppliers they name.</summary>
    public Task<IReadOnlyDictionary<long, ItemSupplierResolution>> ResolveAsync(IReadOnlyCollection<long> itemIds, CancellationToken cancellationToken) =>
        ResolveLinesAsync([.. itemIds.Distinct().Select(id => new LineToSupply(id, id, null, null))], cancellationToken);

    /// <summary>
    /// Who these lines are asked of, by the key of the line. A line whose document names a manufacturer the company has is asked of that one and whoever deals in it, whatever other manufacturers its item
    /// has; one whose document names a supplier that is no manufacturer, of that supplier; and any other as its item is. The suppliers the item names are always asked beside them.
    /// </summary>
    public async Task<IReadOnlyDictionary<long, ItemSupplierResolution>> ResolveLinesAsync(IReadOnlyCollection<LineToSupply> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return new Dictionary<long, ItemSupplierResolution>();
        }

        var wanted = lines.Select(line => line.ItemId).Distinct().ToList();
        var items = (await db.Items.AsNoTracking().Where(item => wanted.Contains(item.Id)).Select(item => item.Id).ToListAsync(cancellationToken)).ToHashSet();
        var named = await db.ItemSuppliers.AsNoTracking()
            .Where(link => wanted.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.SupplierId })
            .ToListAsync(cancellationToken);
        var itemMakers = await db.ItemManufacturers.AsNoTracking()
            .Where(link => wanted.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.ManufacturerId })
            .ToListAsync(cancellationToken);

        // One that is switched off is still the one the document names: it is not asked itself, and the item's other manufacturers do not take its place.
        var lookup = await ManufacturerLookup.CreateAsync(db, lines.Select(line => (line.ManufacturerName, line.Details)), activeOnly: false, cancellationToken);
        var documentSuppliers = await DocumentSuppliersAsync(lines, lookup, cancellationToken);
        var makersOf = lines.ToDictionary(
            line => line.Key,
            line => lookup.Single(line.ManufacturerName, line.Details) is { } maker ? [maker]
                : documentSuppliers.ContainsKey(line.Key) ? []
                : itemMakers.Where(link => link.ItemId == line.ItemId).Select(link => link.ManufacturerId).ToHashSet());

        var manufacturerIds = makersOf.Values.SelectMany(ids => ids).Distinct().ToList();
        var viaManufacturer = await db.SupplierManufacturers.AsNoTracking()
            .Where(link => manufacturerIds.Contains(link.ManufacturerId))
            .Select(link => new { link.ManufacturerId, link.SupplierId })
            .ToListAsync(cancellationToken);

        var supplierIds = named.Select(link => link.SupplierId)
            .Concat(manufacturerIds)
            .Concat(viaManufacturer.Select(link => link.SupplierId))
            .Concat(documentSuppliers.Values)
            .Distinct()
            .ToList();
        var found = supplierIds.Count == 0
            ? new List<Candidate>()
            : await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
                .Where(supplier => supplier.IsActive && supplierIds.Contains(supplier.Id))
                .Select(supplier => new Candidate(supplier.Id, supplier.Code, supplier.Name, supplier.Email))
                .ToListAsync(cancellationToken);
        var usable = found.ToDictionary(supplier => supplier.Id);

        // A manufacturer is asked itself only when it can be written to.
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

        var resolved = new Dictionary<long, ItemSupplierResolution>();
        foreach (var line in lines.Where(line => items.Contains(line.ItemId)))
        {
            var makers = makersOf[line.Key];
            var supply = SupplierResolution.Resolve(
                makers.Where(askable.Contains),
                documentSuppliers.TryGetValue(line.Key, out var document) && usable.ContainsKey(document) ? [document] : [],
                named.Where(link => link.ItemId == line.ItemId).Select(link => link.SupplierId).Where(usable.ContainsKey),
                viaManufacturer.Where(link => makers.Contains(link.ManufacturerId)).Select(link => link.SupplierId).Where(usable.ContainsKey));
            resolved[line.Key] = new ItemSupplierResolution(
                ItemSupplierBasis.Wire(supply.Basis),
                [.. supply.SupplierIds.Select(id => new ItemSupplierDetail(id, usable[id].Code, usable[id].Name)).OrderBy(supplier => supplier.Code, StringComparer.OrdinalIgnoreCase)],
                supply.ManufacturerIds)
            {
                BasisOf = supply.BasisOf,
            };
        }

        return resolved;
    }

    /// <summary>
    /// The supplier a line's document names where it names no manufacturer of the company: by its own name, compared exactly as a manufacturer's is, among the active ones the person may see. Two of one
    /// name are no answer: nothing is guessed. A manufacturer is never answered here.
    /// </summary>
    private async Task<IReadOnlyDictionary<long, long>> DocumentSuppliersAsync(IReadOnlyCollection<LineToSupply> lines, ManufacturerLookup lookup, CancellationToken cancellationToken)
    {
        var asked = lines
            .Where(line => ProcurementText.Tidy(line.ManufacturerName) is not null && lookup.Find(line.ManufacturerName, line.Details).Count == 0)
            .Select(line => (line.Key, Name: ProcurementText.Normalize(line.ManufacturerName)))
            .ToList();
        if (asked.Count == 0)
        {
            return new Dictionary<long, long>();
        }

        var names = asked.Select(line => line.Name).Distinct().ToList();
        var rows = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .Where(supplier => supplier.IsActive && names.Contains(supplier.NormalizedName))
            .Select(supplier => new { supplier.Id, supplier.NormalizedName })
            .ToListAsync(cancellationToken);
        var makers = await Manufacturers.AmongAsync(db, rows.Select(row => row.Id), cancellationToken);
        var byName = rows.Where(row => !makers.Contains(row.Id))
            .GroupBy(row => row.NormalizedName, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Id, StringComparer.Ordinal);
        return asked.Where(line => byName.ContainsKey(line.Name)).ToDictionary(line => line.Key, line => byName[line.Name]);
    }
}
