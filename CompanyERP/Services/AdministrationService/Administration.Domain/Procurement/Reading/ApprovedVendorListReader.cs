using System.Text;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Organization;

namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>
/// How the numbers of a customer's approved vendor list are compared: one way, whatever the cell held. "0020019327" typed as text and 20019327 held as a number are the same vendor, so a
/// number is tidied, put in capitals and, when it is only digits, stripped of the zeros in front of it. Every ID the import compares is compared in this form.
/// </summary>
public static class VendorListNumbers
{
    /// <summary>The key of a number: "0020019327" is "20019327", "000" is "0", " ab-12 " is "AB-12". A blank number is the empty string.</summary>
    public static string Key(string? number)
    {
        var text = ProcurementText.Normalize(number);
        if (text.Length == 0 || !text.All(char.IsAsciiDigit))
        {
            return text;
        }

        var digits = text.TrimStart('0');
        return digits.Length == 0 ? "0" : digits;
    }
}

/// <summary>
/// One usable row of a customer's approved vendor list, as the file says it. The numbers are in key form (<see cref="VendorListNumbers.Key"/>) and the text is tidied and repaired
/// (<see cref="TextRepair"/>). The row says that a vendor is approved for an item, and for which manufacturer: one it names (with or without its number), or local manufacture.
/// </summary>
/// <param name="Row">The sheet's row as a person sees it: 1-based, the first row of the sheet being row 1.</param>
/// <param name="ItemNumber">The product group number, which is the item's ID.</param>
/// <param name="ItemDescription">What the row calls the item; null when it says nothing.</param>
/// <param name="VendorNumber">The vendor's number, which is the supplier's ID.</param>
/// <param name="VendorName">The vendor's name, as long as the file gives it (a customer's system may have cut it).</param>
/// <param name="ManufacturerNumber">The manufacturer's number, which is the manufacturer's ID; null when the row gives none, and for local manufacture.</param>
/// <param name="ManufacturerName">The manufacturer's name; null for local manufacture, and when the row names none.</param>
/// <param name="CountryText">The manufacturer's country as the file writes it; null when blank.</param>
/// <param name="IsLocal">Whether the manufacturer cell says "( LOCAL MANUFACTURE )": no manufacturer, whatever number stands next to it.</param>
/// <param name="Remarks">What the file remarks about the approval; null when blank.</param>
public sealed record VendorListRow(
    int Row,
    string ItemNumber,
    string? ItemDescription,
    string VendorNumber,
    string VendorName,
    string? ManufacturerNumber,
    string? ManufacturerName,
    string? CountryText,
    bool IsLocal,
    string? Remarks);

/// <summary>A remark about the list: which row it is about, which number (when there is one to name), a stable code a screen can switch on, and how much to make of it.</summary>
public sealed record VendorListRemark(int Row, string? Number, string Code, ReadSeverity Severity, string Message);

/// <summary>What was read of a list: the rows that can be used, the remarks about the rows that cannot (counted in <paramref name="Refused"/>) and about text the file had lost, and how many rows there were.</summary>
public sealed record VendorListReading(IReadOnlyList<VendorListRow> Rows, IReadOnlyList<VendorListRemark> Remarks, int RowsRead, int Refused);

/// <summary>
/// Reads a customer's approved vendor list from a workbook: which vendor is approved for which item, and for which manufacturer. The layout is recognised by what the file says, never by
/// whose it is: a header row that names the product group number, the vendor number and the vendor name (and may name the description, the manufacturer's number, name and country, and the
/// remarks), in any order. Each row after it says one approval. A row that cannot be used is left out with a remark and the rest are read; a row that is wholly blank is skipped.
/// </summary>
public static class ApprovedVendorListReader
{
    /// <summary>What a file that is not of this layout is told to have in its first row.</summary>
    public const string HeaderHelp = "Product Group Number, Vendor Number and Vendor Name, and, when it has them, Product Group Description, Manufacture Number, Manufacture name, Manufacture Country and Remarks";

