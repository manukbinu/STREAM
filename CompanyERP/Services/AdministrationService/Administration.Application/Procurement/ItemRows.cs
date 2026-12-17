using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// What an item's form refers to and what belongs to it. A choice that is new on the item must be one the person is offered; one the item already has may stay, even if it has
/// since been switched off or belongs to a branch the person cannot see, and a row of a customer or a supplier the person cannot see is neither shown nor taken away by their save.
/// </summary>
internal sealed class ItemRows(IAdministrationDb db, BranchReach reach)
{
    /// <summary>Why the form cannot be saved, or null.</summary>
    public async Task<Error?> RefusalAsync(ItemInput input, Item? current, CancellationToken cancellationToken)
    {
        // A group is a main group or a sub group, switched on: the third level is the list of the items themselves. One the item is listed under already may stay.
        if (input.ProductGroupId is { } group && group != current?.ProductGroupId
            && !await db.ProductGroups.AnyAsync(candidate => candidate.Id == group && candidate.IsActive && candidate.Level != ProductGroupLevel.Product, cancellationToken))
        {
            return ProcurementErrors.OnField("item.product_group_unavailable", "productGroupId", "This group cannot be chosen. Choose a main group or a sub group.");
        }

        if (input.UnitId is { } unit && unit != current?.UnitId
            && !await db.UnitsOfMeasure.AnyAsync(candidate => candidate.Id == unit && candidate.IsActive, cancellationToken))
        {
            return ProcurementErrors.OnField("item.unit_unavailable", "unitId", "This unit of measure cannot be chosen.");
        }

        var currentId = current?.Id ?? 0;
        return await CustomerCodeRefusalAsync(input.CustomerCodes, currentId, cancellationToken)
            ?? await SupplierRefusalAsync(NamedSuppliers(input), currentId, cancellationToken)
            ?? await ManufacturerRefusalAsync(input.Manufacturers, currentId, cancellationToken);
    }

    /// <summary>
    /// A manufacturer is listed once. One that is new on the item's list must be an active supplier of the Manufacturer category (docs/adr/0063); one the item has already may stay, even if it has since been
    /// switched off.
    /// </summary>
    private async Task<Error?> ManufacturerRefusalAsync(IReadOnlyList<ItemManufacturerInput>? manufacturers, long currentId, CancellationToken cancellationToken)
    {
        if (manufacturers is null)
        {
            return null;
        }

        var wanted = manufacturers.Select(row => row.ManufacturerId!.Value).ToList();
        if (wanted.Distinct().Count() != wanted.Count)
        {
            return ProcurementErrors.OnField("item.manufacturer_duplicate", "manufacturers", "A manufacturer is listed twice.");
        }

        var held = await db.ItemManufacturers.Where(link => link.ItemId == currentId).Select(link => link.ManufacturerId).ToListAsync(cancellationToken);
        var added = wanted.Where(manufacturer => !held.Contains(manufacturer)).ToList();
        return !await Manufacturers.AllAvailableAsync(db, added, cancellationToken)
            ? ProcurementErrors.OnField("item.manufacturer_unavailable", "manufacturers", "Some of these manufacturers cannot be chosen.")
            : null;
    }

    /// <summary>
    /// The suppliers a form names, with what each is approved for: <see cref="ItemInput.Suppliers"/> when it is sent (it counts, and says what each is approved for), else the plain
    /// <see cref="ItemInput.SupplierIds"/> (their approvals are left as they are). Null when the form names neither, so the suppliers are left as they are.
    /// </summary>
    private static List<(long SupplierId, IReadOnlyList<ItemApprovalInput>? Approvals)>? NamedSuppliers(ItemInput input) =>
        input.Suppliers is { } named
            ? [.. named.Select(supplier => (supplier.SupplierId!.Value, supplier.Approvals)).DistinctBy(supplier => supplier.Item1)]
            : input.SupplierIds?.Distinct().Select(supplier => (supplier, (IReadOnlyList<ItemApprovalInput>?)null)).ToList();

