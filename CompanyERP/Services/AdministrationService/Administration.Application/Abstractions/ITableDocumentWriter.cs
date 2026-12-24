namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One column of a printed or exported table. <see cref="Weight"/> is its share of the width; a number column is written as numbers in Excel (the cell text is the plain invariant number).</summary>
public sealed record TableColumn(string Heading, double Weight = 1, bool IsNumber = false);

/// <summary>A label and what it says, shown above the table (the head of an RFQ).</summary>
public sealed record TableFact(string Label, string Value);

/// <summary>
/// What a printed or exported page says, in the one form both writers work from: the company's letterhead, a title, what the list was filtered by, the table, and who prepared it and when.
/// Every cell is the text the person sees on the screen (dates and statuses in words), so what they print is what they looked at.
/// </summary>
/// <param name="Totals">The rows that sum the table up, set apart under it. Most tables have none.</param>
public sealed record TableDocument(
    string Title,
    string CompanyName,
    IReadOnlyList<string> CompanyLines,
    IReadOnlyList<TableFact> Facts,
    IReadOnlyList<string> Notes,
    IReadOnlyList<TableColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    string PreparedBy,
    DateOnly PreparedOn,
    IReadOnlyList<IReadOnlyList<string>>? Totals = null);

/// <summary>Writes a <see cref="TableDocument"/> as an Excel workbook and as a PDF.</summary>
public interface ITableDocumentWriter
{
    byte[] Xlsx(TableDocument document);

    byte[] Pdf(TableDocument document);
}

/// <summary>How many rows a list may have to be printed or exported at once. A list with more is refused, never cut short: a printout that silently leaves rows out is worse than none.</summary>
public interface IExportLimits
{
    int MaxRows { get; }
}