    /// <summary>The longest remark an approval keeps.</summary>
    public const int MaxRemarks = 500;

    /// <summary>How far down a sheet the header row is looked for.</summary>
    private const int HeaderSearchRows = 25;

    /// <summary>How much of a cell's text a remark quotes.</summary>
    private const int ShownLength = 40;

    private enum Column
    {
        ItemNumber,
        ItemDescription,
        VendorNumber,
        VendorName,
        ManufacturerNumber,
        ManufacturerName,
        ManufacturerCountry,
        Remarks,
    }

    private static readonly Column[] Required = [Column.ItemNumber, Column.VendorNumber, Column.VendorName];

    /// <summary>The header texts, written the way <see cref="HeaderKey"/> writes a header: capitals, only letters and digits.</summary>
    private static readonly Dictionary<string, Column> Headers = BuildHeaders();

    /// <summary>Reads the list, or says nothing (null) when the document is not a workbook with the header row of one.</summary>
    public static VendorListReading? Read(SourceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.Kind != SourceKind.Workbook)
        {
            return null;
        }

        foreach (var sheet in document.Sheets)
        {
            for (var row = 0; row < Math.Min(sheet.Rows.Count, HeaderSearchRows); row++)
            {
                if (HeaderColumns(sheet, row) is { } columns)
                {
                    return ReadRows(sheet, row + 1, columns);
                }
            }
        }

