using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What a line read from a customer's file is, among what the company already has: the unit it is counted in, and the item it is.</summary>
internal sealed record LineMatch(long? UnitId, long? ItemId);

/// <summary>
/// Finds, for each line a reader read, the company's own unit and item. A unit is found by its code, its name or another name it goes by, exactly (so "EA", "Each" and "Pieces" can be one
/// unit); an item is found by the customer's own material number for it, else by the manufacturer's name and part number it was entered with. A word that finds nothing, finds two, or finds
/// something that has been switched off is a warning for the person, never a guess: the line is left without it.
/// </summary>
internal sealed class RfqLineMatcher(IAdministrationDb db)
{
    public async Task<(IReadOnlyList<LineMatch> Matches, List<ReadWarning> Warnings)> MatchAsync(long customerId, IReadOnlyList<ReadLine> lines, CancellationToken cancellationToken)
    {
        var warnings = new List<ReadWarning>();
        var units = await MatchUnitsAsync(lines, warnings, cancellationToken);
        var items = await MatchItemsAsync(customerId, lines, warnings, cancellationToken);

        var matches = Enumerable.Range(0, lines.Count).Select(index => new LineMatch(units[index], items[index])).ToList();

        var matched = matches.Count(match => match.ItemId is not null);
        if (matched > 0)
        {
            warnings.Add(new ReadWarning(
                "rfq_import.items_matched",
                $"{matched} of {lines.Count} lines were matched to items you already have, by the customer's material number or the manufacturer's part number.",
                Severity: ReadSeverity.Info));
        }

        var missing = Enumerable.Range(1, lines.Count).Where(position => matches[position - 1].ItemId is null).ToList();
        if (missing.Count > 0)
        {
            warnings.Add(new ReadWarning(
                "rfq_import.items_missing",
                $"{(missing.Count == 1 ? "Line" : "Lines")} {Join(missing)} {(missing.Count == 1 ? "has" : "have")} no item yet. Choose an item for {(missing.Count == 1 ? "it" : "each")}, or ask for a new one, before the RFQ is submitted."));
        }

        return (matches, warnings);
    }

    private async Task<long?[]> MatchUnitsAsync(IReadOnlyList<ReadLine> lines, List<ReadWarning> warnings, CancellationToken cancellationToken)
    {
        var result = new long?[lines.Count];
        var wanted = lines.Select(line => ProcurementText.Normalize(line.UnitText)).Where(key => key.Length > 0).Distinct().ToList();

        // key -> the live units that go by it (code, name or another name), and whether each is offered.
        var known = new Dictionary<string, Dictionary<long, bool>>(StringComparer.Ordinal);
        if (wanted.Count > 0)
        {
            var units = await db.UnitsOfMeasure.AsNoTracking()
                .Where(unit => wanted.Contains(unit.NormalizedCode) || wanted.Contains(unit.NormalizedName))
                .Select(unit => new { unit.Id, unit.NormalizedCode, unit.NormalizedName, unit.IsActive })
                .ToListAsync(cancellationToken);
            foreach (var unit in units)
            {
                Remember(known, unit.NormalizedCode, unit.Id, unit.IsActive);
                Remember(known, unit.NormalizedName, unit.Id, unit.IsActive);
            }

            var aliases = await db.UnitAliases.AsNoTracking()
                .Where(alias => wanted.Contains(alias.NormalizedAlias))
                .Select(alias => new { alias.UnitOfMeasureId, alias.NormalizedAlias })
                .ToListAsync(cancellationToken);
            var owners = aliases.Select(alias => alias.UnitOfMeasureId).Distinct().ToList();
            var live = await db.UnitsOfMeasure.AsNoTracking()
                .Where(unit => owners.Contains(unit.Id))
                .Select(unit => new { unit.Id, unit.IsActive })
                .ToDictionaryAsync(unit => unit.Id, unit => unit.IsActive, cancellationToken);
            foreach (var alias in aliases.Where(alias => live.ContainsKey(alias.UnitOfMeasureId)))
            {
                Remember(known, alias.NormalizedAlias, alias.UnitOfMeasureId, live[alias.UnitOfMeasureId]);
            }
        }

        for (var index = 0; index < lines.Count; index++)
        {
            var position = index + 1;
            var text = ProcurementText.Tidy(lines[index].UnitText);
            if (text is null)
            {
                warnings.Add(new ReadWarning("rfq_import.unit_missing", $"Line {position} has no unit. Choose one.", position));
                continue;
            }

            var found = known.GetValueOrDefault(ProcurementText.Normalize(text));
            if (found is null || found.Count == 0)
            {
                warnings.Add(new ReadWarning(
                    "rfq_import.unit_unknown",
                    $"Line {position}: the unit '{text}' is not one of your units, nor another name of one. Choose the unit, or add '{text}' as another name of it in Unit of Measure.",
                    position));
            }
            else if (found.Count > 1)
            {
                warnings.Add(new ReadWarning("rfq_import.unit_ambiguous", $"Line {position}: the unit '{text}' is the name of more than one of your units. Choose the unit.", position));
            }
            else if (!found.Values.Single())
            {
                warnings.Add(new ReadWarning("rfq_import.unit_inactive", $"Line {position}: the unit '{text}' is switched off. Choose another, or switch it on in Unit of Measure.", position));
            }
            else
            {
                result[index] = found.Keys.Single();
            }
        }

        return result;
    }

    private static void Remember(Dictionary<string, Dictionary<long, bool>> known, string key, long id, bool active)
    {
        if (!known.TryGetValue(key, out var units))
        {
            known[key] = units = [];
        }

        units[id] = active;
    }

