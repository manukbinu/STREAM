namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>Where the suppliers of an item were found.</summary>
public enum SupplyBasis
{
    /// <summary>The item names them itself.</summary>
    Item = 0,

    /// <summary>It does not, so they are the ones that deal in the item's manufacturers.</summary>
    Manufacturer = 1,

    /// <summary>Nor does its manufacturer name any, so they are the ones that deal in the item's sub group.</summary>
    SubGroup = 2,

    /// <summary>Nor does its sub group, so they are the ones that deal in the item's main group.</summary>
    MainGroup = 3,

    /// <summary>The item names none and none deals in its manufacturers, so only the item's own manufacturers are asked (the ones that can be: a manufacturer is a supplier that sells its own make).</summary>
    ManufacturerSelf = 4,
}

/// <summary>
/// The suppliers an enquiry for an item goes to, and where they were found. <see cref="Basis"/> is null when none was found at any level. <see cref="ManufacturerIds"/> are the ones among
/// <see cref="SupplierIds"/> that are the item's own manufacturers (asked beside whichever level found the others); they are none when the groups were reached.
/// </summary>
public sealed record ResolvedSupply(SupplyBasis? Basis, IReadOnlyList<long> SupplierIds, IReadOnlyList<long> ManufacturerIds)
{
    public static ResolvedSupply None { get; } = new(null, [], []);
}

/// <summary>
/// Which suppliers an item is asked of (docs/adr/0063). A manufacturer is a supplier that sells its own make, so the item's own manufacturers that can be asked are always asked, beside the suppliers
/// found by the first of these two levels that has anyone: the suppliers the item names, else the suppliers that deal in its manufacturers. Only when that leaves nobody at all are the suppliers that deal
/// in the item's sub group asked, and when there are none, the ones that deal in its main group. Naming one supplier on an item therefore narrows the enquiry to it and the item's manufacturers.
/// <para>
/// A level has someone only through suppliers that can be asked: the caller passes each level already without the suppliers that are switched off, deleted, or that the person may not see, and the item's own
/// manufacturers only when they can be written to (a manufacturer with no e-mail address of its own or a contact's is not asked itself). An item whose own supplier has since been switched off is therefore
/// asked of its manufacturers' suppliers, not of nobody.
/// </para>
/// </summary>
public static class SupplierResolution
{
    public static ResolvedSupply Resolve(
        IEnumerable<long> ownManufacturers,
        IEnumerable<long> own,
        IEnumerable<long> viaManufacturer,
        IEnumerable<long> viaSubGroup,
        IEnumerable<long> viaMainGroup)
    {
        ArgumentNullException.ThrowIfNull(ownManufacturers);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(viaManufacturer);
        ArgumentNullException.ThrowIfNull(viaSubGroup);
        ArgumentNullException.ThrowIfNull(viaMainGroup);

        var manufacturers = ownManufacturers.Distinct().Order().ToList();
        var named = own.Distinct().ToList();
        var dealers = viaManufacturer.Distinct().ToList();

        // The item's own manufacturers always join the first level that has anyone; with none of them, that level alone is asked.
        if (named.Count > 0)
        {
            return new ResolvedSupply(SupplyBasis.Item, [.. named.Concat(manufacturers).Distinct().Order()], manufacturers);
        }

        if (dealers.Count > 0)
        {
            return new ResolvedSupply(SupplyBasis.Manufacturer, [.. dealers.Concat(manufacturers).Distinct().Order()], manufacturers);
        }

        if (manufacturers.Count > 0)
        {
            return new ResolvedSupply(SupplyBasis.ManufacturerSelf, manufacturers, manufacturers);
        }

        foreach (var (basis, level) in new[] { (SupplyBasis.SubGroup, viaSubGroup), (SupplyBasis.MainGroup, viaMainGroup) })
        {
            var suppliers = level.Distinct().Order().ToList();
            if (suppliers.Count > 0)
            {
                return new ResolvedSupply(basis, suppliers, []);
            }
        }

        return ResolvedSupply.None;
    }
}