    private async Task<Error?> CustomerCodeRefusalAsync(IReadOnlyList<ItemCustomerCodeInput>? codes, long currentId, CancellationToken cancellationToken)
    {
        if (codes is null)
        {
            return null;
        }

        var wanted = codes.Select(row => (Customer: row.CustomerId!.Value, Key: ItemCustomerCode.Normalized(row.MaterialNumber))).ToList();
        if (wanted.Distinct().Count() != wanted.Count)
        {
            return ProcurementErrors.OnField("item.customer_code_duplicate", "customerCodes", "A customer's number is listed twice.");
        }

        var heldCustomers = await db.ItemCustomerCodes.Where(code => code.ItemId == currentId).Select(code => code.CustomerId).Distinct().ToListAsync(cancellationToken);
        var newCustomers = wanted.Select(row => row.Customer).Distinct().Where(customer => !heldCustomers.Contains(customer)).ToList();
        if (newCustomers.Count > 0)
        {
            var offered = await reach.VisibleAsync<Customer>(false, cancellationToken);
            if (await offered.CountAsync(customer => newCustomers.Contains(customer.Id) && customer.IsActive, cancellationToken) != newCustomers.Count)
            {
                return ProcurementErrors.OnField("item.customer_unavailable", "customerCodes", "One of the customers cannot be chosen.");
            }
        }

        // A customer's number names one item: it is how an RFQ line finds it. Deleted items do not count.
        var liveItems = db.Items;
        foreach (var customerRows in wanted.GroupBy(row => row.Customer))
        {
            var customer = customerRows.Key;
            var keys = customerRows.Select(row => row.Key).ToList();
            if (await db.ItemCustomerCodes.AnyAsync(
                    code => code.CustomerId == customer && keys.Contains(code.NormalizedMaterialNumber) && code.ItemId != currentId && liveItems.Any(item => item.Id == code.ItemId),
                    cancellationToken))
            {
                return ItemErrors.CustomerCodeTaken();
            }
        }

        return null;
    }