    private async Task<long?[]> MatchItemsAsync(long customerId, IReadOnlyList<ReadLine> lines, List<ReadWarning> warnings, CancellationToken cancellationToken)
    {
        var result = new long?[lines.Count];

        // By the customer's own number for the item.
        var numbers = lines.Select(line => ItemCustomerCode.Normalized(line.MaterialNumber)).Where(key => key.Length > 0).Distinct().ToList();
        var byNumber = numbers.Count == 0
            ? []
            : await db.ItemCustomerCodes.AsNoTracking()
                .Where(code => code.CustomerId == customerId && numbers.Contains(code.NormalizedMaterialNumber))
                .Join(db.Items, code => code.ItemId, item => item.Id, (code, item) => new ItemHit(code.NormalizedMaterialNumber, item.Id, item.IsActive))
                .ToListAsync(cancellationToken);

        // By who makes it and the number the maker gives it, for the lines the customer's number did not find.
        var byMaker = await ByManufacturerAsync(lines, cancellationToken);

        for (var index = 0; index < lines.Count; index++)
        {
            var position = index + 1;
            var key = ItemCustomerCode.Normalized(lines[index].MaterialNumber);
            var hits = key.Length == 0 ? [] : byNumber.Where(hit => hit.Key == key).DistinctBy(hit => hit.ItemId).ToList();
            var how = "customer's material number";

            if (hits.Count == 0 && byMaker.TryGetValue(index, out var found))
            {
                hits = found;
                how = "manufacturer's name and part number";
            }

            if (hits.Count == 1 && hits[0].Active)
            {
                result[index] = hits[0].ItemId;
            }
            else if (hits.Count == 1)
            {
                warnings.Add(new ReadWarning("rfq_import.item_inactive", $"Line {position} is an item that is switched off (found by its {how}). Switch it on in Item, or choose another.", position));
            }
            else if (hits.Count > 1)
            {
                warnings.Add(new ReadWarning("rfq_import.item_ambiguous", $"Line {position} could be more than one of your items (found by its {how}). Choose the one it is.", position));
            }
        }

        return result;
    }

    private sealed record ItemHit(string Key, long ItemId, bool Active);

    /// <summary>For the lines that name a manufacturer (by its number, or else by its name) and a part number: the live items with that part number made by that manufacturer.</summary>
    private async Task<Dictionary<int, List<ItemHit>>> ByManufacturerAsync(IReadOnlyList<ReadLine> lines, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, List<ItemHit>>();
        var asked = Enumerable.Range(0, lines.Count)
            .Where(index => ManufacturerLookup.Names(lines[index].ManufacturerName, lines[index].Extras) && ProcurementText.Tidy(lines[index].PartNumber) is not null)
            .ToList();
        if (asked.Count == 0)
        {
            return result;
        }

        var makers = await ManufacturerLookup.CreateAsync(db, asked.Select(index => (lines[index].ManufacturerName, lines[index].Extras)), activeOnly: false, cancellationToken);

        var makerIds = asked.SelectMany(index => makers.Find(lines[index].ManufacturerName, lines[index].Extras)).Distinct().ToList();
        if (makerIds.Count == 0)
        {
            return result;
        }

        var parts = asked.Select(index => ProcurementText.Tidy(lines[index].PartNumber)!.ToLowerInvariant()).Distinct().ToList();
        // An item is one of the manufacturer's when the manufacturer is among its own (an item may have several), and it has the part number.
        var ofMakers = db.ItemManufacturers.Where(link => makerIds.Contains(link.ManufacturerId)).Select(link => link.ItemId);
        var items = await db.Items.AsNoTracking()
            .Where(item => ofMakers.Contains(item.Id) && item.ManufacturerPartNumber != null && parts.Contains(SqlText.Lower(item.ManufacturerPartNumber)))
            .Select(item => new { item.Id, item.IsActive, item.ManufacturerPartNumber })
            .ToListAsync(cancellationToken);
        var itemIds = items.Select(item => item.Id).ToList();
        var makersOfItem = (await db.ItemManufacturers.AsNoTracking()
                .Where(link => itemIds.Contains(link.ItemId) && makerIds.Contains(link.ManufacturerId))
                .Select(link => new { link.ItemId, link.ManufacturerId })
                .ToListAsync(cancellationToken))
            .GroupBy(link => link.ItemId)
            .ToDictionary(group => group.Key, group => group.Select(link => link.ManufacturerId).ToHashSet());

        foreach (var index in asked)
        {
            var maker = makers.Find(lines[index].ManufacturerName, lines[index].Extras);
            var part = ProcurementText.Normalize(lines[index].PartNumber);
            if (maker.Count == 0)
            {
                continue;
            }

            var hits = items
                .Where(item => makersOfItem.TryGetValue(item.Id, out var held) && maker.Any(held.Contains) && ProcurementText.Normalize(item.ManufacturerPartNumber) == part)
                .Select(item => new ItemHit(part, item.Id, item.IsActive))
                .ToList();
            if (hits.Count > 0)
            {
                result[index] = hits;
            }
        }

        return result;
    }

    /// <summary>Numbers as a person reads them out: <c>1, 3 and 5</c>.</summary>
    private static string Join(List<int> numbers) =>
        numbers.Count == 1 ? numbers[0].ToString(System.Globalization.CultureInfo.InvariantCulture)
        : string.Join(", ", numbers.Take(numbers.Count - 1)) + " and " + numbers[^1].ToString(System.Globalization.CultureInfo.InvariantCulture);
}
