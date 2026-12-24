using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>The cell styles every workbook the service writes uses, by the number of the style (the order of <see cref="ExcelSheets.Stylesheet"/>).</summary>
internal static class ExcelStyle
{
    public const uint Plain = 0;
    public const uint Bold = 1;
    public const uint Title = 2;
    public const uint Header = 3;
    public const uint Cell = 4;
    public const uint Number = 5;
    public const uint Date = 6;
    public const uint Answer = 7;
    public const uint Note = 8;
    public const uint Small = 9;

    /// <summary>A cell that says what has changed: bold, on the colour of the headings.</summary>
    public const uint Changed = 10;

    /// <summary>The words in a row that sums the table up.</summary>
    public const uint Total = 11;

    /// <summary>The most decimals a number can be shown with by <see cref="NumberOf"/>.</summary>
    public const int MaxDecimals = 6;

    /// <summary>A number that is always shown with this many decimals: 13.90 stays 13.90, and 10 is not "10.".</summary>
    public static uint NumberOf(int decimals, bool isTotal = false) => (uint)(Total + 1 + Math.Clamp(decimals, 0, MaxDecimals) + (isTotal ? MaxDecimals + 1 : 0));
}

/// <summary>
/// The small amount of Excel writing the service needs, over the Open XML SDK: a workbook of one sheet made of rows of text, numbers and dates, with a few styles, column widths and a page set up to be
/// printed on one page wide. Text is always written as text, so nothing a person typed can be taken for a formula.
/// </summary>
internal sealed class ExcelSheet
{
    private readonly List<Row> _rows = [];
    private readonly List<(int Column, double Width)> _widths = [];
    private readonly List<string> _merges = [];

    public int NextRowNumber => _rows.Count + 1;

    public ExcelSheet Width(int column, double characters)
    {
        _widths.Add((column, characters));
        return this;
    }

    /// <summary>Adds a row of cells starting in the first column. A null cell is left empty (but styled if it has a style).</summary>
    public int AddRow(params ExcelCell[] cells) => AddRow(null, cells);

    public int AddRow(double? height, params ExcelCell[] cells)
    {
        var number = _rows.Count + 1;
        var row = new Row { RowIndex = (uint)number };
        if (height is { } points)
        {
            row.Height = points;
            row.CustomHeight = true;
        }

        for (var column = 0; column < cells.Length; column++)
        {
            row.Append(cells[column].ToCell(ExcelSheets.ColumnName(column) + number.ToString(CultureInfo.InvariantCulture)));
        }

        _rows.Add(row);
        return number;
    }

    public void AddBlankRow() => _rows.Add(new Row { RowIndex = (uint)(_rows.Count + 1) });

    /// <summary>Joins cells of one row into one (the title across the sheet, a note).</summary>
    public void Merge(int row, int firstColumn, int lastColumn) =>
        _merges.Add($"{ExcelSheets.ColumnName(firstColumn)}{row}:{ExcelSheets.ColumnName(lastColumn)}{row}");

    /// <summary>The workbook as bytes: one sheet, landscape, one page wide, with the first <paramref name="frozenRows"/> rows kept in view when the sheet is scrolled.</summary>
    public byte[] ToBytes(string sheetName, int frozenRows = 0)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();

            var styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = ExcelSheets.Stylesheet();
            styles.Stylesheet.Save();

            var sheetPart = workbook.AddNewPart<WorksheetPart>();
            var worksheet = new Worksheet();
            worksheet.Append(new SheetProperties(new PageSetupProperties { FitToPage = true }));

            var view = new SheetView { WorkbookViewId = 0 };
            if (frozenRows > 0)
            {
                view.Append(new Pane
                {
                    VerticalSplit = frozenRows,
                    TopLeftCell = "A" + (frozenRows + 1).ToString(CultureInfo.InvariantCulture),
                    ActivePane = PaneValues.BottomLeft,
                    State = PaneStateValues.Frozen,
                });
            }

            worksheet.Append(new SheetViews(view));

