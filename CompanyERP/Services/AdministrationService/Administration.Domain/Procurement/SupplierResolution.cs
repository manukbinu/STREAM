namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>Where the suppliers of an item were found.</summary>
public enum SupplyBasis
{
    /// <summary>The item names them itself.</summary>
    Item = 0,

    /// <summary>It does not, so they are the ones that deal in the item's manufacturer.</summary>
    Manufacturer = 1,

    /// <summary>Nor does its manufacturer name any, so they are the ones that deal in the item's sub group.</summary>
    SubGroup = 2,

    /// <summary>Nor does its sub group, so they are the ones that deal in the item's main group.</summary>
    MainGroup = 3,
}

/// <summary>The suppliers an enquiry for an item goes to, and where they were found. <see cref="Basis"/> is null when none was found at any level.</summary>
public sealed record ResolvedSupply(SupplyBasis? Basis, IReadOnlyList<long> SupplierIds)
{
    public static ResolvedSupply None { get; } = new(null, []);
}

/// <summary>
/// Which suppliers an item is asked of. The item's own suppliers win; an item that names none is asked of the suppliers that deal in its manufacturer; one whose manufacturer has
/// none, of the suppliers that deal in its sub group, and one whose sub group has none, of the suppliers that deal in its main group. Only the first level that has anyone counts, so naming one supplier on an item narrows the enquiry to it.
/// <para>
/// A level has someone only through suppliers that can be asked: the caller passes each level already without the suppliers that are switched off, deleted, or that the person
/// may not see. An item whose own supplier has since been switched off is therefore asked of its manufacturer's suppliers, not of nobody.
/// </para>
/// </summary>
public static class SupplierResolution
{
    public static ResolvedSupply Resolve(IEnumerable<long> own, IEnumerable<long> viaManufacturer, IEnumerable<long> viaSubGroup, IEnumerable<long> viaMainGroup)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(viaManufacturer);
        ArgumentNullException.ThrowIfNull(viaSubGroup);
        ArgumentNullException.ThrowIfNull(viaMainGroup);

        foreach (var (basis, level) in new[]
        {
            (SupplyBasis.Item, own),
            (SupplyBasis.Manufacturer, viaManufacturer),
            (SupplyBasis.SubGroup, viaSubGroup),
            (SupplyBasis.MainGroup, viaMainGroup),
        })
        {
            var suppliers = level.Distinct().Order().ToList();
            if (suppliers.Count > 0)
            {
                return new ResolvedSupply(basis, suppliers);
            }
        }

        return ResolvedSupply.None;
    }
}
