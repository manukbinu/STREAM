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

/// <summary>The main group an item is listed under and, if it has one, its sub group.</summary>
internal sealed record ItemGroups(ProductGroupReference? MainGroup, ProductGroupReference? SubGroup)
{
    public static ItemGroups None { get; } = new(null, null);
}

internal static class ProcurementReads
{
    /// <summary>
    /// What an item shows of the group it is listed under, by that group's id: its main group and, when the group is a sub group, the sub group itself. The groups are read with the
    /// deleted ones, because an item keeps naming the group it had. The groups and the main groups above them are read apart, so that lifting the deletion filter touches nothing else.
    /// </summary>
    public static async Task<IReadOnlyDictionary<long, ItemGroups>> GroupsOfAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, ItemGroups>();
        }

        var groups = await db.ProductGroupsIncludingDeleted().AsNoTracking()
            .Where(group => wanted.Contains(group.Id))
            .Select(group => new { group.Id, group.Level, group.Number, group.Description, group.ParentId })
            .ToListAsync(cancellationToken);
        var mainIds = groups.Where(group => group.Level == ProductGroupLevel.Sub).Select(group => group.ParentId).OfType<long>().Distinct().ToList();
        var mains = mainIds.Count == 0
            ? new Dictionary<long, ProductGroupReference>()
            : await db.ProductGroupsIncludingDeleted().AsNoTracking()
                .Where(group => mainIds.Contains(group.Id))
                .Select(group => new ProductGroupReference(group.Id, group.Number, group.Description))
                .ToDictionaryAsync(group => group.Id, cancellationToken);

        return groups.ToDictionary(
            group => group.Id,
            group =>
            {
                var itself = new ProductGroupReference(group.Id, group.Number, group.Description);
                return group.Level == ProductGroupLevel.Sub
                    ? new ItemGroups(group.ParentId is { } main ? mains.GetValueOrDefault(main) : null, itself)
                    : new ItemGroups(itself, null);
            });
    }

    /// <summary>These product groups as the screens word them ("1220 — Breathers": their number, a dash, their description), deleted ones included.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> ProductGroupLabelsAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, string>();
        }

        var found = await db.ProductGroupsIncludingDeleted().AsNoTracking()
            .Where(group => wanted.Contains(group.Id))
            .Select(group => new { group.Id, group.Number, group.Description })
            .ToListAsync(cancellationToken);
        return found.ToDictionary(group => group.Id, group => $"{group.Number} — {group.Description}");
    }

    /// <summary>The codes of these units of measure, deleted ones included.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> UnitCodesAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasureIncludingDeleted().AsNoTracking().Where(unit => wanted.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);
    }

    /// <summary>
    /// These manufacturers as they are named wherever a name alone would not tell two apart (<see cref="ManufacturerLabel.Of"/>: "29010420 · NORTHWIND CONTROLS CORP."), deleted ones included. Only
    /// manufacturers are named: a supplier that is not one is never given a name here, whatever id is asked for.
    /// </summary>
    public static async Task<IReadOnlyDictionary<long, string>> ManufacturerLabelsAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, string>();
        }

        var rows = await Manufacturers.Query(db, includeDeleted: true).AsNoTracking()
            .Where(manufacturer => wanted.Contains(manufacturer.Id))
            .Select(manufacturer => new { manufacturer.Id, manufacturer.Code, manufacturer.Name })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.Id, row => ManufacturerLabel.Of(row.Code, row.Name));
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

    /// <summary>The other names of these manufacturers (by the id of the supplier that is one), by manufacturer.</summary>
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
