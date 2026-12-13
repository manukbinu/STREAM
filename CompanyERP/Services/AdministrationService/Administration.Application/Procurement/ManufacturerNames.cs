using CompanyERP.Administration.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// Finds the company's manufacturers by the words a customer's file uses for them: a manufacturer goes by its own name and by the other names it was given, compared exactly once both are written in
/// capitals (<see cref="Domain.Procurement.ProcurementText.Normalize"/>). One answer is a match; none, or two, is not (nothing is guessed). The reading of a customer's file uses it to find an item by its
/// manufacturer and part number, and an RFQ line that asks for a new item uses it to give the new item the manufacturer the file names.
/// </summary>
internal static class ManufacturerNames
{
    /// <summary>
    /// For each of the names (written as <see cref="Domain.Procurement.ProcurementText.Normalize"/> writes them) the live manufacturers that go by it, by their own name or by another name of theirs.
    /// A name that no manufacturer goes by is not in the answer. With <paramref name="activeOnly"/>, a manufacturer that has been switched off does not count (a new item may not be given one).
    /// </summary>
    public static async Task<Dictionary<string, HashSet<long>>> FindAsync(IAdministrationDb db, List<string> names, bool activeOnly, CancellationToken cancellationToken)
    {
        var makers = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        if (names.Count == 0)
        {
            return makers;
        }

        foreach (var maker in await db.Manufacturers.AsNoTracking()
            .Where(maker => names.Contains(maker.NormalizedName) && (!activeOnly || maker.IsActive))
            .Select(maker => new { maker.Id, maker.NormalizedName })
            .ToListAsync(cancellationToken))
        {
            Add(makers, maker.NormalizedName, maker.Id);
        }

        var aliases = await db.ManufacturerAliases.AsNoTracking()
            .Where(alias => names.Contains(alias.NormalizedAlias))
            .Select(alias => new { alias.ManufacturerId, alias.NormalizedAlias })
            .ToListAsync(cancellationToken);
        var owners = aliases.Select(alias => alias.ManufacturerId).Distinct().ToList();

        // An alias belongs to a manufacturer that may since have been deleted (or switched off): it counts only while its owner does.
        var live = (await db.Manufacturers.AsNoTracking()
            .Where(maker => owners.Contains(maker.Id) && (!activeOnly || maker.IsActive))
            .Select(maker => maker.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        foreach (var alias in aliases.Where(alias => live.Contains(alias.ManufacturerId)))
        {
            Add(makers, alias.NormalizedAlias, alias.ManufacturerId);
        }

        return makers;
    }

    private static void Add(Dictionary<string, HashSet<long>> makers, string name, long id)
    {
        if (!makers.TryGetValue(name, out var ids))
        {
            makers[name] = ids = [];
        }

        ids.Add(id);
    }
}