            if (_widths.Count > 0)
            {
                var columns = new Columns();
                foreach (var (column, width) in _widths.OrderBy(entry => entry.Column))
                {
                    columns.Append(new Column { Min = (uint)(column + 1), Max = (uint)(column + 1), Width = width, CustomWidth = true });
                }

                worksheet.Append(columns);
            }

            var data = new SheetData();
            foreach (var row in _rows)
            {
                data.Append(row);
            }

            worksheet.Append(data);

            if (_merges.Count > 0)
            {
                var merges = new MergeCells();
                foreach (var range in _merges)
                {
                    merges.Append(new MergeCell { Reference = range });
                }

                worksheet.Append(merges);
            }

            worksheet.Append(new PageMargins { Left = 0.4, Right = 0.4, Top = 0.5, Bottom = 0.5, Header = 0.3, Footer = 0.3 });
            worksheet.Append(new PageSetup { Orientation = OrientationValues.Landscape, PaperSize = 9, FitToWidth = 1, FitToHeight = 0 });
            sheetPart.Worksheet = worksheet;
            sheetPart.Worksheet.Save();

            var sheets = workbook.Workbook.AppendChild(new Sheets());
            sheets.Append(new Sheet { Id = workbook.GetIdOfPart(sheetPart), SheetId = 1, Name = sheetName });
            workbook.Workbook.Save();
        }

        return stream.ToArray();
    }
}

/// <summary>One cell: its text, number or date, and its style.</summary>
internal readonly record struct ExcelCell(string? Text, decimal? Number, DateOnly? Date, uint Style)
{
    public static ExcelCell Of(string? text, uint style = ExcelStyle.Plain) => new(text, null, null, style);

    public static ExcelCell Of(decimal number, uint style = ExcelStyle.Number) => new(null, number, null, style);

    public static ExcelCell Of(DateOnly? date, uint style = ExcelStyle.Date) => new(null, null, date, style);

    public static ExcelCell Empty(uint style) => new(null, null, null, style);

    public Cell ToCell(string reference)
    {
        if (Number is { } number)
        {
            return new Cell { CellReference = reference, StyleIndex = Style, DataType = CellValues.Number, CellValue = new CellValue(number.ToString(CultureInfo.InvariantCulture)) };
        }

        if (Date is { } date)
        {
            var serial = (date.ToDateTime(TimeOnly.MinValue) - new DateTime(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified)).TotalDays;
            return new Cell { CellReference = reference, StyleIndex = Style, DataType = CellValues.Number, CellValue = new CellValue(serial.ToString(CultureInfo.InvariantCulture)) };
        }

        var cell = new Cell { CellReference = reference, StyleIndex = Style };
        if (!string.IsNullOrEmpty(Text))
        {
            cell.DataType = CellValues.InlineString;
            cell.InlineString = new InlineString(new Text(ExcelSheets.Clean(Text)) { Space = SpaceProcessingModeValues.Preserve });
        }

        return cell;
    }
}

internal static class ExcelSheets
{
    /// <summary>"A", "B", ... "Z", "AA": the name of a column, counted from 0.</summary>
    public static string ColumnName(int index)
    {
        var name = string.Empty;
        for (var number = index + 1; number > 0; number = (number - 1) / 26)
        {
            name = (char)('A' + ((number - 1) % 26)) + name;
        }

        return name;
    }

