namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>What kind of file a customer's RFQ came in.</summary>
public enum SourceKind
{
    /// <summary>A workbook (Excel, <c>.xls</c> or <c>.xlsx</c>): sheets of rows of cells.</summary>
    Workbook = 0,

    /// <summary>A PDF whose text can be read (not a scan): pages of lines of text, in reading order.</summary>
    Pdf = 1,
}

/// <summary>
/// One cell of a workbook as the reading library gave it: the text it shows, and, when it holds one, the number or the date. A cell that holds a date or a time is read as the day
/// (the time of day is what a time zone did to it, and nobody asked for it).
/// </summary>
/// <param name="Sign">
/// What the cell shows beside its number and the number does not hold: a currency (<c>€</c>, <c>USD</c>), a percent sign (<see cref="Percent"/>), or words. A workbook keeps "€12.50" as 12.5 and "15%" as 0.15,
/// and only the way it is to be shown tells them from 12.5 and 0.15. Null when there is nothing.
/// </param>
public readonly record struct SourceCell(string Text, decimal? Number = null, DateOnly? Date = null, string? Sign = null)
{
    public const string Percent = "%";

    public static SourceCell Empty { get; } = new(string.Empty);

    public bool IsEmpty => Text.Length == 0;

    /// <summary>Nothing in it that can be seen: empty, or only spaces.</summary>
    public bool IsBlank => string.IsNullOrWhiteSpace(Text);
}

/// <summary>A sheet of a workbook. A row may be shorter than the sheet is wide; a cell that is not there is empty.</summary>
public sealed record SourceSheet(string Name, IReadOnlyList<IReadOnlyList<SourceCell>> Rows)
{
    /// <summary>The cell at a row and a column, or an empty one if there is none.</summary>
    public SourceCell Cell(int row, int column) =>
        row >= 0 && row < Rows.Count && column >= 0 && column < Rows[row].Count ? Rows[row][column] : SourceCell.Empty;

    /// <summary>A sheet made of plain text, for tests and for readers that build one: a number or a date is only the text.</summary>
    public static SourceSheet OfText(string name, IEnumerable<IEnumerable<string>> rows) =>
        new(name, [.. rows.Select(row => (IReadOnlyList<SourceCell>)[.. row.Select(text => new SourceCell(text))])]);
}

/// <summary>One page of a PDF as lines of text, top to bottom, each line left to right.</summary>
public sealed record SourcePage(IReadOnlyList<string> Lines);

/// <summary>
/// A customer's file in the one neutral form every reader works from, whatever library turned the bytes into it. The readers never see a file format: a workbook is a list of sheets,
/// a PDF a list of pages of text. That is what lets the rules that read a layout be plain code that is tested on text.
/// </summary>
public sealed record SourceDocument(SourceKind Kind, string FileName, IReadOnlyList<SourceSheet> Sheets, IReadOnlyList<SourcePage> Pages)
{
    public static SourceDocument Workbook(string fileName, IReadOnlyList<SourceSheet> sheets) => new(SourceKind.Workbook, fileName, sheets, []);

    public static SourceDocument Pdf(string fileName, IReadOnlyList<SourcePage> pages) => new(SourceKind.Pdf, fileName, [], pages);

    /// <summary>A PDF made of lines, one page per list, for tests.</summary>
    public static SourceDocument PdfOfLines(string fileName, params IReadOnlyList<string>[] pages) => Pdf(fileName, [.. pages.Select(lines => new SourcePage(lines))]);
}
