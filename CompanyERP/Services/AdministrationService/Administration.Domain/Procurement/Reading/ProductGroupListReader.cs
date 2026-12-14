using CompanyERP.Administration.Domain.Operations.Reading;

namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>One usable row of a customer's product group list, as the file says it: its own number and description, what kind it is, and the numbers of the groups it says it sits in.</summary>
public sealed record ProductGroupSourceRow(int Row, ProductGroupLevel Level, string Number, string Description, string? MainGroupNumber, string? SubGroupNumber);

/// <summary>A remark about one row of the list: which row, which number, a stable code a screen can switch on, and how much to make of it.</summary>
public sealed record ProductGroupImportRemark(int Row, string? Number, string Code, ReadSeverity Severity, string Message);

/// <summary>
/// What was read of a list: the rows that can be used, the remarks about the ones that cannot (and those rows are counted in <paramref name="Refused"/>), every number the file
/// names (so that a group of the system that the file does not name can be told from one it names), and how many rows of each kind there were.
/// </summary>
public sealed record ProductGroupListReading(
    IReadOnlyList<ProductGroupSourceRow> Rows,
    IReadOnlyList<ProductGroupImportRemark> Remarks,
    IReadOnlySet<string> Numbers,
    int RowsRead,
    int Main,
    int Sub,
    int Product,
    int Refused);

/// <summary>
/// Reads a customer's list of product groups from a workbook. The layout is recognised by what the file says, never by whose it is: a header row naming the columns of the main
/// group, the sub group, the number, the description and the kind of each row, in any order. Each row after it is one entry (a main group, a sub group or a product group). A row
/// that cannot be used is left out with a remark, and the rest are read.
/// </summary>
public static class ProductGroupListReader
{
    /// <summary>What a file that is not of this layout is told to have in its first row.</summary>
    public const string HeaderHelp = "MG, SG, PG No., PG DESCRIPTION and PG";

    /// <summary>How far down a sheet the header row is looked for.</summary>
    private const int HeaderSearchRows = 25;

    private enum Column
    {
        MainGroup,
        SubGroup,
        Number,
        Description,
        Kind,
    }

    private static readonly Dictionary<string, Column> Headers = new(StringComparer.Ordinal)
    {
        ["MG"] = Column.MainGroup,
        ["MAIN GROUP"] = Column.MainGroup,
        ["MAIN GROUP NO"] = Column.MainGroup,
        ["MAIN GROUP NUMBER"] = Column.MainGroup,
        ["SG"] = Column.SubGroup,
        ["SUB GROUP"] = Column.SubGroup,
        ["SUB GROUP NO"] = Column.SubGroup,
        ["SUB GROUP NUMBER"] = Column.SubGroup,
        ["PG NO"] = Column.Number,
        ["PG NUMBER"] = Column.Number,
        ["PRODUCT GROUP NO"] = Column.Number,
        ["PRODUCT GROUP NUMBER"] = Column.Number,
        ["NUMBER"] = Column.Number,
        ["PG DESCRIPTION"] = Column.Description,
        ["PRODUCT GROUP DESCRIPTION"] = Column.Description,
        ["DESCRIPTION"] = Column.Description,
        ["PG"] = Column.Kind,
        ["TYPE"] = Column.Kind,
        ["LEVEL"] = Column.Kind,
    };

    private static readonly Dictionary<string, ProductGroupLevel> Kinds = new(StringComparer.Ordinal)
    {
        ["MG"] = ProductGroupLevel.Main,
        ["MAIN"] = ProductGroupLevel.Main,
        ["MAIN GROUP"] = ProductGroupLevel.Main,
        ["SG"] = ProductGroupLevel.Sub,
        ["SUB"] = ProductGroupLevel.Sub,
        ["SUB GROUP"] = ProductGroupLevel.Sub,
        ["PG"] = ProductGroupLevel.Product,
        ["PRODUCT"] = ProductGroupLevel.Product,
        ["PRODUCT GROUP"] = ProductGroupLevel.Product,
    };

    /// <summary>Reads the list, or says nothing (null) when the document is not a workbook with the header row of one.</summary>
    public static ProductGroupListReading? Read(SourceDocument document)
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

