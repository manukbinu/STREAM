namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>Why a supplier is asked, or, for all of them together, where they were found.</summary>
public enum SupplyBasis
{
    /// <summary>The item names it itself.</summary>
    Item = 0,

    /// <summary>It deals in the manufacturer.</summary>
    Manufacturer = 1,

    /// <summary>It is the manufacturer, which sells its own make.</summary>
    ManufacturerSelf = 2,

    /// <summary>The customer's document names it, and it is a supplier that is no manufacturer.</summary>
    Document = 3,

    /// <summary>For all of them together only: they were found in more than one of these ways.</summary>
    Several = 4,
}

/// <summary>
/// The suppliers an enquiry goes to, and where they were found. <see cref="Basis"/> is null when there is nobody; it says where the others were found when manufacturers are asked beside them.
/// <see cref="ManufacturerIds"/> are the ones among <see cref="SupplierIds"/> that are the manufacturers themselves, and <see cref="BasisOf"/> says why each one is asked.
/// </summary>
public sealed record ResolvedSupply(SupplyBasis? Basis, IReadOnlyList<long> SupplierIds, IReadOnlyList<long> ManufacturerIds, IReadOnlyDictionary<long, SupplyBasis> BasisOf)
{
    public static ResolvedSupply None { get; } = new(null, [], [], new Dictionary<long, SupplyBasis>());
}

/// <summary>
/// Which suppliers are asked (docs/adr/0075): the manufacturers, the suppliers that deal in them, and the suppliers the item names, all of them together. The product groups are never looked at: a supplier
/// that only deals in the item's group is not asked, and when nobody else is left, nobody is.
/// <para>
/// The manufacturers are the one a customer's document names for the line of an RFQ, when the company has it, and otherwise the item's own: the caller decides which, and passes a supplier the document
/// names that is no manufacturer as <c>document</c>. It also passes only suppliers that can be asked: not those that are switched off, deleted or that the person may not see, and a manufacturer itself
/// only when it can be written to.
/// </para>
/// </summary>
public static class SupplierResolution
{
    public static ResolvedSupply Resolve(IEnumerable<long> manufacturers, IEnumerable<long> document, IEnumerable<long> own, IEnumerable<long> viaManufacturer)
    {
        ArgumentNullException.ThrowIfNull(manufacturers);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(viaManufacturer);

        // The first reason a supplier is found for is the one that is told of it.
        var basisOf = new Dictionary<long, SupplyBasis>();
        foreach (var (basis, ids) in new[]
        {
            (SupplyBasis.ManufacturerSelf, manufacturers),
            (SupplyBasis.Document, document),
            (SupplyBasis.Item, own),
            (SupplyBasis.Manufacturer, viaManufacturer),
        })
        {
            foreach (var id in ids)
            {
                basisOf.TryAdd(id, basis);
            }
        }

        if (basisOf.Count == 0)
        {
            return ResolvedSupply.None;
        }

        var others = basisOf.Values.Where(basis => basis != SupplyBasis.ManufacturerSelf).Distinct().ToList();
        return new ResolvedSupply(
            others.Count switch { 0 => SupplyBasis.ManufacturerSelf, 1 => others[0], _ => SupplyBasis.Several },
            [.. basisOf.Keys.Order()],
            [.. basisOf.Where(entry => entry.Value == SupplyBasis.ManufacturerSelf).Select(entry => entry.Key).Order()],
            basisOf);
    }
}
