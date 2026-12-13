using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

internal static class ProcurementErrors
{
    public static Error OnField(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
}

internal static class ProcurementReads
{
    /// <summary>The names of these item categories, deleted ones included: an item shows the one it has.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> CategoryNamesAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, string>()
            : await db.ItemCategoriesIncludingDeleted().AsNoTracking().Where(category => wanted.Contains(category.Id)).ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
    }

    /// <summary>The codes of these units of measure, deleted ones included.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> UnitCodesAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasureIncludingDeleted().AsNoTracking().Where(unit => wanted.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);
    }

    /// <summary>The names of these manufacturers, deleted ones included.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> ManufacturerNamesAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, string>()
            : await db.ManufacturersIncludingDeleted().AsNoTracking().Where(manufacturer => wanted.Contains(manufacturer.Id)).ToDictionaryAsync(manufacturer => manufacturer.Id, manufacturer => manufacturer.Name, cancellationToken);
    }

    /// <summary>The other names of these units of measure, by unit.</summary>
    public static async Task<IReadOnlyDictionary<long, IReadOnlyList<string>>> UnitAliasesAsync(this IAdministrationDb db, IEnumerable<long> unitIds, CancellationToken cancellationToken)
    {
        var wanted = unitIds.Distinct().ToList();
        var rows = await db.UnitAliases.AsNoTracking()
            .Where(alias => wanted.Contains(alias.UnitOfMeasureId))
            .OrderBy(alias => alias.Alias).ThenBy(alias => alias.Id)
            .Select(alias => new { alias.UnitOfMeasureId, alias.Alias })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.UnitOfMeasureId).ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(row => row.Alias)]);
    }

    /// <summary>The other names of these manufacturers, by manufacturer.</summary>
    public static async Task<IReadOnlyDictionary<long, IReadOnlyList<string>>> ManufacturerAliasesAsync(this IAdministrationDb db, IEnumerable<long> manufacturerIds, CancellationToken cancellationToken)
    {
        var wanted = manufacturerIds.Distinct().ToList();
        var rows = await db.ManufacturerAliases.AsNoTracking()
            .Where(alias => wanted.Contains(alias.ManufacturerId))
            .OrderBy(alias => alias.Alias).ThenBy(alias => alias.Id)
            .Select(alias => new { alias.ManufacturerId, alias.Alias })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.ManufacturerId).ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(row => row.Alias)]);
    }

    /// <summary>
    /// Makes the other names a unit or a manufacturer holds what the form says, and says what changed in words for the log. Does not save. A name that is already held is kept
    /// as it is, whatever its case; a name left out is removed; a new one is added.
    /// </summary>
    internal static RelatedChange? SyncAliases<TAlias>(
        IReadOnlyList<TAlias> held,
        IReadOnlyList<string> wanted,
        Func<TAlias, string> aliasOf,
        Action<TAlias> remove,
        Action<string> add)
    {
        var heldKeys = held.ToDictionary(row => ProcurementText.Normalize(aliasOf(row)), row => row);
        var wantedKeys = wanted.Select(ProcurementText.Normalize).ToHashSet();
        var removed = held.Where(row => !wantedKeys.Contains(ProcurementText.Normalize(aliasOf(row)))).ToList();
        var added = wanted.Where(alias => !heldKeys.ContainsKey(ProcurementText.Normalize(alias))).ToList();

        if (removed.Count == 0 && added.Count == 0)
        {
            return null;
        }

        foreach (var row in removed)
        {
            remove(row);
        }

        foreach (var alias in added)
        {
            add(alias);
        }

        var change = new RelatedChange([], [], []);
        change.Add("other names", held.Select(aliasOf).ToList(), held.Where(row => !removed.Contains(row)).Select(aliasOf).Concat(added).ToList());
        return change;
    }
}