    /// <summary>The column of each part, if the row names all five of them; the first column that names a part is the one.</summary>
    private static Dictionary<Column, int>? HeaderColumns(SourceSheet sheet, int row)
    {
        var columns = new Dictionary<Column, int>();
        var width = sheet.Rows[row].Count;
        for (var column = 0; column < width; column++)
        {
            var text = ProcurementText.Normalize(sheet.Cell(row, column).Text).TrimEnd('.');
            if (Headers.TryGetValue(text, out var part))
            {
                columns.TryAdd(part, column);
            }
        }

        return columns.Count == Enum.GetValues<Column>().Length ? columns : null;
    }

    private static ProductGroupListReading ReadRows(SourceSheet sheet, int first, Dictionary<Column, int> columns)
    {
        var rows = new List<ProductGroupSourceRow>();
        var remarks = new List<ProductGroupImportRemark>();
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        int read = 0, main = 0, sub = 0, product = 0, refused = 0;

        for (var index = first; index < sheet.Rows.Count; index++)
        {
            var kindText = ProcurementText.TidyRequired(sheet.Cell(index, columns[Column.Kind]).Text);
            var number = ProcurementText.Tidy(sheet.Cell(index, columns[Column.Number]).Text);
            var description = ProcurementText.Tidy(sheet.Cell(index, columns[Column.Description]).Text);
            var mainNumber = ProcurementText.Tidy(sheet.Cell(index, columns[Column.MainGroup]).Text);
            var subNumber = ProcurementText.Tidy(sheet.Cell(index, columns[Column.SubGroup]).Text);

            if (kindText.Length == 0 && number is null && description is null && mainNumber is null && subNumber is null)
            {
                continue;
            }

            read++;
            var rowNumber = index + 1;
            if (number is not null)
            {
                numbers.Add(ProcurementText.Normalize(number));
            }

            var kindKnown = Kinds.TryGetValue(ProcurementText.Normalize(kindText), out var level);
            if (kindKnown)
            {
                switch (level)
                {
                    case ProductGroupLevel.Main:
                        main++;
                        break;
                    case ProductGroupLevel.Sub:
                        sub++;
                        break;
                    default:
                        product++;
                        break;
                }
            }

            var refusal = Refusal(rowNumber, number, description, kindText, kindKnown);
            if (refusal is not null)
            {
                remarks.Add(refusal);
                refused++;
                continue;
            }

            rows.Add(new ProductGroupSourceRow(rowNumber, level, number!, description!, mainNumber, subNumber));
        }

        return new ProductGroupListReading(rows, remarks, numbers, read, main, sub, product, refused);
    }

    private static ProductGroupImportRemark? Refusal(int row, string? number, string? description, string kindText, bool kindKnown)
    {
        if (!kindKnown)
        {
            return new ProductGroupImportRemark(
                row,
                number,
                "row_unknown_kind",
                ReadSeverity.Warning,
                kindText.Length == 0
                    ? $"Row {row} is left out: it does not say whether it is a main group (MG), a sub group (SG) or a product group (PG)."
                    : $"Row {row} is left out: '{kindText}' is not MG, SG or PG.");
        }

        if (number is null)
        {
            return new ProductGroupImportRemark(row, null, "row_no_number", ReadSeverity.Warning, $"Row {row} is left out: it has no number.");
        }

        if (number.Length > ProductGroup.MaxNumber)
        {
            return new ProductGroupImportRemark(row, number, "row_number_too_long", ReadSeverity.Warning, $"Row {row} is left out: the number has more than {ProductGroup.MaxNumber} characters.");
        }

        if (description is null)
        {
            return new ProductGroupImportRemark(row, number, "row_no_description", ReadSeverity.Warning, $"Row {row} ({number}) is left out: it has no description.");
        }

        if (description.Length > ProductGroup.MaxDescription)
        {
            return new ProductGroupImportRemark(row, number, "row_description_too_long", ReadSeverity.Warning, $"Row {row} ({number}) is left out: the description has more than {ProductGroup.MaxDescription} characters.");
        }

        return null;
    }
}