    /// <summary>The text with what an XML document cannot hold taken out, so that one odd character in a customer's wording cannot make the workbook unreadable.</summary>
    public static string Clean(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                var character = source[index];
                span[index] = character is '\t' or '\n' or '\r' || (character >= ' ' && character != '￾' && character != '￿' && !char.IsSurrogate(character) && !char.IsControl(character)) || char.IsSurrogate(character) ? character : ' ';
            }
        });

    /// <summary>The styles of <see cref="ExcelStyle"/>, in the same order.</summary>
    public static Stylesheet Stylesheet()
    {
        static Border Thin() => new(
            new LeftBorder(new Color { Rgb = "FF9AA5B1" }) { Style = BorderStyleValues.Thin },
            new RightBorder(new Color { Rgb = "FF9AA5B1" }) { Style = BorderStyleValues.Thin },
            new TopBorder(new Color { Rgb = "FF9AA5B1" }) { Style = BorderStyleValues.Thin },
            new BottomBorder(new Color { Rgb = "FF9AA5B1" }) { Style = BorderStyleValues.Thin },
            new DiagonalBorder());

        static Font Face(double size, bool bold, string? color = null)
        {
            var font = new Font();
            if (bold)
            {
                font.Append(new Bold());
            }

            font.Append(new FontSize { Val = size });
            if (color is not null)
            {
                font.Append(new Color { Rgb = color });
            }

            font.Append(new FontName { Val = "Calibri" });
            return font;
        }

        static CellFormat Format(uint font = 0, uint fill = 0, uint border = 0, uint numberFormat = 0, HorizontalAlignmentValues? horizontal = null, VerticalAlignmentValues? vertical = null, bool wrap = false)
        {
            var format = new CellFormat
            {
                FontId = font,
                FillId = fill,
                BorderId = border,
                NumberFormatId = numberFormat,
                FormatId = 0,
                ApplyFont = font != 0,
                ApplyFill = fill != 0,
                ApplyBorder = border != 0,
                ApplyNumberFormat = numberFormat != 0,
                ApplyAlignment = true,
            };
            var alignment = new Alignment { Vertical = vertical ?? VerticalAlignmentValues.Top, WrapText = wrap };
            if (horizontal is { } value)
            {
                alignment.Horizontal = value;
            }

            format.Append(alignment);
            return format;
        }

        // The formats of ExcelStyle.NumberOf, by how many decimals they show: 166 none, 167 one, and so on.
        const uint WithDecimals = 166;
        var decimals = Enumerable.Range(0, ExcelStyle.MaxDecimals + 1).ToList();

        return new Stylesheet(
            new NumberingFormats(
            [
                new NumberingFormat { NumberFormatId = 164, FormatCode = "d mmm yyyy" },
                new NumberingFormat { NumberFormatId = 165, FormatCode = "#,##0.###" },
                .. decimals.Select(count => new NumberingFormat { NumberFormatId = WithDecimals + (uint)count, FormatCode = count == 0 ? "#,##0" : $"#,##0.{new string('0', count)}" }),
            ]),
            new Fonts(
                Face(10, false),
                Face(10, true),
                Face(15, true),
                Face(8, false, "FF5B6770")),
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                new Fill(new PatternFill(new ForegroundColor { Rgb = "FFE3EAF3" }) { PatternType = PatternValues.Solid }),
                new Fill(new PatternFill(new ForegroundColor { Rgb = "FFFFF5D1" }) { PatternType = PatternValues.Solid })),
            new Borders(new Border(), Thin()),
            new CellStyleFormats(new CellFormat()),
            new CellFormats(
            [
                Format(),                                                                                                     // 0 plain
                Format(font: 1),                                                                                              // 1 bold
                Format(font: 2),                                                                                              // 2 title
                Format(font: 1, fill: 2, border: 1, horizontal: HorizontalAlignmentValues.Center, vertical: VerticalAlignmentValues.Center, wrap: true), // 3 header
                Format(border: 1, wrap: true),                                                                                // 4 cell
                Format(border: 1, numberFormat: 165, horizontal: HorizontalAlignmentValues.Right),                            // 5 number
                Format(border: 1, numberFormat: 164, horizontal: HorizontalAlignmentValues.Left),                             // 6 date
                Format(fill: 3, border: 1, wrap: true),                                                                       // 7 answer
                Format(wrap: true),                                                                                           // 8 note
                Format(font: 3),                                                                                              // 9 small grey
                Format(font: 1, fill: 2, border: 1, wrap: true),                                                              // 10 changed
                Format(font: 1, fill: 2, border: 1, wrap: true),                                                              // 11 total
                .. decimals.Select(count => Format(border: 1, numberFormat: WithDecimals + (uint)count, horizontal: HorizontalAlignmentValues.Right)),                    // 12 to 18 number
                .. decimals.Select(count => Format(font: 1, fill: 2, border: 1, numberFormat: WithDecimals + (uint)count, horizontal: HorizontalAlignmentValues.Right)), // 19 to 25 total
            ]),
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }));
    }
}
