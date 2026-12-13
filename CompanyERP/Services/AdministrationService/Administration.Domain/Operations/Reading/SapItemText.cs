using System.Text;
using CompanyERP.Administration.Domain.Procurement;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>
/// What SAP writes under each item of an RFQ: the short text, the text of the material, the classification with its characteristics, the manufacturer's part number, who
/// the manufacturer is, the equipment it is for, and where it goes. The same block is on the PDF form (after the line of the table) and in the notes column of the Ariba bid
/// sheet, so one parser reads both and the two files give the same line the same words.
/// </summary>
public sealed record SapItemText(
    string? ShortText,
    string? OldMaterialNumber,
    IReadOnlyList<string> PurchaseOrderText,
    IReadOnlyList<string> BasicDataText,
    string? Class,
    IReadOnlyList<(string Label, string Value)> Characteristics,
    IReadOnlyList<string> ManufacturerPartNumbers,
    IReadOnlyList<string> ManufacturerNumbers,
    IReadOnlyList<RfqLineExtra> Equipment,
    string? Plant)
{
    private enum Section
    {
        None,
        ShortText,
        PurchaseOrder,
        BasicData,
        Characteristics,
        Mpn,
        Equipment,
        Plant,
    }

    /// <summary>Reads the lines of one item's block. A line that is not a label belongs to the text, characteristic or equipment before it (a page break splits them).</summary>
    public static SapItemText Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var shortText = new StringBuilder();
        string? oldMaterial = null;
        var purchase = new List<string>();
        var basic = new List<string>();
        string? cls = null;
        var characteristics = new List<(string Label, string Value)>();
        var partNumbers = new List<string>();
        var manufacturerNumbers = new List<string>();
        var equipment = new List<RfqLineExtra>();
        string? plant = null;
        var expectPlant = false;
        var section = Section.None;

        foreach (var raw in lines)
        {
            var line = ProcurementText.Tidy(raw);
            if (line is null)
            {
                continue;
            }

            if (SapPatterns.PlantHeader().IsMatch(line))
            {
                section = Section.Plant;
                expectPlant = true;
                continue;
            }

            if (SapPatterns.MpnDetails().IsMatch(line))
            {
                section = Section.Mpn;
                continue;
            }

            if (SapPatterns.Marker().Match(line) is { Success: true } marker)
            {
                var value = ProcurementText.Tidy(marker.Groups["value"].Value);
                switch (marker.Groups["key"].Value.ToUpperInvariant())
                {
                    case "SHORT TEXT":
                        section = Section.ShortText;
                        _ = shortText.Clear().Append(value);
                        break;
                    case "OLD MATERIAL NUMBER":
                        oldMaterial = value;
                        section = Section.None;
                        break;
                    case "PO MATERIAL TEXT":
                        section = Section.None;
                        break;
                    case "PURCHASE ORDER TEXT":
                        section = Section.PurchaseOrder;
                        AddIf(purchase, value);
                        break;
                    case "BASIC DATA TEXT":
                        section = Section.BasicData;
                        AddIf(basic, value);
                        break;
                    case "CLASSIFICATION TEXT":
                        section = Section.None;
                        break;
                    case "CLASS":
                        cls = value;
                        section = Section.None;
                        break;
                    case "CHARACTERISTICS":
                        section = Section.Characteristics;
                        break;
                    case "MPN TEXT":
                        section = Section.Mpn;
                        break;
                    case "MANUFACTURER PART NUMBER":
                        AddIf(partNumbers, value);
                        section = Section.Mpn;
                        break;
                    case "MANUFACTURER NUMBER":
                        AddIf(manufacturerNumbers, value);
                        section = Section.Mpn;
                        break;
                    default:
                        // The equipment the item is for: its part, model, serial, drawing, position, tag and assembly numbers, as SAP labels them.
                        equipment.Add(new RfqLineExtra(Label(marker.Groups["key"].Value), value ?? string.Empty));
                        section = Section.Equipment;
                        break;
                }

                continue;
            }

            switch (section)
            {
                case Section.ShortText:
                    _ = shortText.Append(' ').Append(line);
                    break;
                case Section.PurchaseOrder:
                    purchase.Add(line);
                    break;
                case Section.BasicData:
                    basic.Add(line);
                    break;
                case Section.Characteristics:
                    if (SapPatterns.Characteristic().Match(line) is { Success: true } characteristic)
                    {
                        characteristics.Add((ProcurementText.TidyRequired(characteristic.Groups["label"].Value), ProcurementText.TidyRequired(characteristic.Groups["value"].Value)));
                    }
                    else if (characteristics.Count > 0)
                    {
                        // A value that did not fit on its line goes on the next.
                        var last = characteristics[^1];
                        characteristics[^1] = (last.Label, $"{last.Value} {line}".Trim());
                    }

                    break;
                case Section.Equipment:
                    if (equipment.Count > 0)
                    {
                        var last = equipment[^1];
                        equipment[^1] = last with { Value = $"{last.Value} {line}".Trim() };
                    }

                    break;
                case Section.Plant:
                    if (expectPlant)
                    {
                        plant = line;
                        expectPlant = false;
                    }

                    break;
            }
        }

        return new SapItemText(
            ProcurementText.Tidy(shortText.ToString()),
            oldMaterial,
            purchase,
            basic,
            cls,
            characteristics,
            [.. partNumbers.Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. manufacturerNumbers.Distinct(StringComparer.OrdinalIgnoreCase)],
            equipment,
            plant);
    }

    /// <summary>
    /// What the supplier needs to read: the material's own text (the basic data, or the purchase order text if there is none), the class, and every characteristic that says something
    /// (SAP writes <c>---</c> for those that do not).
    /// </summary>
    public string? Specification()
    {
        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string line)
        {
            if (seen.Add(line))
            {
                lines.Add(line);
            }
        }

        foreach (var line in BasicDataText.Count > 0 ? BasicDataText : PurchaseOrderText)
        {
            Add(line);
        }

        if (!string.IsNullOrEmpty(Class))
        {
            Add($"Class: {Class}");
        }

        foreach (var (label, value) in Characteristics.Where(characteristic => !IsNothing(characteristic.Value)))
        {
            Add($"{label}: {value}");
        }

        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    /// <summary>The manufacturer's name, from the first number SAP gives it (<c>0020019327 -COMEM</c> is COMEM), or null.</summary>
    public string? ManufacturerName()
    {
        if (ManufacturerNumbers.Count == 0)
        {
            return null;
        }

        var number = ManufacturerNumbers[0];

        return SapPatterns.ManufacturerNumber().Match(number) is { Success: true } match ? ProcurementText.Tidy(match.Groups["name"].Value) : number;
    }

    /// <summary>The manufacturer's part number, the first one given.</summary>
    public string? PartNumber() => ManufacturerPartNumbers.Count > 0 ? ManufacturerPartNumbers[0] : null;

    /// <summary>The facts that have no column of the line: who the manufacturer is to the customer, the old material number, the equipment, and the plant. Blank ones are left out.</summary>
    public IReadOnlyList<RfqLineExtra> Extras()
    {
        var extras = new List<RfqLineExtra>();
        if (ManufacturerNumbers.Count > 0)
        {
            extras.Add(new RfqLineExtra("Manufacturer number", ManufacturerNumbers[0]));
        }

        if (!string.IsNullOrEmpty(OldMaterialNumber))
        {
            extras.Add(new RfqLineExtra("Old material number", OldMaterialNumber));
        }

        extras.AddRange(Equipment.Where(fact => fact.Value.Length > 0));

        if (!string.IsNullOrEmpty(Plant))
        {
            extras.Add(new RfqLineExtra("Plant", Plant));
        }

        return extras;
    }

    private static void AddIf(List<string> list, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            list.Add(value);
        }
    }

    private static bool IsNothing(string value) => value.Length == 0 || value.All(character => character == '-');

    /// <summary>A label as SAP wrote it, tidied ("OEM Model Number").</summary>
    private static string Label(string key) => ProcurementText.TidyRequired(key);
}
