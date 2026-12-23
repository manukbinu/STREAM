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
/// unit); an item is found by the customer's own material number for it, else by the manufacturer's name and part number it was entered with, else (an item first bought for another customer) by the
/// same number recorded for somebody else when the name or the manufacturer agrees, else by its exact name, which a person is asked to check. A word that finds nothing, finds two, or finds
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
                $"{matched} of {lines.Count} lines were matched to items you already have, by a material number, the manufacturer's part number or the name.",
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

        // For the lines neither found: an item the company already has, though this customer has not bought it before.
        var open = Enumerable.Range(0, lines.Count)
            .Where(index => !byMaker.ContainsKey(index) && byNumber.All(hit => hit.Key != ItemCustomerCode.Normalized(lines[index].MaterialNumber)))
            .ToList();
        var known = await ByWhatIsKnownAsync(customerId, lines, open, cancellationToken);
        var byName = new List<int>();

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

            var named = false;
            if (hits.Count == 0 && known.TryGetValue(index, out var other))
            {
                hits = other.Hits;
                named = other.ByName;
                how = named ? "name" : "material number";
            }

            if (hits.Count == 1 && hits[0].Active)
            {
                result[index] = hits[0].ItemId;
                if (named)
                {
                    byName.Add(position);
                }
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

        if (byName.Count > 0)
        {
            warnings.Add(new ReadWarning(
                "rfq_import.items_matched_by_name",
                $"{(byName.Count == 1 ? "Line" : "Lines")} {Join(byName)} {(byName.Count == 1 ? "was" : "were")} matched to items you already have by name only. Check that {(byName.Count == 1 ? "it is the right item" : "each is the right item")}.",
                Severity: ReadSeverity.Check));
        }

        return result;
    }

    private sealed record ItemHit(string Key, long ItemId, bool Active);

    private sealed record KnownHits(List<ItemHit> Hits, bool ByName);

    /// <summary>
    /// For the lines that this customer's own numbers and the manufacturer's part number did not find: the live items that have the line's number from another customer (or as their ADNOC material
    /// number), when the name or the manufacturer agrees, since two customers may use one number for two things; else the items of exactly that name. An item that something on the line speaks against
    /// is not one: another manufacturer, another part number, or another number of this same customer's. Nor is one item the answer for lines the customer tells apart by their numbers.
    /// </summary>
    private async Task<Dictionary<int, KnownHits>> ByWhatIsKnownAsync(long customerId, IReadOnlyList<ReadLine> lines, List<int> open, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, KnownHits>();
        if (open.Count == 0)
        {
            return result;
        }

        var numbers = open.Select(index => ItemCustomerCode.Normalized(lines[index].MaterialNumber)).Where(key => key.Length > 0).Distinct().ToList();
        var lowerNumbers = numbers.Select(key => key.ToLowerInvariant()).ToList();
        var lowerNames = open.Select(index => NameOf(lines[index]).ToLowerInvariant()).Where(name => name.Length > 0).Distinct().ToList();
        var allCodes = db.ItemCustomerCodes;
        var items = await db.Items.AsNoTracking()
            .Where(item => lowerNames.Contains(SqlText.Lower(item.Name))
                || (item.AdnocMaterialNumber != null && lowerNumbers.Contains(SqlText.Lower(item.AdnocMaterialNumber)))
                || allCodes.Any(code => code.ItemId == item.Id && numbers.Contains(code.NormalizedMaterialNumber)))
            .Select(item => new { item.Id, item.Name, item.AdnocMaterialNumber, item.IsActive })
            .ToListAsync(cancellationToken);
        if (items.Count == 0)
        {
            return result;
        }

        var itemIds = items.Select(item => item.Id).ToList();
        var codes = (await db.ItemCustomerCodes.AsNoTracking()
                .Where(code => itemIds.Contains(code.ItemId))
                .Select(code => new { code.ItemId, code.CustomerId, code.NormalizedMaterialNumber })
                .ToListAsync(cancellationToken))
            .ToLookup(code => code.ItemId);
        var links = (await db.ItemManufacturers.AsNoTracking()
                .Where(link => itemIds.Contains(link.ItemId))
                .Select(link => new { link.ItemId, link.ManufacturerId, link.PartNumber })
                .ToListAsync(cancellationToken))
            .ToLookup(link => link.ItemId, link => (Maker: link.ManufacturerId, Part: ProcurementText.Normalize(link.PartNumber)));
        var makers = await ManufacturerLookup.CreateAsync(db, open.Select(index => (lines[index].ManufacturerName, lines[index].Extras)), activeOnly: false, cancellationToken);

        foreach (var index in open)
        {
            var line = lines[index];
            var number = ItemCustomerCode.Normalized(line.MaterialNumber);
            var name = ProcurementText.Normalize(NameOf(line));
            var part = ProcurementText.Normalize(line.PartNumber);
            var maker = makers.Find(line.ManufacturerName, line.Extras);

            var possible = items
                .Where(item => !SpeaksAgainst([.. links[item.Id]], maker, part)
                    && (number.Length == 0 || codes[item.Id].All(code => code.CustomerId != customerId)))
                .Select(item => new
                {
                    Hit = new ItemHit(name, item.Id, item.IsActive),
                    SameName = name.Length > 0 && ProcurementText.Normalize(item.Name) == name,
                    SameMaker = links[item.Id].Any(link => maker.Contains(link.Maker)),
                    SameNumber = number.Length > 0
                        && (ProcurementText.Normalize(item.AdnocMaterialNumber) == number || codes[item.Id].Any(code => code.NormalizedMaterialNumber == number)),
                })
                .ToList();

            var numbered = possible.Where(item => item.SameNumber && (item.SameName || item.SameMaker)).Select(item => item.Hit).ToList();
            var hits = numbered.Count > 0 ? numbered : possible.Where(item => item.SameName).Select(item => item.Hit).ToList();
            if (hits.Count > 0)
            {
                result[index] = new KnownHits(hits, numbered.Count == 0);
            }
        }

        // One name on lines with different numbers or part numbers is different things to the customer: the name does not say which of them the item is.
        foreach (var same in result.Where(entry => entry.Value.ByName).GroupBy(entry => ProcurementText.Normalize(NameOf(lines[entry.Key]))).ToList())
        {
            var toldApart = same.Select(entry => ItemCustomerCode.Normalized(lines[entry.Key].MaterialNumber)).Distinct().Count() > 1
                || same.Select(entry => ProcurementText.Normalize(lines[entry.Key].PartNumber)).Distinct().Count() > 1;
            foreach (var entry in toldApart ? same.ToList() : [])
            {
                result.Remove(entry.Key);
            }
        }

        return result;
    }

    /// <summary>The name an item made from the line starts with (the Item window's rule): its description on one line, as far as a name goes.</summary>
    private static string NameOf(ReadLine line)
    {
        var text = ProcurementText.TidyRequired(line.Description);
        return text.Length <= Item.MaxName ? text : text[..Item.MaxName].TrimEnd();
    }

    /// <summary>Whether an item's manufacturers and their part numbers say that it is not what a line asks for. What either does not say speaks against nothing.</summary>
    private static bool SpeaksAgainst(IReadOnlyList<(long Maker, string Part)> links, IReadOnlySet<long> makers, string part)
    {
        if (makers.Count > 0 && links.Count > 0)
        {
            links = [.. links.Where(link => makers.Contains(link.Maker))];
            if (links.Count == 0)
            {
                return true;
            }
        }

        var parts = links.Where(link => link.Part.Length > 0).Select(link => link.Part).ToList();
        return part.Length > 0 && parts.Count > 0 && !parts.Contains(part);
    }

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
        // An item is one of the manufacturer's when the manufacturer is among its own (an item may have several) and gives it the part number: the number is the manufacturer's own for the item.
        var links = (await db.ItemManufacturers.AsNoTracking()
                .Where(link => makerIds.Contains(link.ManufacturerId) && link.PartNumber != null && parts.Contains(SqlText.Lower(link.PartNumber)))
                .Select(link => new { link.ItemId, link.ManufacturerId, link.PartNumber })
                .ToListAsync(cancellationToken))
            .Select(link => (link.ItemId, link.ManufacturerId, Part: ProcurementText.Normalize(link.PartNumber)))
            .ToList();
        var itemIds = links.Select(link => link.ItemId).Distinct().ToList();
        var items = (await db.Items.AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .Select(item => new { item.Id, item.IsActive })
                .ToListAsync(cancellationToken))
            .ToDictionary(item => item.Id, item => item.IsActive);

        foreach (var index in asked)
        {
            var maker = makers.Find(lines[index].ManufacturerName, lines[index].Extras);
            var part = ProcurementText.Normalize(lines[index].PartNumber);
            if (maker.Count == 0)
            {
                continue;
            }

            var hits = links
                .Where(link => maker.Contains(link.ManufacturerId) && link.Part == part && items.ContainsKey(link.ItemId))
                .Select(link => link.ItemId)
                .Distinct()
                .Select(itemId => new ItemHit(part, itemId, items[itemId]))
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
