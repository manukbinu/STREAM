using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// Finds the company's manufacturers (the suppliers of its Manufacturer category, docs/adr/0063) by the words a customer's file uses for them: a manufacturer goes by its own name and by the other names it was given, compared exactly once both are written in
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

        foreach (var maker in await Manufacturers.Query(db).AsNoTracking()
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
        var live = (await Manufacturers.Query(db).AsNoTracking()
            .Where(maker => owners.Contains(maker.Id) && (!activeOnly || maker.IsActive))
            .Select(maker => maker.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        foreach (var alias in aliases.Where(alias => live.Contains(alias.ManufacturerId)))
        {
            Add(makers, alias.NormalizedAlias, alias.ManufacturerId);
        }

        return makers;
    }

    /// <summary>The detail of a line in which a customer's form gives the manufacturer's number (a SAP form: "0020019327 -COMEM").</summary>
    private const string NumberDetail = "Manufacturer number";

    /// <summary>
    /// The manufacturer ID a customer's line gives: the digits its "Manufacturer number" detail starts with, as written and without leading zeros. None when the line gives no number.
    /// </summary>
    public static IReadOnlyList<string> NumbersOf(IReadOnlyList<RfqLineExtra>? details)
    {
        var value = details?.FirstOrDefault(detail => string.Equals(detail.Label, NumberDetail, StringComparison.OrdinalIgnoreCase))?.Value;
        if (value is null)
        {
            return [];
        }

        var digits = new string([.. value.TrimStart().TakeWhile(char.IsAsciiDigit)]);
        if (digits.Length == 0 || digits.Length > OrgText.MaxCode)
        {
            return [];
        }

        var stripped = digits.TrimStart('0');
        stripped = stripped.Length == 0 ? "0" : stripped;
        return stripped == digits ? [digits] : [digits, stripped];
    }

    /// <summary>The live manufacturers that have one of these IDs, by ID (a supplier ID is one supplier's among the live ones).</summary>
    public static async Task<Dictionary<string, long>> FindByCodesAsync(IAdministrationDb db, List<string> numbers, bool activeOnly, CancellationToken cancellationToken)
    {
        if (numbers.Count == 0)
        {
            return [];
        }

        var rows = await Manufacturers.Query(db).AsNoTracking()
            .Where(maker => numbers.Contains(maker.NormalizedCode) && (!activeOnly || maker.IsActive))
            .Select(maker => new { maker.Id, Code = maker.NormalizedCode })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.Code, row => row.Id, StringComparer.Ordinal);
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

/// <summary>
/// How a customer's lines find the company's manufacturers: by the manufacturer number a line gives (the manufacturer's ID) first, and otherwise by the words it uses for the manufacturer's
/// name. One manufacturer is a match; none, or several (two manufacturers may share a name when their IDs tell them apart), is not: nothing is guessed.
/// </summary>
internal sealed class ManufacturerLookup
{
    private static readonly IReadOnlySet<long> Nobody = new HashSet<long>();

    private readonly Dictionary<string, HashSet<long>> byName;
    private readonly Dictionary<string, long> byCode;

    private ManufacturerLookup(Dictionary<string, HashSet<long>> byName, Dictionary<string, long> byCode)
    {
        this.byName = byName;
        this.byCode = byCode;
    }

    /// <summary>Looks up every manufacturer the lines name, in one go.</summary>
    public static async Task<ManufacturerLookup> CreateAsync(
        IAdministrationDb db,
        IEnumerable<(string? Name, IReadOnlyList<RfqLineExtra>? Details)> lines,
        bool activeOnly,
        CancellationToken cancellationToken)
    {
        var asked = lines.ToList();
        var names = asked.Where(line => Domain.Procurement.ProcurementText.Tidy(line.Name) is not null).Select(line => Domain.Procurement.ProcurementText.Normalize(line.Name)).Distinct().ToList();
        var numbers = asked.SelectMany(line => ManufacturerNames.NumbersOf(line.Details)).Distinct().ToList();
        return new ManufacturerLookup(
            await ManufacturerNames.FindAsync(db, names, activeOnly, cancellationToken),
            await ManufacturerNames.FindByCodesAsync(db, numbers, activeOnly, cancellationToken));
    }

    /// <summary>The manufacturers a line goes by: the one its number names, else the ones that go by its name.</summary>
    public IReadOnlySet<long> Find(string? name, IReadOnlyList<RfqLineExtra>? details)
    {
        foreach (var number in ManufacturerNames.NumbersOf(details))
        {
            if (byCode.TryGetValue(number, out var id))
            {
                return new HashSet<long> { id };
            }
        }

        return Domain.Procurement.ProcurementText.Tidy(name) is not null && byName.TryGetValue(Domain.Procurement.ProcurementText.Normalize(name), out var found) ? found : Nobody;
    }

    /// <summary>The one manufacturer a line goes by; null when it goes by none or by several.</summary>
    public long? Single(string? name, IReadOnlyList<RfqLineExtra>? details) => Find(name, details) is { Count: 1 } found ? found.Single() : null;

    /// <summary>Whether a line says anything that can be looked up: a name or a number.</summary>
    public static bool Names(string? name, IReadOnlyList<RfqLineExtra>? details) =>
        Domain.Procurement.ProcurementText.Tidy(name) is not null || ManufacturerNames.NumbersOf(details).Count > 0;
}