        return null;
    }

    private static Dictionary<string, Column> BuildHeaders()
    {
        var headers = new Dictionary<string, Column>(StringComparer.Ordinal);

        foreach (var number in new[] { "NUMBER", "NO", "NUM" })
        {
            headers["PRODUCTGROUP" + number] = Column.ItemNumber;
            headers["VENDOR" + number] = Column.VendorNumber;
            headers["MANUFACTURE" + number] = Column.ManufacturerNumber;
            headers["MANUFACTURER" + number] = Column.ManufacturerNumber;
        }

        headers["PRODUCTGROUPDESCRIPTION"] = Column.ItemDescription;
        headers["VENDORNAME"] = Column.VendorName;
        headers["MANUFACTURENAME"] = Column.ManufacturerName;
        headers["MANUFACTURERNAME"] = Column.ManufacturerName;
        headers["MANUFACTURECOUNTRY"] = Column.ManufacturerCountry;
        headers["MANUFACTURERCOUNTRY"] = Column.ManufacturerCountry;
        headers["REMARKS"] = Column.Remarks;
        headers["REMARK"] = Column.Remarks;
        return headers;
    }

    /// <summary>A header as it is compared: capitals, nothing but letters and digits ("Manufacture(r) Number" is MANUFACTURERNUMBER), and "#" read as "number".</summary>
    private static string HeaderKey(string text)
    {
        var key = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                key.Append(char.ToUpperInvariant(character));
            }
            else if (character == '#')
            {
                key.Append("NUMBER");
            }
        }

        return key.ToString();
    }

    /// <summary>The column of each part the row names, if it names every part that is needed; the first column that names a part is the one.</summary>
    private static Dictionary<Column, int>? HeaderColumns(SourceSheet sheet, int row)
    {
        var columns = new Dictionary<Column, int>();
        var width = sheet.Rows[row].Count;
        for (var column = 0; column < width; column++)
        {
            if (Headers.TryGetValue(HeaderKey(sheet.Cell(row, column).Text), out var part))
            {
                columns.TryAdd(part, column);
            }
        }

        return Required.All(columns.ContainsKey) ? columns : null;
    }

    /// <summary>A cell's text after repair and tidying, and whether the repair found a character that the file had lost.</summary>
    private readonly record struct Field(string? Text, bool Lost);

    private static string CellText(SourceSheet sheet, int row, Dictionary<Column, int> columns, Column column) =>
        columns.TryGetValue(column, out var index) ? sheet.Cell(row, index).Text : string.Empty;

    private static Field Clean(string raw)
    {
        var (text, lost) = TextRepair.Repair(raw);
        return new Field(ProcurementText.Tidy(text), lost);
    }

    private static VendorListReading ReadRows(SourceSheet sheet, int first, Dictionary<Column, int> columns)
    {
        var rows = new List<VendorListRow>();
        var remarks = new List<VendorListRemark>();
        var lostSeen = new HashSet<string>(StringComparer.Ordinal);
        int read = 0, refused = 0;

        for (var index = first; index < sheet.Rows.Count; index++)
        {
            var itemText = ProcurementText.Tidy(CellText(sheet, index, columns, Column.ItemNumber));
            var vendorText = ProcurementText.Tidy(CellText(sheet, index, columns, Column.VendorNumber));
            var manufacturerNumberText = ProcurementText.Tidy(CellText(sheet, index, columns, Column.ManufacturerNumber));
            var description = Clean(CellText(sheet, index, columns, Column.ItemDescription));
            var vendorName = Clean(CellText(sheet, index, columns, Column.VendorName));
            var manufacturerName = Clean(CellText(sheet, index, columns, Column.ManufacturerName));
            var country = Clean(CellText(sheet, index, columns, Column.ManufacturerCountry));
            var approvalRemark = Clean(CellText(sheet, index, columns, Column.Remarks));

            if (itemText is null && vendorText is null && manufacturerNumberText is null && description.Text is null && vendorName.Text is null
                && manufacturerName.Text is null && country.Text is null && approvalRemark.Text is null)
            {
                continue;
            }

            read++;
            var rowNumber = index + 1;

            var isLocal = IsLocalManufacture(manufacturerName.Text);
            var itemKey = VendorListNumbers.Key(itemText);
            var vendorKey = VendorListNumbers.Key(vendorText);

            // A manufacturer's number of nothing but zeros is how a sheet says "no number" (local manufacture has one); it names nobody.
            var manufacturerKey = isLocal || manufacturerNumberText is null ? string.Empty : VendorListNumbers.Key(manufacturerNumberText);
            if (manufacturerKey == "0")
            {
                manufacturerKey = string.Empty;
            }

            var problem = Refusal(rowNumber, itemText, vendorText, manufacturerNumberText, itemKey, vendorKey, manufacturerKey, description.Text, vendorName.Text, manufacturerName.Text, approvalRemark.Text);
            if (problem is not null)
            {
                remarks.Add(problem);
                refused++;
                continue;
            }

            rows.Add(new VendorListRow(
                rowNumber,
                itemKey,
                description.Text,
                vendorKey,
                vendorName.Text!,
                manufacturerKey.Length == 0 ? null : manufacturerKey,
                isLocal ? null : manufacturerName.Text,
                country.Text,
                isLocal,
                approvalRemark.Text));

            LostRemark(remarks, lostSeen, rowNumber, itemKey, "item description", description);
            LostRemark(remarks, lostSeen, rowNumber, vendorKey, "vendor name", vendorName);
            LostRemark(remarks, lostSeen, rowNumber, manufacturerKey.Length == 0 ? null : manufacturerKey, "manufacturer name", isLocal ? default : manufacturerName);
            LostRemark(remarks, lostSeen, rowNumber, vendorKey, "remark", approvalRemark);
        }

        return new VendorListReading(rows, remarks, read, refused);
    }

    /// <summary>The manufacturer cell of a vendor that makes locally: "( LOCAL MANUFACTURE )", in any case and with any spacing, with or without its brackets.</summary>
    private static bool IsLocalManufacture(string? name)
    {
        const string Local = "LOCALMANUFACTURE";
        if (name is null)
        {
            return false;
        }

        var matched = 0;
        foreach (var character in name)
        {
            if (!char.IsLetter(character))
            {
                continue;
            }

            if (matched == Local.Length || char.ToUpperInvariant(character) != Local[matched])
            {
                return false;
            }

            matched++;
        }

        return matched == Local.Length;
    }

    /// <summary>One remark for each text of a record that the file has lost a character of, once however many rows repeat it, for the rows that are read.</summary>
    private static void LostRemark(List<VendorListRemark> remarks, HashSet<string> seen, int row, string? number, string what, Field field)
    {
        if (!field.Lost || field.Text is null || !seen.Add($"{what}|{number}|{field.Text}"))
        {
            return;
        }

        remarks.Add(new VendorListRemark(
            row,
            number,
            "text_lost",
            ReadSeverity.Check,
            $"Row {row}: the file has lost a character of the {what} '{Shown(field.Text)}' before it came here. It is loaded with a question mark where the character was."));
    }

    /// <summary>The first thing that is wrong with a row, as a remark; null when it can be used.</summary>
    private static VendorListRemark? Refusal(
        int row,
        string? itemText,
        string? vendorText,
        string? manufacturerNumberText,
        string itemKey,
        string vendorKey,
        string manufacturerKey,
        string? description,
        string? vendorName,
        string? manufacturerName,
        string? remarks)
    {
        var identifier = vendorKey.Length > 0 ? vendorKey : itemKey.Length > 0 ? itemKey : null;

        if (itemKey.Length == 0)
        {
            return Refuse(row, identifier, "row_no_item_number", "it has no product group number.");
        }

        if (vendorKey.Length == 0)
        {
            return Refuse(row, itemKey, "row_no_vendor_number", "it has no vendor number.");
        }

        if (vendorName is null)
        {
            return Refuse(row, vendorKey, "row_no_vendor_name", "the vendor has no name.");
        }

        if (!OrgText.IsCode(itemKey))
        {
            return Refuse(row, itemKey, "row_item_number_invalid", $"the product group number '{Shown(itemText!)}' cannot be an ID (1 to {OrgText.MaxCode} letters, digits, hyphens or underscores).");
        }

        if (!OrgText.IsCode(vendorKey))
        {
            return Refuse(row, vendorKey, "row_vendor_number_invalid", $"the vendor number '{Shown(vendorText!)}' cannot be an ID (1 to {OrgText.MaxCode} letters, digits, hyphens or underscores).");
        }

        if (manufacturerKey.Length > 0 && !OrgText.IsCode(manufacturerKey))
        {
            return Refuse(row, manufacturerKey, "row_manufacturer_number_invalid", $"the manufacturer number '{Shown(manufacturerNumberText!)}' cannot be an ID (1 to {OrgText.MaxCode} letters, digits, hyphens or underscores).");
        }

        if (vendorName.Length > Supplier.MaxName)
        {
            return Refuse(row, vendorKey, "row_vendor_name_too_long", $"the vendor name has more than {Supplier.MaxName} characters.");
        }

        if (manufacturerName is { Length: > Manufacturer.MaxName })
        {
            return Refuse(row, manufacturerKey.Length == 0 ? null : manufacturerKey, "row_manufacturer_name_too_long", $"the manufacturer name has more than {Manufacturer.MaxName} characters.");
        }

        if (description is { Length: > Item.MaxName })
        {
            return Refuse(row, itemKey, "row_description_too_long", $"the description has more than {Item.MaxName} characters.");
        }

        if (manufacturerKey.Length > 0 && manufacturerName is null)
        {
            return Refuse(row, manufacturerKey, "row_manufacturer_no_name", $"it gives the manufacturer number {manufacturerKey} but no manufacturer name.");
        }

        if (remarks is { Length: > MaxRemarks })
        {
            return Refuse(row, vendorKey, "row_remarks_too_long", $"the remark has more than {MaxRemarks} characters.");
        }

        return null;
    }

    private static VendorListRemark Refuse(int row, string? number, string code, string reason) =>
        new(row, number, code, ReadSeverity.Warning, $"Row {row} is left out: {reason}");

    /// <summary>A cell's text as a remark quotes it: not more than <see cref="ShownLength"/> characters.</summary>
    private static string Shown(string text) => text.Length <= ShownLength ? text : string.Concat(text.AsSpan(0, ShownLength - 3), "...");
}