    /// <summary>
    /// Whether another live item has taken one of the customer part numbers a deleted item still holds. Its rows stay while it is deleted and do not count against anybody else, so
    /// bringing it back must look again: a customer's number names one item.
    /// </summary>
    public async Task<bool> HoldsATakenCustomerCodeAsync(Item item, CancellationToken cancellationToken)
    {
        var itemId = item.Id;
        var held = await db.ItemCustomerCodes.AsNoTracking()
            .Where(code => code.ItemId == itemId)
            .Select(code => new { code.CustomerId, code.NormalizedMaterialNumber })
            .ToListAsync(cancellationToken);

        var liveItems = db.Items;
        foreach (var customerCodes in held.GroupBy(code => code.CustomerId))
        {
            var customer = customerCodes.Key;
            var keys = customerCodes.Select(code => code.NormalizedMaterialNumber).ToList();
            if (await db.ItemCustomerCodes.AnyAsync(
                    code => code.CustomerId == customer && keys.Contains(code.NormalizedMaterialNumber) && code.ItemId != itemId && liveItems.Any(other => other.Id == code.ItemId),
                    cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Takes a number a customer calls an item by (it is written on the RFQ line that names the item), so that the next RFQ of that customer finds the item by itself. Nothing is added
    /// if the item has the number already, or if another live item has taken it: a customer's number names one item, and what a person chose for a line is not argued with here.
    /// Does not save.
    /// </summary>
    /// <returns>Whether the number was added.</returns>
    public async Task<bool> RememberCustomerCodeAsync(Item item, long customerId, string? materialNumber, string source, CancellationToken cancellationToken)
    {
        var number = ProcurementText.TidyRequired(materialNumber);
        var key = ProcurementText.Normalize(number);
        if (key.Length == 0 || number.Length > ItemCustomerCode.MaxMaterialNumber)
        {
            return false;
        }

        var itemId = item.Id;
        var liveItems = db.Items;
        if (await db.ItemCustomerCodes.AnyAsync(
                code => code.CustomerId == customerId && code.NormalizedMaterialNumber == key && (code.ItemId == itemId || liveItems.Any(other => other.Id == code.ItemId)),
                cancellationToken))
        {
            return false;
        }

        db.ItemCustomerCodes.Add(ItemCustomerCode.Create(item, customerId, number));
        var customerCode = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
            .Where(customer => customer.Id == customerId)
            .Select(customer => customer.Code)
            .FirstOrDefaultAsync(cancellationToken) ?? "?";
        item.RecordRelatedChange(
            $"Remembered the customer part number '{customerCode}: {number}' of Item '{item.Name}' from {source}",
            null,
            new Dictionary<string, object?> { ["customer part numbers"] = new[] { $"{customerCode}: {number}" } });
        return true;
    }

    private async Task<Error?> SupplierRefusalAsync(List<(long SupplierId, IReadOnlyList<ItemApprovalInput>? Approvals)>? suppliers, long currentId, CancellationToken cancellationToken)
    {
        if (suppliers is null)
        {
            return null;
        }

        var held = await db.ItemSuppliers.Where(link => link.ItemId == currentId).Select(link => link.SupplierId).ToListAsync(cancellationToken);
        var added = suppliers.Select(supplier => supplier.SupplierId).Where(supplier => !held.Contains(supplier)).ToList();
        if (added.Count > 0)
        {
            var offered = await reach.VisibleAsync<Supplier>(false, cancellationToken);
            if (await offered.CountAsync(supplier => added.Contains(supplier.Id) && supplier.IsActive, cancellationToken) != added.Count)
            {
                return ProcurementErrors.OnField("item.supplier_unavailable", "supplierIds", "One of the suppliers cannot be chosen.");
            }
        }

        return await ApprovalRefusalAsync(suppliers, currentId, cancellationToken);
    }

    /// <summary>
    /// What a supplier is approved for on the item: each manufacturer once and local manufacture once, and every manufacturer one the supplier deals in: one it lists, or, when the supplier is itself a
    /// manufacturer, itself (it sells its own make, which it needs no row for). A manufacturer that is new on the supplier's approvals must be an active manufacturer; one it is approved for already may stay.
    /// </summary>
    private async Task<Error?> ApprovalRefusalAsync(List<(long SupplierId, IReadOnlyList<ItemApprovalInput>? Approvals)> suppliers, long currentId, CancellationToken cancellationToken)
    {
        var asked = suppliers.Where(supplier => supplier.Approvals is not null).ToList();
        if (asked.Count == 0)
        {
            return null;
        }

        foreach (var (_, approvals) in asked)
        {
            var manufacturers = approvals!.Where(approval => approval.ManufacturerId is not null).Select(approval => approval.ManufacturerId!.Value).ToList();
            if (manufacturers.Count != manufacturers.Distinct().Count() || approvals!.Count(approval => approval.ManufacturerId is null) > 1)
            {
                return ProcurementErrors.OnField("item.approval_duplicate", "suppliers", "A manufacturer, or local manufacture, is listed twice for one supplier.");
            }
        }

        var supplierIds = asked.Select(supplier => supplier.SupplierId).ToList();
        var dealt = (await db.SupplierManufacturers.AsNoTracking()
            .Where(link => supplierIds.Contains(link.SupplierId))
            .Select(link => new { link.SupplierId, link.ManufacturerId })
            .ToListAsync(cancellationToken)).Select(link => (link.SupplierId, link.ManufacturerId)).ToHashSet();
        var makers = await Manufacturers.AmongAsync(db, supplierIds, cancellationToken);
        if (asked.Any(supplier => supplier.Approvals!.Any(approval =>
                approval.ManufacturerId is { } maker && !dealt.Contains((supplier.SupplierId, maker)) && !(maker == supplier.SupplierId && makers.Contains(maker)))))
        {
            return ProcurementErrors.OnField(
                "item.approval_manufacturer_not_dealt",
                "suppliers",
                "A supplier can be approved only for the manufacturers it deals in. Add the manufacturer to the supplier first.");
        }

        // The pairs the item already has, so that a manufacturer that has been switched off since may stay.
        var heldPairs = (await db.ItemSupplierApprovals.AsNoTracking()
            .Join(db.ItemSuppliers.Where(link => link.ItemId == currentId), approval => approval.ItemSupplierId, link => link.Id, (approval, link) => new { link.SupplierId, approval.ManufacturerId })
            .ToListAsync(cancellationToken)).Select(pair => (pair.SupplierId, pair.ManufacturerId)).ToHashSet();
        var fresh = asked
            .SelectMany(supplier => supplier.Approvals!.Where(approval => approval.ManufacturerId is not null && !heldPairs.Contains((supplier.SupplierId, approval.ManufacturerId))).Select(approval => approval.ManufacturerId!.Value))
            .Distinct()
            .ToList();
        return !await Manufacturers.AllAvailableAsync(db, fresh, cancellationToken)
            ? ProcurementErrors.OnField("item.approval_manufacturer_unavailable", "suppliers", "One of the manufacturers cannot be chosen.")
            : null;
    }

    /// <summary>Makes the item's rows what the form says. Does not save.</summary>
    public async Task<RelatedChange> ApplyAsync(Item item, ItemInput input, CancellationToken cancellationToken)
    {
        var change = new RelatedChange([], [], []);
        if (input.CustomerCodes is { } codes)
        {
            await ApplyCustomerCodesAsync(item, codes, change, cancellationToken);
        }

        if (NamedSuppliers(input) is { } suppliers)
        {
            await ApplySuppliersAsync(item, suppliers, change, cancellationToken);
        }

        if (input.Manufacturers is { } manufacturers)
        {
            await ApplyManufacturersAsync(item, manufacturers, change, cancellationToken);
        }

        return change;
    }

    /// <summary>
    /// Makes the manufacturers of the item, and the numbers each knows it by, what the form says. The log names them by their IDs, each followed by its
    /// numbers when it has any, so that a change of a number is in it too.
    /// </summary>
    private async Task ApplyManufacturersAsync(Item item, IReadOnlyList<ItemManufacturerInput> input, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = item.Id;
        var wanted = input.Select(row => (Manufacturer: row.ManufacturerId!.Value, Numbers: row.ToNumbers().Tidied())).ToList();
        var numbersWanted = wanted.ToDictionary(row => row.Manufacturer, row => row.Numbers);
        var held = await db.ItemManufacturers.Where(link => link.ItemId == id).ToListAsync(cancellationToken);
        var heldIds = held.Select(link => link.ManufacturerId).ToHashSet();
        var removed = held.Where(link => !numbersWanted.ContainsKey(link.ManufacturerId)).ToList();
        var added = wanted.Where(row => !heldIds.Contains(row.Manufacturer)).ToList();
        var renumbered = held.Where(link => numbersWanted.TryGetValue(link.ManufacturerId, out var numbers) && link.Numbers != numbers).ToList();
        if (removed.Count == 0 && added.Count == 0 && renumbered.Count == 0)
        {
            return;
        }

        var before = held.Select(link => (link.ManufacturerId, link.Numbers)).ToList();
        db.ItemManufacturers.RemoveRange(removed);
        foreach (var link in renumbered)
        {
            link.SetNumbers(numbersWanted[link.ManufacturerId]);
        }

        foreach (var row in added)
        {
            db.ItemManufacturers.Add(ItemManufacturer.Create(item, row.Manufacturer, row.Numbers));
        }

        var codes = await ManufacturerIdsOfAsync(before.Select(link => (long?)link.ManufacturerId).Concat(added.Select(row => (long?)row.Manufacturer)), cancellationToken);
        string Describe(long manufacturer, ItemNumbers numbers) => codes.GetValueOrDefault(manufacturer, "?") + (numbers.IsEmpty ? string.Empty : $": {numbers.Describe()}");
        var after = wanted.Select(row => Describe(row.Manufacturer, row.Numbers)).Order(StringComparer.Ordinal).ToList();
        change.Add("manufacturers", before.Select(link => Describe(link.ManufacturerId, link.Numbers)).Order(StringComparer.Ordinal).ToList(), after);
    }

    private async Task ApplyCustomerCodesAsync(Item item, IReadOnlyList<ItemCustomerCodeInput> codes, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = item.Id;
        var held = await db.ItemCustomerCodes.Where(code => code.ItemId == id).ToListAsync(cancellationToken);
        var heldCustomers = held.Select(code => code.CustomerId).Distinct().ToList();
        var seen = (await (await reach.VisibleAsync<Customer>(true, cancellationToken)).AsNoTracking()
            .Where(customer => heldCustomers.Contains(customer.Id))
            .Select(customer => customer.Id)
            .ToListAsync(cancellationToken)).ToHashSet();

        var wanted = codes.Select(row => (Customer: row.CustomerId!.Value, Number: ProcurementText.TidyRequired(row.MaterialNumber))).ToList();
        var wantedKeys = wanted.Select(row => (row.Customer, Key: ProcurementText.Normalize(row.Number))).ToHashSet();
        var heldKeys = held.Select(code => (code.CustomerId, Key: code.NormalizedMaterialNumber)).ToHashSet();
        var removed = held.Where(code => seen.Contains(code.CustomerId) && !wantedKeys.Contains((code.CustomerId, code.NormalizedMaterialNumber))).ToList();
        var added = wanted.Where(row => !heldKeys.Contains((row.Customer, ProcurementText.Normalize(row.Number)))).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.ItemCustomerCodes.RemoveRange(removed);
        foreach (var row in added)
        {
            db.ItemCustomerCodes.Add(ItemCustomerCode.Create(item, row.Customer, row.Number));
        }

        var named = held.Select(code => code.CustomerId).Concat(added.Select(row => row.Customer)).Distinct().ToList();
        var customerCodes = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
            .Where(customer => named.Contains(customer.Id))
            .ToDictionaryAsync(customer => customer.Id, customer => customer.Code, cancellationToken);
        string Describe(long customer, string number) => $"{customerCodes.GetValueOrDefault(customer, "?")}: {number}";

        change.Add(
            "customer part numbers",
            held.Select(code => Describe(code.CustomerId, code.MaterialNumber)).ToList(),
            held.Where(code => !removed.Contains(code)).Select(code => Describe(code.CustomerId, code.MaterialNumber)).Concat(added.Select(row => Describe(row.Customer, row.Number))).ToList());
    }

    /// <summary>
    /// Makes the suppliers named for the item, and what each is approved for, what the form says. A supplier the person cannot see is neither shown nor taken away, and nor are its approvals.
    /// The log names suppliers by their IDs only, and manufacturers by their IDs.
    /// </summary>
    private async Task ApplySuppliersAsync(Item item, List<(long SupplierId, IReadOnlyList<ItemApprovalInput>? Approvals)> named, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = item.Id;
        var wanted = named.Select(supplier => supplier.SupplierId).ToList();
        var held = await db.ItemSuppliers.Where(link => link.ItemId == id).ToListAsync(cancellationToken);
        var heldIds = held.Select(link => link.SupplierId).ToList();
        var seen = (await (await reach.VisibleAsync<Supplier>(true, cancellationToken)).AsNoTracking()
            .Where(supplier => heldIds.Contains(supplier.Id))
            .Select(supplier => supplier.Id)
            .ToListAsync(cancellationToken)).ToHashSet();

        var linkIds = held.Select(link => link.Id).ToList();
        var heldApprovals = linkIds.Count == 0 ? [] : await db.ItemSupplierApprovals.Where(approval => linkIds.Contains(approval.ItemSupplierId)).ToListAsync(cancellationToken);
        var codes = await ManufacturerIdsOfAsync(heldApprovals.Select(approval => approval.ManufacturerId).Concat(named.SelectMany(supplier => supplier.Approvals ?? []).Select(approval => approval.ManufacturerId)), cancellationToken);

        var removed = held.Where(link => seen.Contains(link.SupplierId) && !wanted.Contains(link.SupplierId)).ToList();
        var added = wanted.Where(supplier => !heldIds.Contains(supplier)).ToList();

        // Each supplier's approvals as they will be: those of the links that stay (as the form says, or as they are when it does not say), and those of the links it makes.
        var removedLinks = removed.Select(link => link.Id).ToHashSet();
        var approvalChanged = false;

        db.ItemSupplierApprovals.RemoveRange(heldApprovals.Where(approval => removedLinks.Contains(approval.ItemSupplierId)));
        approvalChanged |= heldApprovals.Any(approval => removedLinks.Contains(approval.ItemSupplierId));
        db.ItemSuppliers.RemoveRange(removed);

        var newLinks = new Dictionary<long, ItemSupplier>();
        foreach (var supplier in added)
        {
            var link = ItemSupplier.Create(item, supplier);
            db.ItemSuppliers.Add(link);
            newLinks[supplier] = link;
        }

        foreach (var (supplier, approvals) in named)
        {
            if (approvals is null)
            {
                continue;
            }

            if (newLinks.TryGetValue(supplier, out var made))
            {
                foreach (var approval in approvals)
                {
                    db.ItemSupplierApprovals.Add(ItemSupplierApproval.Create(made.Id, approval.ManufacturerId, approval.Remarks));
                    approvalChanged = true;
                }

                continue;
            }

            var link = held.FirstOrDefault(candidate => candidate.SupplierId == supplier);
            if (link is null || !seen.Contains(supplier))
            {
                continue;
            }

            var mine = heldApprovals.Where(approval => approval.ItemSupplierId == link.Id).ToList();
            foreach (var gone in mine.Where(approval => approvals.All(wantedApproval => wantedApproval.ManufacturerId != approval.ManufacturerId)))
            {
                db.ItemSupplierApprovals.Remove(gone);
                approvalChanged = true;
            }

            foreach (var approval in approvals)
            {
                var existing = mine.FirstOrDefault(candidate => candidate.ManufacturerId == approval.ManufacturerId);
                if (existing is null)
                {
                    db.ItemSupplierApprovals.Add(ItemSupplierApproval.Create(link.Id, approval.ManufacturerId, approval.Remarks));
                    approvalChanged = true;
                }
                else if (!string.Equals(existing.Remarks, OrgText.Clean(approval.Remarks), StringComparison.Ordinal))
                {
                    existing.SetRemarks(approval.Remarks);
                    approvalChanged = true;
                }
            }
        }

        if (removed.Count == 0 && added.Count == 0 && !approvalChanged)
        {
            return;
        }

        var supplierCodes = await SupplierCodesAsync(heldIds.Concat(added), cancellationToken);
        string Code(long supplier) => supplierCodes.GetValueOrDefault(supplier, "?");

        if (removed.Count > 0 || added.Count > 0)
        {
            change.Add(
                "suppliers",
                heldIds.Select(Code).ToList(),
                held.Where(link => !removed.Contains(link)).Select(link => link.SupplierId).Concat(added).Select(Code).ToList());
        }

        if (approvalChanged)
        {
            // What each supplier is approved for, as "supplier ID: manufacturer ID" or "supplier ID: local".
            var before = heldApprovals.Select(approval => $"{Code(held.First(link => link.Id == approval.ItemSupplierId).SupplierId)}: {Describe(approval.ManufacturerId, codes)}").Order(StringComparer.Ordinal).ToList();
            var after = new List<string>();
            foreach (var link in held.Where(link => !removed.Contains(link)))
            {
                var approvals = named.FirstOrDefault(candidate => candidate.SupplierId == link.SupplierId).Approvals;
                var stays = approvals is null || !seen.Contains(link.SupplierId)
                    ? heldApprovals.Where(approval => approval.ItemSupplierId == link.Id).Select(approval => approval.ManufacturerId)
                    : approvals.Select(approval => approval.ManufacturerId);
                after.AddRange(stays.Select(manufacturer => $"{Code(link.SupplierId)}: {Describe(manufacturer, codes)}"));
            }

            foreach (var (supplier, approvals) in named.Where(candidate => newLinks.ContainsKey(candidate.SupplierId) && candidate.Approvals is not null))
            {
                after.AddRange(approvals!.Select(approval => $"{Code(supplier)}: {Describe(approval.ManufacturerId, codes)}"));
            }

            change.Add("supplier approvals", before, after.Order(StringComparer.Ordinal).ToList());
        }
    }

    /// <summary>The supplier IDs of these suppliers (the ones the log names), deleted and invisible ones included: the log says only what the supplier is called by.</summary>
    private async Task<Dictionary<long, string>> SupplierCodesAsync(IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var named = ids.Distinct().ToList();
        return await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
            .Where(supplier => named.Contains(supplier.Id))
            .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Code, cancellationToken);
    }

    /// <summary>The ID a manufacturer goes by in the log: its supplier ID, never its name.</summary>
    private async Task<Dictionary<long, string>> ManufacturerIdsOfAsync(IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var named = ids.OfType<long>().Distinct().ToList();
        if (named.Count == 0)
        {
            return [];
        }

        return await Manufacturers.Query(db, includeDeleted: true).AsNoTracking()
            .Where(maker => named.Contains(maker.Id))
            .ToDictionaryAsync(maker => maker.Id, maker => maker.Code, cancellationToken);
    }

    private static string Describe(long? manufacturer, Dictionary<long, string> codes) => manufacturer is { } id ? codes.GetValueOrDefault(id, "?") : "local";
}
