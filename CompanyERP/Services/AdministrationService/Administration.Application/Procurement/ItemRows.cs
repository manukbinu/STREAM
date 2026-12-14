using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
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

        if (input.ManufacturerId is { } manufacturer && manufacturer != current?.ManufacturerId
            && !await db.Manufacturers.AnyAsync(candidate => candidate.Id == manufacturer && candidate.IsActive, cancellationToken))
        {
            return ProcurementErrors.OnField("item.manufacturer_unavailable", "manufacturerId", "This manufacturer cannot be chosen.");
        }

        var currentId = current?.Id ?? 0;
        return await CustomerCodeRefusalAsync(input.CustomerCodes, currentId, cancellationToken) ?? await SupplierRefusalAsync(input.SupplierIds, currentId, cancellationToken);
    }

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

    private async Task<Error?> SupplierRefusalAsync(IReadOnlyList<long>? suppliers, long currentId, CancellationToken cancellationToken)
    {
        if (suppliers is null)
        {
            return null;
        }

        var held = await db.ItemSuppliers.Where(link => link.ItemId == currentId).Select(link => link.SupplierId).ToListAsync(cancellationToken);
        var added = suppliers.Distinct().Where(supplier => !held.Contains(supplier)).ToList();
        if (added.Count == 0)
        {
            return null;
        }

        var offered = await reach.VisibleAsync<Supplier>(false, cancellationToken);
        return await offered.CountAsync(supplier => added.Contains(supplier.Id) && supplier.IsActive, cancellationToken) == added.Count
            ? null
            : ProcurementErrors.OnField("item.supplier_unavailable", "supplierIds", "One of the suppliers cannot be chosen.");
    }

    /// <summary>Makes the item's rows what the form says. Does not save.</summary>
    public async Task<RelatedChange> ApplyAsync(Item item, ItemInput input, CancellationToken cancellationToken)
    {
        var change = new RelatedChange([], [], []);
        if (input.CustomerCodes is { } codes)
        {
            await ApplyCustomerCodesAsync(item, codes, change, cancellationToken);
        }

        if (input.SupplierIds is { } suppliers)
        {
            await ApplySuppliersAsync(item, [.. suppliers.Distinct()], change, cancellationToken);
        }

        return change;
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

    private async Task ApplySuppliersAsync(Item item, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = item.Id;
        var held = await db.ItemSuppliers.Where(link => link.ItemId == id).ToListAsync(cancellationToken);
        var heldIds = held.Select(link => link.SupplierId).ToList();
        var seen = (await (await reach.VisibleAsync<Supplier>(true, cancellationToken)).AsNoTracking()
            .Where(supplier => heldIds.Contains(supplier.Id))
            .Select(supplier => supplier.Id)
            .ToListAsync(cancellationToken)).ToHashSet();

        var removed = held.Where(link => seen.Contains(link.SupplierId) && !wanted.Contains(link.SupplierId)).ToList();
        var added = wanted.Where(supplier => !heldIds.Contains(supplier)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.ItemSuppliers.RemoveRange(removed);
        foreach (var supplier in added)
        {
            db.ItemSuppliers.Add(ItemSupplier.Create(item, supplier));
        }

        var named = heldIds.Concat(added).Distinct().ToList();
        var codes = await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
            .Where(supplier => named.Contains(supplier.Id))
            .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Code, cancellationToken);
        change.Add(
            "suppliers",
            heldIds.Select(supplier => codes.GetValueOrDefault(supplier, "?")).ToList(),
            held.Where(link => !removed.Contains(link)).Select(link => link.SupplierId).Concat(added).Select(supplier => codes.GetValueOrDefault(supplier, "?")).ToList());
    }
}
